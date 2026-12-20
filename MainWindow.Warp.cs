using System.Diagnostics;
using System.Windows;

namespace CodegaVpn;

public partial class MainWindow
{
    private WarpState warpState = WarpState.Unknown;
    private bool checkingWarp;
    private long nextWarpCheck;

    private async Task RefreshWarpAsync()
    {
        if (checkingWarp || starting || exiting || applyingUpdate || closed ||
            Environment.TickCount64 < nextWarpCheck)
            return;
        checkingWarp = true;
        try
        {
            warpState = await CloudflareConnection.GetStatusAsync();
            if (!closed && !starting && !exiting && !applyingUpdate && tunnel.IsRunning &&
                warpState is WarpState.Connected or WarpState.Connecting)
            {
                starting = true;
                try { await StopForInternetAsync("Cloudflare WARP etkinleşti."); }
                finally { starting = false; }
            }
        }
        finally
        {
            checkingWarp = false;
            nextWarpCheck = Environment.TickCount64 + 6000;
            if (!closed)
                RenderWarp();
        }
    }

    private void RenderWarp()
    {
        WarpStatusText.Text = warpState switch
        {
            WarpState.Missing => "Resmi Cloudflare istemcisi gerekli",
            WarpState.Disconnected => "WARP bağlantısı kapalı",
            WarpState.Connecting => "WARP bağlanıyor…",
            WarpState.Connected => "WARP bağlı",
            _ => "WARP durumu doğrulanıyor"
        };
        WarpButton.Content = warpState switch
        {
            WarpState.Missing => "WARP indir",
            WarpState.Connected or WarpState.Connecting => "WARP bağlantısını kes",
            WarpState.Disconnected => "WARP ile bağlan",
            _ => "WARP durumunu yenile"
        };
        WarpButton.IsEnabled = !starting && !exiting && !applyingUpdate && !checkingWarp;
    }

    private async void Warp_Click(object sender, RoutedEventArgs e)
    {
        if (starting || exiting || applyingUpdate || checkingWarp)
            return;
        starting = true;
        RenderStatus();
        try
        {
            warpState = await CloudflareConnection.GetStatusAsync();
            if (closed || exiting)
                return;
            if (warpState == WarpState.Missing)
            {
                Process.Start(new ProcessStartInfo(CloudflareConnection.DownloadPage.AbsoluteUri) { UseShellExecute = true })?.Dispose();
                return;
            }
            if (warpState == WarpState.Unknown)
            {
                ShowError("Cloudflare WARP durumu alınamadı. Resmi istemciyi açıp ilk kurulumu tamamlayın.");
                return;
            }
            var connect = warpState == WarpState.Disconnected;
            if (connect && tunnel.IsRunning)
            {
                await RefreshTrafficAsync();
                await tunnel.StopAsync();
                if (closed || exiting)
                    return;
            }
            await CloudflareConnection.SetConnectedAsync(connect);
            if (!closed)
                warpState = await CloudflareConnection.GetStatusAsync();
        }
        catch (Exception error)
        {
            if (!closed)
                ShowError(error.Message);
        }
        finally
        {
            starting = false;
            nextWarpCheck = 0;
            if (!closed)
                RenderStatus();
        }
    }
}
