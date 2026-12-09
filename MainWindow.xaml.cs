using System.Diagnostics;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace CodegaVpn;

public partial class MainWindow : Window
{
    private readonly LocalSession session = new();
    private readonly DispatcherTimer statusTimer = new() { Interval = TimeSpan.FromSeconds(2) };
    private readonly DispatcherTimer updateTimer = new() { Interval = TimeSpan.FromMinutes(30) };
    private readonly CancellationTokenSource updateLifetime = new();
    private readonly HttpClient updateClient = new()
    {
        Timeout = TimeSpan.FromSeconds(12),
        MaxResponseContentBufferSize = 1024 * 1024
    };
    private AvailableUpdate? availableUpdate;
    private Forms.NotifyIcon? updateIcon;
    private System.Drawing.Icon? appIcon;
    private bool starting;
    private bool closed;

    public MainWindow()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            statusTimer.Start();
            updateTimer.Start();
            _ = CheckForUpdateAsync();
        };
        statusTimer.Tick += (_, _) => RenderStatus();
        updateTimer.Tick += async (_, _) => await CheckForUpdateAsync();
        Closed += (_, _) =>
        {
            closed = true;
            statusTimer.Stop();
            updateTimer.Stop();
            session.Dispose();
            updateLifetime.Cancel();
            updateClient.Dispose();
            updateIcon?.Dispose();
            appIcon?.Dispose();
            updateLifetime.Dispose();
        };
    }

    private async void OpenBrowser_Click(object sender, RoutedEventArgs e)
    {
        if (starting)
            return;
        starting = true;
        ErrorText.Visibility = Visibility.Collapsed;
        RenderStatus();
        try
        {
            await session.StartAsync();
            if (!closed)
                session.OpenBrowser();
        }
        catch (Exception error)
        {
            if (!closed)
                ShowError(error.Message);
        }
        finally
        {
            starting = false;
            if (!closed)
                RenderStatus();
        }
    }

    private void RenderStatus()
    {
        StatusText.Text = starting ? "BAŞLATILIYOR" : session.IsRunning ? "YEREL MOTOR ETKİN" : "HAZIR";
        StatusDot.Fill = (Brush)FindResource(session.IsRunning ? "Accent" : "Muted");
        OpenBrowserButton.IsEnabled = !starting;
    }

    private void ShowError(string message)
    {
        ErrorText.Text = message;
        ErrorText.Visibility = Visibility.Visible;
    }

    private async Task CheckForUpdateAsync()
    {
        var cancellationToken = updateLifetime.Token;
        AvailableUpdate? update;
        try
        {
            update = await new ReleaseUpdates(updateClient).CheckAsync(cancellationToken);
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException
                                      or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return;
        }

        if (cancellationToken.IsCancellationRequested || update is null ||
            (availableUpdate is not null && update.Version <= availableUpdate.Version))
            return;

        availableUpdate = update;
        var message = $"CODEGA VPN {update.Version} yayımlandı.";
        UpdateText.Text = message;
        UpdateNotice.Visibility = Visibility.Visible;
        if (!IsActive || WindowState == WindowState.Minimized)
            ShowUpdateBalloon(message);
    }

    private void ShowUpdateBalloon(string message)
    {
        if (updateIcon is null)
        {
            appIcon = Environment.ProcessPath is { } path ? System.Drawing.Icon.ExtractAssociatedIcon(path) : null;
            updateIcon = new Forms.NotifyIcon
            {
                Icon = appIcon ?? System.Drawing.SystemIcons.Information,
                Text = "CODEGA VPN",
                Visible = true
            };
            updateIcon.BalloonTipClicked += (_, _) => Dispatcher.Invoke(OpenUpdate);
        }
        updateIcon.Visible = true;
        updateIcon.ShowBalloonTip(8000, "CODEGA VPN güncellemesi", message, Forms.ToolTipIcon.Info);
    }

    private void OpenUpdate_Click(object sender, RoutedEventArgs e) => OpenUpdate();

    private void DismissUpdate_Click(object sender, RoutedEventArgs e)
    {
        UpdateNotice.Visibility = Visibility.Collapsed;
        if (updateIcon is not null)
            updateIcon.Visible = false;
    }

    private void OpenUpdate()
    {
        if (availableUpdate is null)
            return;
        try
        {
            Process.Start(new ProcessStartInfo(availableUpdate.ReleasePage.AbsoluteUri) { UseShellExecute = true })?.Dispose();
        }
        catch (Exception error)
        {
            ShowError(error.Message);
        }
    }

}
