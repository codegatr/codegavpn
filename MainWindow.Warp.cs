using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace CodegaVpn;

public partial class MainWindow
{
    private readonly DispatcherTimer warpTimer = new() { Interval = TimeSpan.FromSeconds(5) };
    private WarpState? warpState;
    private bool warpReading;
    private bool warpCommand;

    private void StartWarpStatus()
    {
        warpTimer.Tick += async (_, _) => await RefreshWarpAsync();
        warpTimer.Start();
        _ = RefreshWarpAsync();
    }

    private async Task RefreshWarpAsync()
    {
        if (warpReading || warpCommand)
            return;
        warpReading = true;
        try
        {
            var result = await WarpClient.ReadAsync();
            if (!warpCommand)
                warpState = result;
        }
        catch (Exception)
        {
            if (!warpCommand)
                warpState = WarpState.Unavailable;
        }
        finally
        {
            warpReading = false;
            RenderWarp();
        }
    }

    private void RenderWarp()
    {
        var (title, detail, action) = warpState switch
        {
            WarpState.Connected => ("VPN bağlı", "Cloudflare WARP trafik tüneli etkin.", "Bağlantıyı kes"),
            WarpState.DnsOnly => ("VPN kapalı", "WARP şu anda yalnızca DNS veya proxy modunda. Bağlanarak tam trafik tünelini açın.", "VPN’e bağlan"),
            WarpState.Disconnected => ("VPN kapalı", "Sunucu adresi girmeden ücretsiz Cloudflare WARP tünelini açın.", "VPN’e bağlan"),
            WarpState.Connecting => ("Bağlanıyor", "Cloudflare WARP trafik tünelini kuruyor.", "Bağlanıyor…"),
            WarpState.NotInstalled => ("Ücretsiz VPN’e başlayın", "İlk kullanım için Cloudflare WARP’ı kurun.", "WARP kurulumunu aç"),
            WarpState.SetupRequired => ("İlk kurulum gerekiyor", "Cloudflare WARP’ı açın ve ilk kullanım adımlarını tamamlayın.", "WARP’ı aç"),
            WarpState.Managed => ("Kuruluş tarafından yönetiliyor", "Bu WARP kurulumu kuruluşunuz tarafından yönetiliyor.", "WARP’ı aç"),
            WarpState.Unavailable => ("WARP durumu alınamadı", "Cloudflare WARP uygulamasında bağlantı durumunu kontrol edin.", "WARP’ı aç"),
            _ => ("Ücretsiz VPN", "Cloudflare WARP kontrol ediliyor.", "Kontrol ediliyor…")
        };
        WarpTitle.Text = title;
        WarpDetail.Text = detail;
        WarpButton.Content = warpCommand ? "Bekleyin…" : action;
        WarpButton.IsEnabled = !warpCommand && warpState is not (null or WarpState.Connecting);
        WarpDot.Fill = (Brush)FindResource(warpState == WarpState.Connected ? "Accent" : "Muted");
    }

    private async void Warp_Click(object sender, RoutedEventArgs e)
    {
        if (warpCommand || warpState is null or WarpState.Connecting)
            return;

        NoticePanel.Visibility = Visibility.Collapsed;
        warpCommand = true;
        RenderWarp();
        try
        {
            if (warpState is WarpState.Connected or WarpState.Disconnected or WarpState.DnsOnly)
            {
                var connect = warpState != WarpState.Connected;
                await WarpClient.SetConnectedAsync(connect);
                var expected = connect ? WarpState.Connected : WarpState.Disconnected;
                for (var attempt = 0; attempt < 8; attempt++)
                {
                    warpState = await WarpClient.ReadAsync();
                    if (warpState == expected || warpState is WarpState.Unavailable or WarpState.Managed)
                        break;
                    await Task.Delay(500);
                }
                if (connect && warpState == WarpState.Connected)
                {
                    RenderWarp();
                    if (!await WarpClient.VerifyTunnelAsync())
                    {
                        ShowNotice("WARP bağlı görünüyor, ancak internet trafiğinin tünelden geçtiği doğrulanamadı.", isError: true);
                        NoticePanel.BringIntoView();
                    }
                }
            }
            else
                WarpClient.OpenSetup(installed: warpState != WarpState.NotInstalled);
        }
        catch (Exception error)
        {
            ShowNotice(error.Message, isError: true);
            NoticePanel.BringIntoView();
        }
        finally
        {
            warpCommand = false;
            RenderWarp();
        }
    }
}
