using System.Windows;

namespace CodegaVpn;

public partial class App : Application
{
    private Mutex? instance;
    private EventWaitHandle? showRequest;
    private RegisteredWaitHandle? showListener;
    private bool ownsInstance;

    protected override async void OnStartup(StartupEventArgs e)
    {
        if (e.Args is ["--network-worker", var id, var port])
        {
            await TunnelWorker.RunAsync(id, port);
            Shutdown();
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
        window.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        showListener?.Unregister(null);
        if (ownsInstance)
            instance?.ReleaseMutex();
        instance?.Dispose();
        showRequest?.Dispose();
        base.OnExit(e);
    }
}
