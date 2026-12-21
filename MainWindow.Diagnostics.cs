using System.Windows;
using System.Net.Http;
using System.IO;
using System.Text.Json;

namespace CodegaVpn;

public partial class MainWindow
{
    private DiscordUpdateRelay? discordRelay;
    private bool discordViaLocalEngine;
    private (long Requests, long Responses, long Failures) discordBaseline;
    private long discordRestartedAt;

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
                RestartDiscordButton.Visibility = Visibility.Collapsed;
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
            try
            {
                await session.StartAsync();
                if (closed || exiting)
                    return;
                discordRelay = await PrepareDiscordRelayAsync(session.ProxyPort, updateLifetime.Token);
                discordViaLocalEngine = true;
            }
            catch (Exception error) when (!closed && !exiting &&
                error is HttpRequestException or IOException or OperationCanceledException or JsonException or
                    System.Net.HttpListenerException or InvalidOperationException or TimeoutException)
            {
                DiscordRepairStatus.Text = "Google ve Cloudflare şifreli DNS ile alternatif bağlantı deneniyor…";
                discordRelay = await PrepareDiscordRelayAsync(0, updateLifetime.Token);
                discordViaLocalEngine = false;
            }
            if (closed || exiting)
                return;
            await RestartDiscordAsync();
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

    private static async Task<DiscordUpdateRelay> PrepareDiscordRelayAsync(int port, CancellationToken token)
    {
        var relay = new DiscordUpdateRelay(port);
        try
        {
            using var budget = CancellationTokenSource.CreateLinkedTokenSource(token);
            budget.CancelAfter(TimeSpan.FromSeconds(25));
            token = budget.Token;
            using var client = new HttpClient(new HttpClientHandler { UseProxy = false })
            {
                Timeout = TimeSpan.FromSeconds(20),
                MaxResponseContentBufferSize = 4 * 1024 * 1024
            };
            using var response = await client.GetAsync(new Uri(relay.Address,
                "distributions/app/manifests/latest?channel=stable&platform=win&arch=x64"), token);
            response.EnsureSuccessStatusCode();
            await using var body = await response.Content.ReadAsStreamAsync(token);
            using var manifest = await JsonDocument.ParseAsync(body, cancellationToken: token);
            if (manifest.RootElement.ValueKind != JsonValueKind.Object ||
                !manifest.RootElement.TryGetProperty("full", out var full) || full.ValueKind != JsonValueKind.Object ||
                !full.TryGetProperty("url", out var value) || value.ValueKind != JsonValueKind.String ||
                !Uri.TryCreate(value.GetString(), UriKind.Absolute, out var package) ||
                package.Scheme != "http" || package.Authority != relay.Address.Authority)
                throw new InvalidDataException("Discord güncelleme bildirimi doğrulanamadı.");

            using var range = new HttpRequestMessage(HttpMethod.Get, package);
            range.Headers.Range = new System.Net.Http.Headers.RangeHeaderValue(0, 0);
            using var downloaded = await client.SendAsync(range, HttpCompletionOption.ResponseHeadersRead, token);
            downloaded.EnsureSuccessStatusCode();
            await using var input = await downloaded.Content.ReadAsStreamAsync(token);
            if (await input.ReadAsync(new byte[1], token) != 1)
                throw new InvalidDataException("Discord paket sunucusundan veri alınamadı.");
            return relay;
        }
        catch
        {
            relay.Dispose();
            throw;
        }
    }

    private async Task RestartDiscordAsync()
    {
        if (discordRelay is not { } relay)
            return;
        discordBaseline = relay.Activity;
        discordRestartedAt = Environment.TickCount64;
        await DiscordUpdateSettings.RestartAsync(relay.Address);
        if (closed)
            return;
        RepairDiscordButton.Content = "Discord onarımını kapat";
        RestartDiscordButton.Visibility = Visibility.Visible;
        RenderDiscordRepair();
    }

    private async void RestartDiscord_Click(object sender, RoutedEventArgs e)
    {
        if (starting || exiting || applyingUpdate || discordRelay is null)
            return;
        starting = true;
        RenderStatus();
        try { await RestartDiscordAsync(); }
        catch (Exception error) { if (!closed) ShowError(error.Message); }
        finally
        {
            starting = false;
            if (!closed)
                RenderStatus();
        }
    }

    private void RenderDiscordRepair()
    {
        if (discordRelay is not { } relay)
            return;
        var (requests, responses, failures) = relay.Activity;
        var count = requests - discordBaseline.Requests;
        var route = discordViaLocalEngine ? "Yerel ağ motoru" : "Google / Cloudflare şifreli DNS";
        DiscordRepairStatus.Text = count == 0
            ? $"{route} · Discord güncelleme isteği bekleniyor."
            : $"{route} · {count} istek, {responses - discordBaseline.Responses} yanıt, {failures - discordBaseline.Failures} hata.";
        if (count == 0 && Environment.TickCount64 - discordRestartedAt > 20000)
            DiscordRepairStatus.Text += " Discord hâlâ Starting ekranındaysa yeniden başlatmayı deneyin.";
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
        {
            RepairDiscordButton.Content = "Discord masaüstünü onar";
            RestartDiscordButton.Visibility = Visibility.Collapsed;
        }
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
