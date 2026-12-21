using System.IO;
using System.Buffers.Binary;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace CodegaVpn;

internal sealed record ConnectionOptions(string Dns, string[] DirectApps, bool WebProcessing = false, bool PostQuantumDns = false, bool? EncryptedDns = null, bool SelectedAppsOnly = false, string[]? SelectedWebApps = null, bool? DiscordAccess = null)
{
    public const int MaxApps = 12;
    private const int MaxPathLength = 400;
    private const int MaxSettingsBytes = 65536;
    public const string StandardDns = "auto";
    public static ConnectionOptions Default => new(StandardDns, [], EncryptedDns: true);
    internal string[] WebApps => SelectedWebApps ?? [];
    internal string[] RoutingApps => SelectedAppsOnly ? WebApps : DirectApps;
    internal bool UseGeneralWebEngine => WebProcessing && (!SelectedAppsOnly || WebApps.Length > 0);
    internal bool UseDiscordEngine => DiscordAccess ?? !WebProcessing;
    internal bool UseWebEngine => UseGeneralWebEngine || UseDiscordEngine;
    internal bool UseEncryptedDns => PostQuantumDns || (EncryptedDns ?? WebProcessing);

    internal bool HasSameRouting(ConnectionOptions other) =>
        UseGeneralWebEngine == other.UseGeneralWebEngine && UseDiscordEngine == other.UseDiscordEngine &&
        (!UseGeneralWebEngine || (SelectedAppsOnly == other.SelectedAppsOnly &&
            new HashSet<string>(RoutingApps, StringComparer.OrdinalIgnoreCase).SetEquals(other.RoutingApps))) &&
        UseEncryptedDns == other.UseEncryptedDns &&
        (!UseEncryptedDns || (PostQuantumDns == other.PostQuantumDns &&
            (PostQuantumDns || Dns == other.Dns)));

    private static string SettingsPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Codega", "VPN", "connection.json");

    public static ConnectionOptions Load()
    {
        try
        {
            using var file = File.OpenRead(SettingsPath);
            if (file.Length <= MaxSettingsBytes)
                return Normalize(JsonSerializer.Deserialize<ConnectionOptions>(file));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException) { }
        return Default;
    }

    public void Save()
    {
        var path = SettingsPath;
        var directory = Path.GetDirectoryName(path)!;
        Directory.CreateDirectory(directory);
        var pending = Path.Combine(directory, $"{Guid.NewGuid():N}.tmp");
        try
        {
            using (var file = new FileStream(pending, FileMode.CreateNew))
                JsonSerializer.Serialize(file, this);
            File.Move(pending, path, overwrite: true);
        }
        finally { File.Delete(pending); }
    }

    public async Task SendAsync(Stream channel, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.SerializeToUtf8Bytes(this);
        var length = new byte[sizeof(int)];
        BinaryPrimitives.WriteInt32LittleEndian(length, payload.Length);
        await channel.WriteAsync(length, cancellationToken);
        await channel.WriteAsync(payload, cancellationToken);
    }

    public static async Task<ConnectionOptions> ReceiveAsync(Stream channel, CancellationToken cancellationToken)
    {
        var length = new byte[sizeof(int)];
        await channel.ReadExactlyAsync(length, cancellationToken);
        var size = BinaryPrimitives.ReadInt32LittleEndian(length);
        if (size is < 1 or > MaxSettingsBytes)
            throw new InvalidOperationException("Bağlantı ayarları okunamadı.");

        var payload = new byte[size];
        await channel.ReadExactlyAsync(payload, cancellationToken);
        return Normalize(JsonSerializer.Deserialize<ConnectionOptions>(payload));
    }

    public static bool IsExecutablePath(string? path) =>
        path is { Length: >= 7 and <= MaxPathLength } &&
        char.IsAsciiLetter(path[0]) && path[1] == ':' && path[2] == '\\' &&
        path.AsSpan(3).IndexOfAny(":<>\"|?*/") < 0 && !path.Any(char.IsControl) &&
        path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);

    private static ConnectionOptions Normalize(ConnectionOptions? value) => new(
        value?.Dns is "auto" or "google" or "cloudflare" or "quad9" or "adguard" ? value.Dns : StandardDns,
        NormalizePaths(value?.DirectApps), value?.WebProcessing == true, value?.PostQuantumDns == true,
        value?.EncryptedDns ?? true, value?.SelectedAppsOnly == true, NormalizePaths(value?.SelectedWebApps),
        value?.DiscordAccess);

    private static string[] NormalizePaths(string[]? paths) => (paths ?? []).Where(IsExecutablePath)
        .Distinct(StringComparer.OrdinalIgnoreCase).Take(MaxApps).ToArray();
}

internal static class TunnelConfiguration
{
    public static void Apply(JsonObject definition, int proxyPort, ConnectionOptions options)
    {
        var proxy = definition["outbounds"]!.AsArray().Single(outbound => outbound!["tag"]!.GetValue<string>() == "local-access")!;
        proxy["server_port"] = proxyPort;

        var route = definition["route"]!.AsObject();
        var rules = route["rules"]!.AsArray();
        if (!options.UseWebEngine)
        {
            definition["outbounds"]!.AsArray().Remove(proxy);
            rules.RemoveAt(rules.Count - 1);
            rules.RemoveAt(rules.Count - 1);
        }
        else if (!options.UseGeneralWebEngine)
        {
            rules[^1]!["process_name"] = new JsonArray("Discord.exe", "DiscordPTB.exe", "DiscordCanary.exe", "DiscordDevelopment.exe");
        }
        else if (options.SelectedAppsOnly)
        {
            rules[^1]!["process_path_regex"] = AppPathPatterns(options.WebApps);
            if (options.UseDiscordEngine)
                rules.Insert(rules.Count - 1, new JsonObject
                {
                    ["process_name"] = new JsonArray("Discord.exe", "DiscordPTB.exe", "DiscordCanary.exe", "DiscordDevelopment.exe"),
                    ["network"] = "tcp",
                    ["port"] = new JsonArray(80, 443),
                    ["outbound"] = "local-access"
                });
        }
        else if (options.DirectApps.Length > 0)
        {
            rules.Insert(2, new JsonObject
            {
                ["process_path_regex"] = AppPathPatterns(options.DirectApps),
                ["outbound"] = "network"
            });
        }

        if (options.UseEncryptedDns)
            ConfigureDns(definition["dns"]!.AsObject(), options);
        else
        {
            definition["inbounds"]!.AsArray().Single()!["dns_mode"] = "disabled";
            rules.RemoveAt(0);
            route.Remove("default_domain_resolver");
            definition.Remove("dns");
            if (rules.Count == 0)
                route.Remove("rules");
        }
    }

    private static JsonNode? AppPathPatterns(string[] paths) =>
        JsonSerializer.SerializeToNode(paths.Select(path => $@"(?i)^{Regex.Escape(path)}\z"));

    private static void ConfigureDns(JsonObject dns, ConnectionOptions options)
    {
        var (primary, secondary, host) = (options.PostQuantumDns ? "cloudflare-pq" : options.Dns) switch
        {
            "auto" or "google" => ("8.8.8.8", "8.8.4.4", "dns.google"),
            "cloudflare-pq" => ("1.1.1.1", "1.0.0.1", "one.one.one.one"),
            "quad9" => ("9.9.9.9", "149.112.112.112", "dns.quad9.net"),
            "adguard" => ("94.140.14.14", "94.140.15.15", "dns.adguard-dns.com"),
            _ => ("1.1.1.1", "1.0.0.1", null)
        };
        var servers = dns["servers"]!.AsArray();
        var resolver = servers.Single()!.AsObject();
        resolver["server"] = primary;
        if (host is not null)
        {
            var tls = new JsonObject { ["server_name"] = host };
            if (options.PostQuantumDns)
            {
                tls["min_version"] = "1.3";
                tls["curve_preferences"] = new JsonArray(JsonValue.Create("X25519MLKEM768"));
            }
            resolver["tls"] = tls;
            resolver["headers"] = new JsonObject { ["Host"] = host };
        }

        var backup = resolver.DeepClone().AsObject();
        backup["tag"] = "public-dns-backup";
        backup["server"] = secondary;
        servers.Add(backup);
        if (!options.PostQuantumDns && options.Dns == "auto")
        {
            var alternative = resolver.DeepClone().AsObject();
            alternative["tag"] = "public-dns-alternative";
            alternative["server"] = "1.1.1.1";
            alternative["tls"] = new JsonObject { ["server_name"] = "one.one.one.one" };
            alternative["headers"] = new JsonObject { ["Host"] = "one.one.one.one" };
            servers.Add(alternative);
            var alternativeBackup = alternative.DeepClone().AsObject();
            alternativeBackup["tag"] = "public-dns-alternative-backup";
            alternativeBackup["server"] = "1.0.0.1";
            servers.Add(alternativeBackup);
            var rules = new JsonArray();
            foreach (var tag in new[] { "public-dns", "public-dns-backup", "public-dns-alternative" })
            {
                rules.Add(new JsonObject { ["action"] = "evaluate", ["server"] = tag, ["timeout"] = "900ms" });
                rules.Add(DnsResponse("NOERROR"));
                rules.Add(DnsResponse("NXDOMAIN"));
                rules.Add(DnsResponse("REFUSED"));
            }
            dns["timeout"] = "5s";
            dns["rules"] = rules;
            dns["final"] = "public-dns-alternative-backup";
            return;
        }
        dns["timeout"] = "3s";
        dns["rules"] = new JsonArray(
            new JsonObject { ["action"] = "evaluate", ["server"] = "public-dns", ["timeout"] = "1200ms" },
            DnsResponse("NOERROR"), DnsResponse("NXDOMAIN"), DnsResponse("REFUSED"));
        dns["final"] = "public-dns-backup";
    }

    private static JsonObject DnsResponse(string code) => new()
    {
        ["match_response"] = true,
        ["response_rcode"] = code,
        ["action"] = "respond"
    };
}
