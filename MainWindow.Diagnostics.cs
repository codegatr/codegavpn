using System.Windows;

namespace CodegaVpn;

public partial class MainWindow
{
    private async void CheckConnection_Click(object sender, RoutedEventArgs e)
    {
        CheckConnectionButton.IsEnabled = false;
        CopyConnectionDiagnosticsButton.Visibility = Visibility.Collapsed;
        ConnectionDiagnosticStatus.Visibility = Visibility.Visible;
        ConnectionDiagnosticStatus.Text = "Bağlantılar denetleniyor…";
        var connection = tunnel.IsRunning ? ActiveRoutingStatus() : "Windows doğrudan bağlantısı";
        var observedSession = tunnelTraffic;
        var wasRunning = tunnel.IsRunning;
        var results = await ConnectionDiagnostics.RunAsync(updateLifetime.Token);
        if (closed)
            return;

        var context = wasRunning != tunnel.IsRunning || !ReferenceEquals(observedSession, tunnelTraffic)
            ? "Test sırasında bağlantı değişti. Sonucu yeniden denetleyin."
            : connection;
        ConnectionDiagnosticStatus.Text = string.Join(Environment.NewLine, new[]
            { $"CODEGA VPN {ReleaseVersion.Current}", context }.Concat(results));
        CopyConnectionDiagnosticsButton.Visibility = Visibility.Visible;
        CheckConnectionButton.IsEnabled = true;
    }

    private void CopyConnectionDiagnostics_Click(object sender, RoutedEventArgs e)
    {
        try { Clipboard.SetText(ConnectionDiagnosticStatus.Text); }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            ShowError("Tanılama sonucu panoya kopyalanamadı.");
        }
    }

    private async void OpenDiscord_Click(object sender, RoutedEventArgs e) =>
        await OpenLocalBrowserAsync(ConnectionDiagnostics.DiscordWeb);
}
