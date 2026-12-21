using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text.Json;

namespace CodegaVpn;

internal static class DiscordSecureDns
{
    private sealed record Resolver(string Name, Uri Endpoint, HttpClient Client);
    private static readonly Resolver[] Resolvers =
    [
        Create("Google", "https://dns.google/resolve", "8.8.8.8", "8.8.4.4"),
        Create("Cloudflare", "https://cloudflare-dns.com/dns-query", "1.1.1.1", "1.0.0.1")
    ];

    private static Resolver Create(string name, string url, params string[] addresses)
    {
        var ips = addresses.Select(IPAddress.Parse).ToArray();
        var client = new HttpClient(new SocketsHttpHandler
        {
            UseProxy = false,
            AllowAutoRedirect = false,
            ConnectTimeout = TimeSpan.FromSeconds(4),
            ConnectCallback = (context, token) => ConnectAddressesAsync(ips, context.DnsEndPoint.Port, token)
        })
        {
            Timeout = TimeSpan.FromSeconds(5),
            MaxResponseContentBufferSize = 65536
        };
        return new Resolver(name, new Uri(url), client);
    }

    internal static async ValueTask<Stream> ConnectAsync(SocketsHttpConnectionContext context, CancellationToken cancellationToken)
    {
        var host = context.DnsEndPoint.Host;
        if (!Uri.TryCreate($"https://{host}/", UriKind.Absolute, out var target) || !DiscordUpdateRelay.IsAllowed(target))
            throw new HttpRequestException("Discord DNS alan adı doğrulanamadı.");

        foreach (var resolver in Resolvers)
        {
            var addresses = await LookupAsync(resolver, host, cancellationToken);
            if (addresses.Length == 0)
                continue;
            try { return await ConnectAddressesAsync(addresses, context.DnsEndPoint.Port, cancellationToken); }
            catch (HttpRequestException) when (!cancellationToken.IsCancellationRequested) { }
        }
        throw new HttpRequestException("Google ve Cloudflare şifreli DNS üzerinden Discord bağlantısı kurulamadı.");
    }

    internal static async Task<string> InspectAsync(CancellationToken cancellationToken)
    {
        var results = await Task.WhenAll(Resolvers.Select(async resolver =>
        {
            var addresses = await LookupAsync(resolver, "updates.discord.com", cancellationToken);
            return $"{resolver.Name} {(addresses.Length > 0 ? "erişilebilir" : "yanıt alınamadı")}";
        }));
        return $"Discord şifreli DNS — {string.Join(" · ", results)}";
    }

    private static async Task<IPAddress[]> LookupAsync(Resolver resolver, string host, CancellationToken token)
    {
        var answers = await Task.WhenAll(QueryAsync(resolver, host, 1, token), QueryAsync(resolver, host, 28, token));
        return answers.SelectMany(result => result).Distinct().Take(8).ToArray();
    }

    private static async Task<IPAddress[]> QueryAsync(Resolver resolver, string host, int type, CancellationToken token)
    {
        try
        {
            var uri = new UriBuilder(resolver.Endpoint) { Query = $"name={Uri.EscapeDataString(host)}&type={type}" }.Uri;
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            request.Headers.Accept.ParseAdd("application/dns-json");
            using var response = await resolver.Client.SendAsync(request, token);
            response.EnsureSuccessStatusCode();
            using var json = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token));
            return ReadAddresses(json.RootElement, type);
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException or JsonException or InvalidOperationException)
        {
            return [];
        }
    }

    internal static IPAddress[] ReadAddresses(JsonElement response, int type)
    {
        if (response.ValueKind != JsonValueKind.Object ||
            !response.TryGetProperty("Status", out var status) || status.ValueKind != JsonValueKind.Number ||
            !status.TryGetInt32(out var code) || code != 0 ||
            !response.TryGetProperty("Answer", out var answers) || answers.ValueKind != JsonValueKind.Array)
            return [];

        var result = new List<IPAddress>();
        foreach (var answer in answers.EnumerateArray())
        {
            if (answer.ValueKind != JsonValueKind.Object || !answer.TryGetProperty("type", out var recordType) ||
                recordType.ValueKind != JsonValueKind.Number || !recordType.TryGetInt32(out var number) || number != type ||
                !answer.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.String ||
                !IPAddress.TryParse(data.GetString(), out var address) || !IsPublic(address))
                continue;
            result.Add(address);
        }
        return result.ToArray();
    }

    private static bool IsPublic(IPAddress address)
    {
        var bytes = address.GetAddressBytes();
        if (address.AddressFamily == AddressFamily.InterNetworkV6)
            return (bytes[0] & 0xe0) == 0x20;
        return bytes[0] is > 0 and < 224 and not (10 or 127) &&
            !(bytes[0] == 100 && bytes[1] is >= 64 and <= 127) &&
            !(bytes[0] == 169 && bytes[1] == 254) &&
            !(bytes[0] == 172 && bytes[1] is >= 16 and <= 31) &&
            !(bytes[0] == 192 && bytes[1] is 0 or 168) &&
            !(bytes[0] == 198 && bytes[1] is 18 or 19);
    }

    private static async ValueTask<Stream> ConnectAddressesAsync(IPAddress[] addresses, int port, CancellationToken token)
    {
        foreach (var address in addresses)
        {
            using var attempt = CancellationTokenSource.CreateLinkedTokenSource(token);
            attempt.CancelAfter(TimeSpan.FromSeconds(2));
            var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
            try
            {
                await socket.ConnectAsync(address, port, attempt.Token);
                return new NetworkStream(socket, ownsSocket: true);
            }
            catch (Exception error) when (error is SocketException or OperationCanceledException)
            {
                socket.Dispose();
                token.ThrowIfCancellationRequested();
            }
        }
        throw new HttpRequestException("Şifreli DNS bağlantı adreslerine ulaşılamadı.");
    }
}
