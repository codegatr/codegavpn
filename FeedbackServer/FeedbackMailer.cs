using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;
using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;

namespace Codega.Feedback;

internal sealed record FeedbackRequest(string? Category, string? Message, string? Version);

internal sealed partial record ValidatedFeedback(string Category, string Message, string Version)
{
    [GeneratedRegex(@"\A[0-9]{1,9}\.[0-9]{1,9}\.[0-9]{1,9}(?:-preview\.[0-9]{1,9})?\z", RegexOptions.CultureInvariant)]
    private static partial Regex VersionPattern();

    public static bool TryCreate(FeedbackRequest request, [NotNullWhen(true)] out ValidatedFeedback? feedback)
    {
        feedback = null;
        var category = request.Category switch
        {
            "connection" => "Bağlantı",
            "update" => "Güncelleme",
            "suggestion" => "Öneri",
            "other" => "Diğer",
            _ => null
        };
        var text = request.Message?.Trim();
        if (category is null || text is not { Length: >= 10 and <= 2000 } ||
            text.Any(c => char.IsControl(c) && c is not ('\r' or '\n' or '\t')) ||
            request.Version is not { Length: <= 42 } version || !VersionPattern().IsMatch(version))
            return false;

        feedback = new ValidatedFeedback(category, text, version);
        return true;
    }
}

internal sealed class FeedbackMailer(IConfiguration settings)
{
    private readonly string? sender = settings["Feedback:Sender"];
    private readonly string? recipient = settings["Feedback:Recipient"];
    private readonly string? appPassword = ReadPassword(settings);

    internal bool IsConfigured => appPassword is { Length: 16 } &&
        MailboxAddress.TryParse(sender, out _) && MailboxAddress.TryParse(recipient, out _);

    private static string? ReadPassword(IConfiguration settings)
    {
        if (settings["Feedback:AppPassword"] is { } value)
            return value.Replace(" ", "").Trim();

        var directory = Environment.GetEnvironmentVariable("CREDENTIALS_DIRECTORY");
        if (directory is null)
            return null;

        try { return File.ReadAllText(Path.Combine(directory, "gmail-app-password")).Replace(" ", "").Trim(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return null; }
    }

    internal static MimeMessage CreateMessage(MailboxAddress from, MailboxAddress to, ValidatedFeedback feedback)
    {
        var mail = new MimeMessage();
        mail.From.Add(from);
        mail.To.Add(to);
        mail.Subject = $"CODEGA VPN geri bildirimi · {feedback.Category}";
        mail.Body = new TextPart("plain")
        {
            Text = $"Kategori: {feedback.Category}\nSürüm: {feedback.Version}\n\n{feedback.Message}"
        };
        return mail;
    }

    public async Task<bool> TrySendAsync(ValidatedFeedback feedback, CancellationToken cancellationToken)
    {
        if (appPassword is not { Length: 16 } || !MailboxAddress.TryParse(sender, out var from) ||
            !MailboxAddress.TryParse(recipient, out var to))
            return false;

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        using var client = new SmtpClient();
        await client.ConnectAsync("smtp.gmail.com", 587, SecureSocketOptions.StartTls, timeout.Token);
        await client.AuthenticateAsync(from.Address, appPassword, timeout.Token);
        var request = new SmtpSendRequest(CreateMessage(from, to, feedback));
        var result = await client.SendAsync(FormatOptions.Default, request, timeout.Token);
        return result.AcceptedRecipients.Any();
    }
}
