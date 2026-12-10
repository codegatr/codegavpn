using System.Threading.RateLimiting;
using Codega.Feedback;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.HttpOverrides;

var builder = WebApplication.CreateBuilder(args);
if (builder.Configuration["urls"] is null)
    builder.WebHost.UseUrls("http://127.0.0.1:5077");

builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = 24 * 1024);
builder.Services.AddSingleton<FeedbackMailer>();
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
        !HttpMethods.IsPost(context.Request.Method) ? RateLimitPartition.GetNoLimiter("readiness") :
        RateLimitPartition.GetFixedWindowLimiter("mailbox", _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 45,
            Window = TimeSpan.FromHours(1)
        }));
    options.AddPolicy("feedback", context =>
        RateLimitPartition.GetFixedWindowLimiter(context.Connection.RemoteIpAddress?.ToString() ?? "unknown", _ =>
            new FixedWindowRateLimiterOptions { PermitLimit = 6, Window = TimeSpan.FromMinutes(10) }));
});

var app = builder.Build();
app.UseForwardedHeaders(new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedFor,
    ForwardLimit = 1
});
app.Use(async (context, next) =>
{
    context.Response.Headers.CacheControl = "no-store";
    await next();
});
app.UseRateLimiter();

app.MapGet("/api/feedback/status", (FeedbackMailer mailer) =>
    mailer.IsConfigured ? Results.NoContent() : Results.StatusCode(StatusCodes.Status503ServiceUnavailable));

app.MapPost("/api/feedback", async (FeedbackRequest request, FeedbackMailer mailer, CancellationToken cancellationToken) =>
{
    if (!ValidatedFeedback.TryCreate(request, out var feedback))
        return Results.BadRequest();

    try
    {
        if (!await mailer.TrySendAsync(feedback!, cancellationToken))
            return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
        return Results.NoContent();
    }
    catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
    {
        return Results.StatusCode(StatusCodes.Status504GatewayTimeout);
    }
    catch (Exception error) when (error is MailKit.CommandException or MailKit.ProtocolException or MailKit.Security.AuthenticationException
        or MailKit.Security.SslHandshakeException or IOException or System.Net.Sockets.SocketException)
    {
        app.Logger.LogWarning("Feedback SMTP transport failed ({ErrorType}).", error.GetType().Name);
        return Results.StatusCode(StatusCodes.Status502BadGateway);
    }
}).RequireRateLimiting("feedback");

app.Run();
