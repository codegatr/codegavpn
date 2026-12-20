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

    private async Task<bool> WaitForInternetAfterStartAsync(CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt < 3 && !cancellationToken.IsCancellationRequested && tunnel.IsRunning; attempt++)
        {
            if (attempt > 0)
                await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken);
            if (await connectivity.IsReachableAsync(cancellationToken) && tunnel.IsRunning)
                return true;
        }
        return false;
    }

    private void ResetInternetMonitor()
    {
        failedInternetProbes = 0;
        nextInternetProbe = Environment.TickCount64 + InternetProbeInterval;
    }

    private async Task MonitorInternetAsync()
    {
        if (starting || exiting || applyingUpdate || closed)
            return;

        var workerExited = tunnel.HasEnded;
        if (!workerExited && !tunnel.IsRunning)
            return;
        var coreExited = activeWebProcessing && !session.IsRunning;
        var reason = workerExited ? "Windows ağ motoru beklenmedik şekilde kapandı."
            : coreExited ? "Yerel ağ motoru kapandı." : "İnternet erişimi kesildi.";
        if (!workerExited && !coreExited)
        {
            if (probingInternet || Environment.TickCount64 < nextInternetProbe)
                return;

            var observedSession = tunnelTraffic;
            probingInternet = true;
            bool reachable;
            try { reachable = await connectivity.IsReachableAsync(updateLifetime.Token); }
            finally { probingInternet = false; }

            if (closed || starting || exiting || applyingUpdate || !tunnel.IsRunning || !ReferenceEquals(observedSession, tunnelTraffic))
                return;

            nextInternetProbe = Environment.TickCount64 + InternetProbeInterval;
            failedInternetProbes = reachable ? 0 : failedInternetProbes + 1;
            if (failedInternetProbes < 2)
                return;
        }

        starting = true;
        RenderStatus();
        try { await StopForInternetAsync(reason); }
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
            if (closed)
                return;
            var restored = await connectivity.IsReachableAsync(updateLifetime.Token);
            message = restored
                ? $"{reason} CODEGA oturumu kapatıldı ve Windows internet erişimi doğrulandı. İsterseniz sistem genelinde yeniden bağlanabilirsiniz."
                : $"{reason} CODEGA oturumu kapatıldı. Windows internet erişimi henüz doğrulanamadı.";
        }
        catch (Exception error) when (error is IOException or TimeoutException or InvalidOperationException)
        {
            message = $"{reason} CODEGA ağ bağdaştırıcısının kapandığı doğrulanamadı.";
        }

        if (closed)
            return;
        activeConnectionOptions = null;
        RenderTraffic();
        ShowError(message);
        if (!IsVisible)
            trayIcon?.ShowBalloonTip(5000, "CODEGA VPN", message, Forms.ToolTipIcon.Warning);
    }
}
