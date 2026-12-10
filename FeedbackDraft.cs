namespace CodegaVpn;

internal sealed record FeedbackDraft(string Subject, string Body)
{
    public const string Recipient = "info@codega.com.tr";
    private const int MaxMailToLength = 1800;

    public static FeedbackDraft Create(string category, string message, string version)
    {
        var label = category switch
        {
            "connection" => "Bağlantı sorunu",
            "update" => "Güncelleme sorunu",
            "suggestion" => "Öneri",
            _ => "Diğer"
        };
        var body = message.ReplaceLineEndings("\r\n");
        return new FeedbackDraft($"CODEGA VPN geri bildirimi · {label}",
            $"Kategori: {label}\r\nSürüm: {version}\r\n\r\n{body}");
    }

    public string? MailTo()
    {
        var address = $"mailto:{Recipient}?subject={Uri.EscapeDataString(Subject)}&body={Uri.EscapeDataString(Body)}";
        return address.Length <= MaxMailToLength ? address : null;
    }

    public string ClipboardText() => $"Alıcı: {Recipient}\r\nKonu: {Subject}\r\n\r\n{Body}";
}
