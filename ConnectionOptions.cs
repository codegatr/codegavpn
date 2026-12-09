using System.IO;
using System.Buffers.Binary;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace CodegaVpn;

internal sealed record ConnectionOptions(string Dns, string[] DirectApps, bool CompatibilityMode = false)
{
    public const int MaxApps = 12;
    private const int MaxPathLength = 400;
    private const int MaxSettingsBytes = 32768;
    public const string StandardDns = "cloudflare";
    public static ConnectionOptions Default => new(StandardDns, []);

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
        value?.Dns is "quad9" or "adguard" ? value.Dns : StandardDns,
        (value?.DirectApps ?? []).Where(IsExecutablePath)
            .Distinct(StringComparer.OrdinalIgnoreCase).Take(MaxApps).ToArray(), value?.CompatibilityMode == true);
}

internal static class TunnelConfiguration
{
    public static void Apply(JsonObject definition, int proxyPort, ConnectionOptions options)
    {
        var proxy = definition["outbounds"]!.AsArray().Single(outbound => outbound!["tag"]!.GetValue<string>() == "local-access")!;
        proxy["server_port"] = proxyPort;

        if (options.CompatibilityMode)
        {
            var tun = definition["inbounds"]!.AsArray().Single()!;
            tun["strict_route"] = false;
            tun["dns_mode"] = "disabled";

            var route = definition["route"]!.AsObject();
            route.Remove("rules");
            route.Remove("default_domain_resolver");
            definition.Remove("dns");
            definition["outbounds"]!.AsArray().Remove(proxy);
            return;
        }

        var (server, host) = options.Dns switch
        {
            "quad9" => ("9.9.9.9", "dns.quad9.net"),
            "adguard" => ("94.140.14.14", "dns.adguard-dns.com"),
            _ => (null, null)
        };
        if (server is not null)
        {
            var resolver = definition["dns"]!["servers"]!.AsArray().Single(item => item!["tag"]!.GetValue<string>() == "public-dns")!;
            resolver["server"] = server;
            resolver["tls"] = new JsonObject { ["server_name"] = host };
            resolver["headers"] = new JsonObject { ["Host"] = host };
        }

        if (options.DirectApps.Length > 0)
        {
            var rules = definition["route"]!["rules"]!.AsArray();
            rules.Insert(2, new JsonObject
            {
                ["process_path_regex"] = JsonSerializer.SerializeToNode(options.DirectApps.Select(path => $@"(?i)^{Regex.Escape(path)}\z")),
                ["outbound"] = "network"
            });
        }
    }
}
