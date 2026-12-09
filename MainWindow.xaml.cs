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
    private readonly NetworkTunnel tunnel = new();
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
    private bool updateChecking;
    private bool updatePopupPending;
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
        Activated += (_, _) => ShowPendingUpdatePopup();
        StateChanged += (_, _) => RefreshUpdatePopup();
        Deactivated += (_, _) => RefreshUpdatePopup();
        statusTimer.Tick += (_, _) => RenderStatus();
        updateTimer.Tick += async (_, _) => await CheckForUpdateAsync();
        Closed += (_, _) =>
        {
            closed = true;
            statusTimer.Stop();
            updateTimer.Stop();
            tunnel.Dispose();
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

    private async void Network_Click(object sender, RoutedEventArgs e)
    {
        if (starting)
            return;
        starting = true;
        ErrorText.Visibility = Visibility.Collapsed;
        RenderStatus();
        try
        {
            if (tunnel.IsRunning)
                await tunnel.StopAsync();
            else
            {
                await session.StartAsync();
                if (!closed)
                    await tunnel.StartAsync();
            }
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
        StatusText.Text = starting ? "BEKLEYİN..." : tunnel.IsRunning ? "SİSTEM GENELİNDE ETKİN"
            : session.IsRunning ? "YEREL MOTOR ETKİN" : "HAZIR";
        NetworkButton.Content = tunnel.IsRunning ? "Sistem genelini durdur" : "Sistem genelinde başlat";
        NetworkButton.IsEnabled = !starting;
        StatusDot.Fill = (Brush)FindResource(session.IsRunning ? "Accent" : "Muted");
        OpenBrowserButton.IsEnabled = !starting;
    }

    private void ShowError(string message)
    {
        ErrorText.Foreground = new SolidColorBrush(Color.FromRgb(255, 181, 174));
        ErrorText.Text = message;
        ErrorText.Visibility = Visibility.Visible;
    }

    private async void CheckUpdates_Click(object sender, RoutedEventArgs e) =>
        await CheckForUpdateAsync(manual: true);

    private async Task CheckForUpdateAsync(bool manual = false)
    {
        if (updateChecking || closed)
            return;

        var cancellationToken = updateLifetime.Token;
        updateChecking = true;
        CheckUpdatesButton.IsEnabled = false;
        if (manual)
            ErrorText.Visibility = Visibility.Collapsed;

        AvailableUpdate? update;
        try
        {
            update = await new ReleaseUpdates(updateClient).CheckAsync(cancellationToken);
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException
                                      or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            if (manual && !closed)
                ShowError("Güncelleme denetimi tamamlanamadı. İnternet bağlantınızı kontrol edip tekrar deneyin.");
            return;
        }
        finally
        {
            updateChecking = false;
            if (!closed)
                CheckUpdatesButton.IsEnabled = true;
        }

        if (closed || cancellationToken.IsCancellationRequested)
            return;
        if (update is null)
        {
            if (manual)
            {
                ErrorText.Text = "CODEGA VPN güncel.";
                ErrorText.Foreground = (Brush)FindResource("Muted");
                ErrorText.Visibility = Visibility.Visible;
            }
            return;
        }

        var isNew = availableUpdate is null || update.Version > availableUpdate.Version;
        if (!isNew && !manual)
            return;

        availableUpdate = update;
        var message = $"CODEGA VPN {update.Version} yayımlandı.";
        UpdateText.Text = message;
        UpdatePopupText.Text = message;
        UpdateNotice.Visibility = Visibility.Visible;
        updatePopupPending = true;
        ShowPendingUpdatePopup();
        if (isNew && updatePopupPending)
            ShowUpdateBalloon(message);
    }

    private void ShowPendingUpdatePopup()
    {
        if (closed || !updatePopupPending || !IsActive || WindowState == WindowState.Minimized)
            return;

        updatePopupPending = false;
        UpdatePopup.IsOpen = true;
        UpdateLaterButton.Focus();
    }

    private void RefreshUpdatePopup()
    {
        if ((!IsActive || WindowState == WindowState.Minimized) && UpdatePopup.IsOpen)
        {
            UpdatePopup.IsOpen = false;
            updatePopupPending = true;
        }
        else
            ShowPendingUpdatePopup();
    }

    private void CloseUpdatePopup_Click(object sender, RoutedEventArgs e) => UpdatePopup.IsOpen = false;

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
        updatePopupPending = false;
        UpdatePopup.IsOpen = false;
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
            updatePopupPending = false;
            UpdatePopup.IsOpen = false;
            Process.Start(new ProcessStartInfo(availableUpdate.ReleasePage.AbsoluteUri) { UseShellExecute = true })?.Dispose();
        }
        catch (Exception error)
        {
            ShowError(error.Message);
        }
    }

}
