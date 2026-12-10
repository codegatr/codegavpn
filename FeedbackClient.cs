using System.Net;
using System.Net.Http;
using System.Net.Http.Json;

namespace CodegaVpn;

internal enum FeedbackResult { Sent, Invalid, RateLimited, Unavailable }

internal static class FeedbackClient
{
    private static readonly Uri DirectAdmin = new("https://vpn.codega.tr/feedback.php");
    private static readonly Uri Original = new("https://vpn.codega.com.tr/api/feedback");
    private static readonly HttpClient Client = new(new HttpClientHandler { AllowAutoRedirect = false })
    {
        Timeout = TimeSpan.FromSeconds(22)
    };

    internal static async Task<Uri?> FindEndpointAsync(HttpClient client, CancellationToken cancellationToken)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(3));
        var direct = ProbeAsync(client, DirectAdmin, new Uri(DirectAdmin, "?status=1"), deadline.Token);
        var original = ProbeAsync(client, Original, new Uri(Original, "feedback/status"), deadline.Token);
        var first = await Task.WhenAny(direct, original);
        var endpoint = await first;
        if (endpoint is not null)
        {
            await deadline.CancelAsync();
            return endpoint;
        }
        return await (ReferenceEquals(first, direct) ? original : direct);
    }

    private static async Task<Uri?> ProbeAsync(HttpClient client, Uri endpoint, Uri readiness,
        CancellationToken cancellationToken)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, readiness);
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            return response.StatusCode == HttpStatusCode.NoContent ? endpoint : null;
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException)
        {
            return null;
        }
    }

    public static Task<Uri?> FindEndpointAsync(CancellationToken cancellationToken) =>
        FindEndpointAsync(Client, cancellationToken);

    public static Task<FeedbackResult> SendAsync(Uri endpoint, string category, string message,
        CancellationToken cancellationToken) => SendAsync(Client, endpoint, category, message, cancellationToken);

    internal static async Task<FeedbackResult> SendAsync(HttpClient client, Uri endpoint, string category, string message,
        CancellationToken cancellationToken)
    {
        message = message.Trim();
        if (message.Length is < 10 or > 2000 || category is not ("connection" or "update" or "suggestion" or "other"))
            return FeedbackResult.Invalid;
        if (endpoint != DirectAdmin && endpoint != Original)
            return FeedbackResult.Unavailable;

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, endpoint)
            {
                Content = JsonContent.Create(new { category, message, version = ReleaseVersion.Current.ToString() })
            };
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            return response.StatusCode switch
            {
                HttpStatusCode.NoContent => FeedbackResult.Sent,
                HttpStatusCode.BadRequest => FeedbackResult.Invalid,
                HttpStatusCode.TooManyRequests => FeedbackResult.RateLimited,
                _ => FeedbackResult.Unavailable
            };
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException)
        {
            return FeedbackResult.Unavailable;
        }
    }
}
