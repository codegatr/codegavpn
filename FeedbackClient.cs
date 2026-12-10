using System.Net;
using System.Net.Http;
using System.Net.Http.Json;

namespace CodegaVpn;

internal enum FeedbackResult { Sent, Invalid, RateLimited, Unavailable }

internal static class FeedbackClient
{
    private static readonly Uri Endpoint = new("https://vpn.codega.com.tr/api/feedback");
    private static readonly HttpClient Client = new(new HttpClientHandler { AllowAutoRedirect = false })
    {
        Timeout = TimeSpan.FromSeconds(22)
    };

    internal static async Task<bool> IsAvailableAsync(HttpClient client, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(3));
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(Endpoint, "feedback/status"));
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            return response.StatusCode == HttpStatusCode.NoContent;
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException)
        {
            return false;
        }
    }

    public static Task<bool> IsAvailableAsync(CancellationToken cancellationToken) =>
        IsAvailableAsync(Client, cancellationToken);

    public static Task<FeedbackResult> SendAsync(string category, string message, CancellationToken cancellationToken) =>
        SendAsync(Client, category, message, cancellationToken);

    internal static async Task<FeedbackResult> SendAsync(HttpClient client, string category, string message,
        CancellationToken cancellationToken)
    {
        message = message.Trim();
        if (message.Length is < 10 or > 2000 || category is not ("connection" or "update" or "suggestion" or "other"))
            return FeedbackResult.Invalid;

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, Endpoint)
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
