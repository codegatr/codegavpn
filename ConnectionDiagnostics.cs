using System.IO;
using System.Diagnostics;
using System.Net.Http;
using System.Net.WebSockets;
using System.Text.Json;

namespace CodegaVpn;

internal static class ConnectionDiagnostics
{
    internal static readonly Uri DiscordWeb = new("https://discord.com/app");
    private static readonly Uri DiscordUpdate = new(
        "https://updates.discord.com/distributions/app/manifests/latest?channel=stable&platform=win&arch=x64");
    private static readonly Uri DiscordGateway = new("wss://gateway.discord.gg/?v=10&encoding=json");
    private static readonly Uri DiscordApi = new("https://discord.com/api/v10/gateway");

    public static async Task<string[]> RunAsync(CancellationToken cancellationToken)
    {
        using var client = new HttpClient(new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            ConnectTimeout = TimeSpan.FromSeconds(6)
        });
        return await RunAsync(client, DiscordGateway, cancellationToken);
    }

    internal static Task<string[]> RunAsync(HttpClient client, Uri gateway, CancellationToken cancellationToken) =>
        Task.WhenAll(
            DiscordSecureDns.InspectAsync(cancellationToken),
            InspectHttpAsync(client, "Genel internet", new Uri("https://www.microsoft.com/"), cancellationToken),
            InspectHttpAsync(client, "Discord web", DiscordWeb, cancellationToken),
            InspectHttpAsync(client, "Discord HTTP API", DiscordApi, cancellationToken),
            InspectHttpAsync(client, "Discord güncelleme sunucusu", DiscordUpdate, cancellationToken),
            InspectGatewayAsync(gateway, cancellationToken),
            InspectHttpAsync(client, "CODEGA sürüm sunucusu", ReleaseUpdates.StableFeed, cancellationToken));

    private static async Task<string> InspectHttpAsync(HttpClient client, string name, Uri url, CancellationToken cancellationToken)
    {
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        budget.CancelAfter(TimeSpan.FromSeconds(8));
        var elapsed = Stopwatch.StartNew();
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.UserAgent.ParseAdd($"CODEGA-VPN/{ReleaseVersion.Current}");
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, budget.Token);
            return response.IsSuccessStatusCode ? $"{name} — Erişilebilir ({elapsed.ElapsedMilliseconds} ms)"
                : $"{name} — Sunucu HTTP {(int)response.StatusCode} döndürdü ({elapsed.ElapsedMilliseconds} ms)";
        }
        catch (HttpRequestException error)
        {
            var detail = error.HttpRequestError switch
            {
                HttpRequestError.NameResolutionError => "DNS çözümlemesi başarısız",
                HttpRequestError.SecureConnectionError => "TLS bağlantısı başarısız",
                _ => "Bağlantı kurulamadı"
            };
            return $"{name} — {detail}";
        }
        catch (OperationCanceledException)
        {
            return $"{name} — Zaman aşımı";
        }
    }

    private static async Task<string> InspectGatewayAsync(Uri url, CancellationToken cancellationToken)
    {
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        budget.CancelAfter(TimeSpan.FromSeconds(8));
        var elapsed = Stopwatch.StartNew();
        try
        {
            using var socket = new ClientWebSocket();
            await socket.ConnectAsync(url, budget.Token);
            var buffer = new byte[4096];
            using var body = new MemoryStream();
            ValueWebSocketReceiveResult message;
            do
            {
                message = await socket.ReceiveAsync(buffer.AsMemory(), budget.Token);
                if (message.MessageType != WebSocketMessageType.Text || body.Length + message.Count > 16384)
                    return "Discord ağ geçidi — Beklenmeyen yanıt";

                body.Write(buffer, 0, message.Count);
            }
            while (!message.EndOfMessage);

            using var document = JsonDocument.Parse(body.ToArray());
            var root = document.RootElement;
            return root.ValueKind == JsonValueKind.Object && root.TryGetProperty("op", out var opcode) &&
                opcode.ValueKind == JsonValueKind.Number && opcode.TryGetInt32(out var value) && value == 10
                ? $"Discord ağ geçidi — Erişilebilir ({elapsed.ElapsedMilliseconds} ms)"
                : "Discord ağ geçidi — Beklenmeyen yanıt";
        }
        catch (OperationCanceledException)
        {
            return "Discord ağ geçidi — Zaman aşımı";
        }
        catch (WebSocketException)
        {
            return "Discord ağ geçidi — WebSocket bağlantısı kurulamadı";
        }
        catch (JsonException)
        {
            return "Discord ağ geçidi — Geçersiz yanıt";
        }
    }
}
