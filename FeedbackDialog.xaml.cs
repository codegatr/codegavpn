using System.Windows;
using System.Windows.Controls;

namespace CodegaVpn;

public partial class FeedbackDialog : Window
{
    private readonly CancellationTokenSource lifetime = new();
    private bool closed;

    public FeedbackDialog() => InitializeComponent();

    private async void Send_Click(object sender, RoutedEventArgs e)
    {
        if (!SendFeedbackButton.IsEnabled || Category.SelectedValue is not string category)
            return;

        var message = Message.Text.Trim();
        if (message.Length is < 10 or > 2000)
        {
            FeedbackStatus.Text = "Mesajınız 10 ile 2.000 karakter arasında olmalı.";
            Message.Focus();
            return;
        }

        SendFeedbackButton.IsEnabled = Category.IsEnabled = false;
        Message.IsReadOnly = true;
        FeedbackStatus.Text = "Gönderiliyor…";
        var result = await FeedbackClient.SendAsync(category, message, lifetime.Token);
        if (closed)
            return;

        FeedbackStatus.Text = result switch
        {
            FeedbackResult.Sent => "Geri bildiriminiz gönderildi.",
            FeedbackResult.Invalid => "Geri bildirim doğrulanamadı. Metni kontrol edin.",
            FeedbackResult.RateLimited => "Gönderim sınırına ulaşıldı. Daha sonra tekrar deneyin.",
            _ => "Geri bildirim hizmetine ulaşılamadı. Mesajınız bu pencerede duruyor."
        };
        if (result == FeedbackResult.Sent)
            Message.Clear();
        SendFeedbackButton.IsEnabled = Category.IsEnabled = true;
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
