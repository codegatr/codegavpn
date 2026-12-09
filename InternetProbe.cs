using System.Net.Http;

namespace CodegaVpn;

internal sealed class InternetProbe : IDisposable
{
    private readonly HttpClient client = new(new SocketsHttpHandler
    {
        UseProxy = false,
        AllowAutoRedirect = false,
        PooledConnectionLifetime = TimeSpan.Zero,
        ConnectTimeout = TimeSpan.FromSeconds(3)
    }) { Timeout = Timeout.InfiniteTimeSpan };

    public Task<bool> IsReachableAsync() => IsReachableAsync(
        new Uri("https://www.microsoft.com/"), new Uri("https://www.cloudflare.com/"));

    internal async Task<bool> IsReachableAsync(Uri first, Uri second)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        var a = ProbeAsync(first, timeout.Token);
        var b = ProbeAsync(second, timeout.Token);
        var completed = await Task.WhenAny(a, b);
        if (!await completed)
            return await (ReferenceEquals(completed, a) ? b : a);

        await timeout.CancelAsync();
        return true;
    }

    private async Task<bool> ProbeAsync(Uri uri, CancellationToken cancellationToken)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Head, uri);
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            return true;
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException or ObjectDisposedException)
        {
            return false;
        }
    }

    public void Dispose() => client.Dispose();
}
