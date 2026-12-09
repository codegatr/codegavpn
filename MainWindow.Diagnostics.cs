using System.Windows;

namespace CodegaVpn;

public partial class MainWindow
{
    private async void CheckConnection_Click(object sender, RoutedEventArgs e)
    {
        CheckConnectionButton.IsEnabled = false;
        ConnectionDiagnosticStatus.Visibility = Visibility.Visible;
        ConnectionDiagnosticStatus.Text = "Bağlantılar denetleniyor…";
        var results = await ConnectionDiagnostics.RunAsync(updateLifetime.Token);
        if (closed)
            return;

        ConnectionDiagnosticStatus.Text = string.Join(Environment.NewLine, results);
        CheckConnectionButton.IsEnabled = true;
    }

    private async void OpenDiscord_Click(object sender, RoutedEventArgs e) =>
        await OpenLocalBrowserAsync(ConnectionDiagnostics.DiscordWeb);
}
