using System.IO;
using Forms = System.Windows.Forms;

namespace CodegaVpn;

public partial class MainWindow
{
    private readonly InternetProbe connectivity = new();
    private const long InternetProbeInterval = 6000;
    private long nextInternetProbe;
    private bool probingInternet;
    private int failedInternetProbes;

    private void ResetInternetMonitor()
    {
        failedInternetProbes = 0;
        nextInternetProbe = Environment.TickCount64 + InternetProbeInterval;
    }

    private async Task MonitorInternetAsync()
    {
        if (starting || exiting || !tunnel.IsRunning)
            return;

        var coreExited = activeWebProcessing && !session.IsRunning;
        if (!coreExited)
        {
            if (probingInternet || Environment.TickCount64 < nextInternetProbe)
                return;

            var observedSession = tunnelTraffic;
            probingInternet = true;
            bool reachable;
            try { reachable = await connectivity.IsReachableAsync(); }
            finally { probingInternet = false; }

            if (closed || starting || exiting || !tunnel.IsRunning || !ReferenceEquals(observedSession, tunnelTraffic))
                return;

            nextInternetProbe = Environment.TickCount64 + InternetProbeInterval;
            failedInternetProbes = reachable ? 0 : failedInternetProbes + 1;
            if (failedInternetProbes < 2)
                return;
        }

        starting = true;
        RenderStatus();
        try { await StopForInternetAsync(coreExited ? "Yerel ağ motoru kapandı." : "İnternet erişimi kesildi."); }
        finally
        {
            starting = false;
            if (!closed)
                RenderStatus();
        }
    }

    private async Task StopForInternetAsync(string reason)
    {
        string message;
        try
        {
            await tunnel.StopAsync();
            message = $"{reason} Windows bağlantısına dönmek için CODEGA sistem geneli oturumu kapatıldı.";
        }
        catch (Exception error) when (error is IOException or TimeoutException or InvalidOperationException)
        {
            message = $"{reason} CODEGA ağ bağdaştırıcısının kapandığı doğrulanamadı.";
        }

        if (closed)
            return;
        RenderTraffic();
        ShowError(message);
        if (!IsVisible)
            trayIcon?.ShowBalloonTip(5000, "CODEGA VPN", message, Forms.ToolTipIcon.Warning);
    }
}
