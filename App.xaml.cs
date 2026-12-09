using System.Windows;

namespace CodegaVpn;

public partial class App : Application
{
    private Mutex? instance;
    private bool ownsInstance;

    protected override async void OnStartup(StartupEventArgs e)
    {
        if (e.Args is ["--network-worker", var id])
        {
            await TunnelWorker.RunAsync(id);
            Shutdown();
            return;
        }
        instance = new Mutex(true, @"Local\CODEGA-VPN-Browser", out ownsInstance);
        if (!ownsInstance)
        {
            Shutdown();
            return;
        }
        base.OnStartup(e);
        new MainWindow().Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (ownsInstance)
            instance?.ReleaseMutex();
        instance?.Dispose();
        base.OnExit(e);
    }
}
