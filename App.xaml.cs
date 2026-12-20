using System.Windows;

namespace CodegaVpn;

public partial class App : Application
{
    private Mutex? instance;
    private EventWaitHandle? showRequest;
    private RegisteredWaitHandle? showListener;
    private EventWaitHandle? updateExitRequest;
    private RegisteredWaitHandle? updateExitListener;
    private bool ownsInstance;

    protected override async void OnStartup(StartupEventArgs e)
    {
        if (e.Args is ["--network-worker", var id, var port])
        {
            await TunnelWorker.RunAsync(id, port);
            Shutdown();
            return;
        }

        if (e.Args is ["--prepare-update", var target])
        {
            Shutdown(await UpdateShutdown.CloseInstalledCopyAsync(target));
            return;
        }

        if (e.Args is ["--restore-discord-update"])
        {
            try { DiscordUpdateSettings.Restore(); Shutdown(); }
            catch (Exception error) when (error is System.IO.IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
            { Shutdown(5); }
            return;
        }

        showRequest = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\CODEGA-VPN-Show");
        instance = new Mutex(true, @"Local\CODEGA-VPN-Browser", out ownsInstance);
        if (!ownsInstance)
        {
            showRequest.Set();
            Shutdown();
            return;
        }

        base.OnStartup(e);
        var window = new MainWindow();
        SessionEnding += (_, _) => window.AllowSessionEnd();
        showListener = ThreadPool.RegisterWaitForSingleObject(showRequest, (_, _) =>
            window.Dispatcher.BeginInvoke(window.ShowFromTray), null, Timeout.Infinite, executeOnlyOnce: false);
        updateExitRequest = new EventWaitHandle(false, EventResetMode.AutoReset, UpdateShutdown.EventName(Environment.ProcessId));
        updateExitListener = ThreadPool.RegisterWaitForSingleObject(updateExitRequest, (_, _) =>
            window.Dispatcher.BeginInvoke(() => _ = window.ExitAsync()), null, Timeout.Infinite, executeOnlyOnce: true);
        window.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        updateExitListener?.Unregister(null);
        updateExitRequest?.Dispose();
        showListener?.Unregister(null);
        if (ownsInstance)
            instance?.ReleaseMutex();
        instance?.Dispose();
        showRequest?.Dispose();
        base.OnExit(e);
    }
}
