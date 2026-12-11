using System.Windows;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace CodegaVpn;

public partial class FeedbackDialog : Window
{
    private readonly CancellationTokenSource lifetime = new();
    private bool closed;
    private Uri? feedbackEndpoint;

    public FeedbackDialog()
    {
        InitializeComponent();
        Loaded += async (_, _) => await CheckServiceAsync();
    }

    private async void CheckService_Click(object sender, RoutedEventArgs e) => await CheckServiceAsync();

    private async Task CheckServiceAsync()
    {
        if (!CheckFeedbackServiceButton.IsEnabled || closed)
            return;
        CheckFeedbackServiceButton.IsEnabled = false;
        FeedbackServiceStatus.Text = "Gönderim sunucusu denetleniyor…";
        feedbackEndpoint = null;
        SendFeedbackButton.Visibility = Visibility.Collapsed;

        var endpoint = await FeedbackClient.FindEndpointAsync(lifetime.Token);
        if (closed)
            return;

        feedbackEndpoint = endpoint;
        SendFeedbackButton.Visibility = endpoint is null ? Visibility.Collapsed : Visibility.Visible;
        FeedbackServiceStatus.Text = endpoint is null
            ? "Sunucuya ulaşılamadı. E-posta taslağı kullanılabilir."
            : "Uygulama içinden gönderim kullanılabilir.";
        CheckFeedbackServiceButton.IsEnabled = true;
    }

    private FeedbackDraft? ReadDraft()
    {
        var message = Message.Text.Trim();
        if (message.Length is >= 10 and <= 2000 && Category.SelectedValue is string category)
            return FeedbackDraft.Create(category, message, ReleaseVersion.Current.ToString());

        FeedbackStatus.Text = "Mesajınız 10 ile 2.000 karakter arasında olmalı.";
        Message.Focus();
        return null;
    }

    private void OpenMail_Click(object sender, RoutedEventArgs e)
    {
        var draft = ReadDraft();
        if (draft is null)
            return;
        if (draft.MailTo() is not { } address)
        {
            FeedbackStatus.Text = "Bu taslak uzun. Metni kopyalayıp e-posta uygulamanıza yapıştırabilirsiniz.";
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo(address) { UseShellExecute = true })?.Dispose();
            FeedbackStatus.Text = "Taslağı e-posta uygulamanızda gözden geçirip gönderebilirsiniz.";
        }
        catch (Exception error) when (error is Win32Exception or InvalidOperationException)
        {
            FeedbackStatus.Text = "E-posta uygulaması açılamadı. Metni kopyalayabilirsiniz.";
        }
    }

    private void CopyFeedback_Click(object sender, RoutedEventArgs e)
    {
        var draft = ReadDraft();
        if (draft is null)
            return;

        try
        {
            Clipboard.SetText(draft.ClipboardText());
            FeedbackStatus.Text = "Alıcı, konu ve mesaj panoya kopyalandı.";
        }
        catch (ExternalException)
        {
            FeedbackStatus.Text = "Pano kullanılamadı. Metin bu pencerede duruyor.";
        }
    }

    private async void Send_Click(object sender, RoutedEventArgs e)
    {
        if (!SendFeedbackButton.IsEnabled || feedbackEndpoint is not { } endpoint || Category.SelectedValue is not string category)
            return;

        var message = Message.Text.Trim();
        if (message.Length is < 10 or > 2000)
        {
            FeedbackStatus.Text = "Mesajınız 10 ile 2.000 karakter arasında olmalı.";
            Message.Focus();
            return;
        }

        SendFeedbackButton.IsEnabled = Category.IsEnabled = CheckFeedbackServiceButton.IsEnabled = false;
        Message.IsReadOnly = true;
        FeedbackStatus.Text = "Gönderiliyor…";
        var result = await FeedbackClient.SendAsync(endpoint, category, message, lifetime.Token);
        if (closed)
            return;

        FeedbackStatus.Text = result switch
        {
            FeedbackResult.Sent => "Geri bildiriminiz gönderildi.",
            FeedbackResult.Invalid => "Geri bildirim doğrulanamadı. Metni kontrol edin.",
            FeedbackResult.RateLimited => "Gönderim sınırına ulaşıldı. Daha sonra tekrar deneyin.",
            _ => "Sunucuya ulaşılamadı. Mesajınızı e-posta taslağı olarak açabilirsiniz."
        };
        if (result == FeedbackResult.Sent)
            Message.Clear();
        if (result == FeedbackResult.Unavailable)
        {
            feedbackEndpoint = null;
            SendFeedbackButton.Visibility = Visibility.Collapsed;
            FeedbackServiceStatus.Text = "Sunucu yeniden kontrol edilebilir.";
        }
        SendFeedbackButton.IsEnabled = Category.IsEnabled = CheckFeedbackServiceButton.IsEnabled = true;
        Message.IsReadOnly = false;
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    protected override void OnClosed(EventArgs e)
    {
        closed = true;
        lifetime.Cancel();
        lifetime.Dispose();
        base.OnClosed(e);
    }
}
