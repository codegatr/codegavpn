using System.Windows;
using System.Net.Http;
using System.IO;
using System.Text.Json;

namespace CodegaVpn;

public partial class MainWindow
{
    private DiscordUpdateRelay? discordRelay;

    private async void RepairDiscord_Click(object sender, RoutedEventArgs e)
    {
        if (starting || exiting || applyingUpdate)
            return;
        if (discordRelay is not null)
        {
            try
            {
                DiscordUpdateSettings.Restore();
                discordRelay.Dispose();
                discordRelay = null;
                RepairDiscordButton.Content = "Discord masaüstünü onar";
                DiscordRepairStatus.Text = "Discord güncelleme ayarı geri yüklendi. Bir sonraki açılışta uygulanır.";
            }
            catch (Exception error) { ShowError(error.Message); }
            return;
        }
        if (MessageBox.Show(this, "Discord kapatılıp yeniden açılacak. Devam edilsin mi?", "Discord masaüstünü onar",
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;

        starting = true;
        RepairDiscordButton.IsEnabled = false;
        DiscordRepairStatus.Visibility = Visibility.Visible;
        DiscordRepairStatus.Text = "Discord güncelleme bağlantısı deneniyor…";
        RenderStatus();
        try
        {
            DiscordUpdateSettings.Restore();
            await session.StartAsync();
            if (closed || exiting)
                return;
            discordRelay = new DiscordUpdateRelay(session.ProxyPort);
            using var client = new HttpClient(new HttpClientHandler { UseProxy = false })
            {
                Timeout = TimeSpan.FromSeconds(20),
                MaxResponseContentBufferSize = 4 * 1024 * 1024
            };
            using var response = await client.GetAsync(new Uri(discordRelay.Address,
                "distributions/app/manifests/latest?channel=stable&platform=win&arch=x64"), updateLifetime.Token);
            response.EnsureSuccessStatusCode();
            await using var body = await response.Content.ReadAsStreamAsync(updateLifetime.Token);
            using var manifest = await JsonDocument.ParseAsync(body, cancellationToken: updateLifetime.Token);
            if (manifest.RootElement.ValueKind != JsonValueKind.Object || !manifest.RootElement.TryGetProperty("full", out _))
                throw new InvalidDataException("Discord güncelleme bildirimi doğrulanamadı.");
            if (closed || exiting)
                return;
            DiscordUpdateSettings.Enable(discordRelay.Address);
            await DiscordUpdateSettings.RestartAsync();
            if (!closed)
            {
                RepairDiscordButton.Content = "Discord onarımını kapat";
                DiscordRepairStatus.Text = "Discord yeniden başlatıldı. Yerel güncelleme aktarımı açık.";
            }
        }
        catch (Exception error)
        {
            CloseDiscordRelay();
            if (!closed)
                DiscordRepairStatus.Text = $"Discord onarımı tamamlanamadı. {error.Message}";
        }
        finally
        {
            starting = false;
            if (!closed)
            {
                RepairDiscordButton.IsEnabled = true;
                RenderStatus();
            }
        }
    }

    private void CloseDiscordRelay()
    {
        try { DiscordUpdateSettings.Restore(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            if (!closed)
                ShowError("Discord güncelleme ayarı geri yüklenemedi.");
        }
        discordRelay?.Dispose();
        discordRelay = null;
        if (!closed)
            RepairDiscordButton.Content = "Discord masaüstünü onar";
    }
    private async void CheckConnection_Click(object sender, RoutedEventArgs e)
    {
        CheckConnectionButton.IsEnabled = false;
        CopyConnectionDiagnosticsButton.Visibility = Visibility.Collapsed;
        ConnectionDiagnosticStatus.Visibility = Visibility.Visible;
        ConnectionDiagnosticStatus.Text = "Bağlantılar denetleniyor…";
        var connection = tunnel.IsRunning ? ActiveRoutingStatus()
            : warpState == WarpState.Connected ? "Cloudflare WARP bağlı" : "Mevcut Windows bağlantısı";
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
