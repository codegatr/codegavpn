using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Text.Json.Nodes;

namespace CodegaVpn;

internal sealed class DiscordUpdateRelay : IDisposable
{
    private const int ManifestLimit = 4 * 1024 * 1024;
    private const string HostPrefix = "/_codega/";
    private static readonly string[] Domains = ["discord.com", "discordapp.com", "discordapp.net", "discordcdn.com"];
    private readonly HttpListener listener = new();
    private readonly CancellationTokenSource lifetime = new();
    private readonly HttpClient client;
    private readonly SemaphoreSlim slots = new(8, 8);
    private long requests;
    private long responses;
    private long failures;
    public Uri Address { get; }
    public (long Requests, long Responses, long Failures) Activity =>
        (Interlocked.Read(ref requests), Interlocked.Read(ref responses), Interlocked.Read(ref failures));

    public DiscordUpdateRelay(int socksPort)
    {
        using var port = new TcpListener(IPAddress.Loopback, 0);
        port.Start();
        Address = new Uri($"http://127.0.0.1:{((IPEndPoint)port.LocalEndpoint).Port}/");
        port.Stop();
        listener.Prefixes.Add(Address.AbsoluteUri);
        client = new HttpClient(new SocketsHttpHandler
        {
            UseProxy = socksPort != 0,
            Proxy = socksPort == 0 ? null : new WebProxy($"socks5://127.0.0.1:{socksPort}"),
            ConnectCallback = socksPort == 0 ? DiscordSecureDns.ConnectAsync : null,
            AllowAutoRedirect = false,
            ConnectTimeout = TimeSpan.FromSeconds(15),
            SslOptions = new() { EnabledSslProtocols = SslProtocols.Tls13 }
        }) { Timeout = Timeout.InfiniteTimeSpan };
        try { listener.Start(); }
        catch { Dispose(); throw; }
        _ = ListenAsync(lifetime.Token);
    }

    internal static bool IsAllowed(Uri url) => url.Scheme == Uri.UriSchemeHttps && url.IsDefaultPort &&
        url.UserInfo.Length == 0 && Domains.Any(domain => url.IdnHost == domain ||
            url.IdnHost.EndsWith("." + domain, StringComparison.Ordinal));

    internal static Uri? ResolveTarget(string raw)
    {
        if (!raw.StartsWith('/') || raw.StartsWith("//") || raw.Contains('\\') || raw.Contains('#'))
            return null;
        var host = "updates.discord.com";
        if (raw.StartsWith(HostPrefix, StringComparison.Ordinal))
        {
            var end = raw.IndexOf('/', HostPrefix.Length);
            if (end < 0)
                return null;
            host = raw[HostPrefix.Length..end];
            raw = raw[end..];
        }
        if (!Uri.TryCreate("https://" + host + raw, UriKind.Absolute, out var target) ||
            target.IdnHost != host || !IsAllowed(target))
            return null;
        return target;
    }

    internal static string RewriteUrl(string value, Uri address)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var target) || !IsAllowed(target))
            return value;
        return address.AbsoluteUri.TrimEnd('/') + HostPrefix + target.IdnHost + target.PathAndQuery;
    }

    internal static JsonNode? RewriteManifest(JsonNode? value, Uri address)
    {
        if (value is JsonObject obj)
        {
            foreach (var name in obj.Select(pair => pair.Key).ToArray())
            {
                var child = obj[name];
                var rewritten = RewriteManifest(child, address);
                if (!ReferenceEquals(child, rewritten))
                    obj[name] = rewritten;
            }
        }
        else if (value is JsonArray array)
        {
            for (var i = 0; i < array.Count; i++)
            {
                var child = array[i];
                var rewritten = RewriteManifest(child, address);
                if (!ReferenceEquals(child, rewritten))
                    array[i] = rewritten;
            }
        }
        else if (value is JsonValue text && text.TryGetValue<string>(out var url))
        {
            var rewritten = RewriteUrl(url, address);
            if (rewritten != url)
                return JsonValue.Create(rewritten);
        }
        return value;
    }

    private async Task ListenAsync(CancellationToken token)
    {
        try
        {
            while (!token.IsCancellationRequested)
            {
                var context = await listener.GetContextAsync().ConfigureAwait(false);
                if (slots.Wait(0))
                    _ = ServeAsync(context, token);
                else
                {
                    context.Response.StatusCode = 503;
                    context.Response.Close();
                }
            }
        }
        catch (Exception error) when (error is HttpListenerException or ObjectDisposedException) { }
    }

    private async Task ServeAsync(HttpListenerContext context, CancellationToken token)
    {
        try
        {
            var request = context.Request;
            var response = context.Response;
            response.KeepAlive = false;
            if (!string.Equals(request.UserHostName, Address.Authority, StringComparison.Ordinal) ||
                request.RemoteEndPoint is null || !IPAddress.IsLoopback(request.RemoteEndPoint.Address) ||
                request.HttpMethod is not ("GET" or "HEAD") || request.HasEntityBody ||
                ResolveTarget(request.RawUrl ?? "") is not { } target)
            {
                response.StatusCode = 403;
                return;
            }

            using var budget = CancellationTokenSource.CreateLinkedTokenSource(token);
            Interlocked.Increment(ref requests);
            budget.CancelAfter(TimeSpan.FromMinutes(5));
            using var upstreamRequest = new HttpRequestMessage(new HttpMethod(request.HttpMethod), target);
            upstreamRequest.Headers.AcceptEncoding.ParseAdd("identity");
            foreach (var name in new[] { "Range", "If-Range", "User-Agent" })
                if (request.Headers[name] is { } header)
                    upstreamRequest.Headers.TryAddWithoutValidation(name, header);

            using var upstream = await client.SendAsync(upstreamRequest,
                HttpCompletionOption.ResponseHeadersRead, budget.Token).ConfigureAwait(false);
            response.StatusCode = (int)upstream.StatusCode;
            if (response.StatusCode >= 400)
                Interlocked.Increment(ref failures);
            else
                Interlocked.Increment(ref responses);
            if (upstream.Headers.Location is { } location && response.StatusCode is >= 300 and < 400)
            {
                var redirect = new Uri(target, location);
                if (!IsAllowed(redirect))
                {
                    response.StatusCode = 502;
                    return;
                }
                response.RedirectLocation = RewriteUrl(redirect.AbsoluteUri, Address);
                return;
            }

            response.ContentType = upstream.Content.Headers.ContentType?.ToString() ?? "application/octet-stream";
            if (request.HttpMethod == "HEAD")
            {
                response.ContentLength64 = upstream.Content.Headers.ContentLength ?? 0;
                return;
            }

            await using var stream = await upstream.Content.ReadAsStreamAsync(budget.Token).ConfigureAwait(false);
            if (upstream.IsSuccessStatusCode && upstream.Content.Headers.ContentType?.MediaType == "application/json")
            {
                var bytes = new byte[ManifestLimit + 1];
                var length = await stream.ReadAtLeastAsync(bytes, bytes.Length, false, budget.Token).ConfigureAwait(false);
                if (length > ManifestLimit)
                    throw new InvalidDataException("Discord güncelleme bildirimi çok büyük.");
                var manifest = JsonNode.Parse(bytes.AsSpan(0, length));
                var result = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(RewriteManifest(manifest, Address));
                response.ContentLength64 = result.Length;
                await response.OutputStream.WriteAsync(result, budget.Token).ConfigureAwait(false);
                return;
            }
            if (upstream.Content.Headers.ContentRange is { } range)
                response.Headers["Content-Range"] = range.ToString();
            if (upstream.Headers.AcceptRanges.Count > 0)
                response.Headers["Accept-Ranges"] = string.Join(", ", upstream.Headers.AcceptRanges);
            if (upstream.Content.Headers.ContentLength is { } size)
                response.ContentLength64 = size;
            else
                response.SendChunked = true;
            await stream.CopyToAsync(response.OutputStream, budget.Token).ConfigureAwait(false);
        }
        catch (Exception error) when (error is HttpRequestException or IOException or OperationCanceledException
                                      or HttpListenerException or InvalidOperationException or System.Text.Json.JsonException)
        {
            Interlocked.Increment(ref failures);
            try { context.Response.StatusCode = 502; }
            catch (Exception failure) when (failure is InvalidOperationException or ObjectDisposedException) { }
        }
        finally
        {
            try { context.Response.Close(); }
            catch (Exception error) when (error is HttpListenerException or ObjectDisposedException) { }
            slots.Release();
        }
    }

    public void Dispose()
    {
        lifetime.Cancel();
        listener.Close();
        client.Dispose();
        lifetime.Dispose();
    }
}
