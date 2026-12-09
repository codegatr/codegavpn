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
    private Forms.NotifyIcon? trayIcon;
    private System.Drawing.Icon? appIcon;
    private bool updateChecking;
    private bool updatePopupPending;
    private WindowState windowBeforeHiding = WindowState.Normal;
    private bool exiting;
    private bool starting;
    private bool closed;

    public MainWindow()
    {
        InitializeComponent();
        VersionText.Text = $"Sürüm {ReleaseVersion.Current}";
        if (!SystemParameters.ClientAreaAnimation)
            UpdatePopup.PopupAnimation = System.Windows.Controls.Primitives.PopupAnimation.None;
        Loaded += (_, _) =>
        {
            InitializeTray();
            statusTimer.Start();
            updateTimer.Start();
            _ = CheckForUpdateAsync();
        };
        Activated += (_, _) => ShowPendingUpdatePopup();
        StateChanged += (_, _) =>
        {
            if (WindowState == WindowState.Minimized)
                HideToTray();
            else
                windowBeforeHiding = WindowState;
        };
        Closing += (_, args) =>
        {
            if (exiting || trayIcon is null)
                return;
            args.Cancel = true;
            HideToTray();
        };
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
            trayIcon?.ContextMenuStrip?.Dispose();
            trayIcon?.Dispose();
            appIcon?.Dispose();
            updateLifetime.Dispose();
        };
    }

    private async void OpenBrowser_Click(object sender, RoutedEventArgs e)
    {
        if (starting || exiting)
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
        if (starting || exiting)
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
                    await tunnel.StartAsync(session.ProxyPort);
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
        NetworkButton.IsEnabled = !starting && !exiting;
        StatusDot.Fill = (Brush)FindResource(session.IsRunning ? "Accent" : "Muted");
        OpenBrowserButton.IsEnabled = !starting && !exiting;
        if (trayIcon is not null)
        {
            trayIcon.Text = tunnel.IsRunning ? "CODEGA VPN - Sistem geneli etkin"
                : session.IsRunning ? "CODEGA VPN - Yerel motor etkin" : "CODEGA VPN";
        }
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
        if (updateChecking || closed || exiting)
            return;

        var cancellationToken = updateLifetime.Token;
        updateChecking = true;
        SetUpdateCheckState(checking: true);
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
                SetUpdateCheckState(checking: false);
        }

        if (closed || cancellationToken.IsCancellationRequested)
            return;
        if (update is null)
        {
            if (manual)
            {
                ErrorText.Text = ReleaseVersion.Current.IsPreview
                    ? $"Daha yeni bir sürüm bulunamadı. Yüklü önizleme {ReleaseVersion.Current}."
                    : $"Daha yeni bir kararlı sürüm bulunamadı. Yüklü sürüm {ReleaseVersion.Current}.";
                ErrorText.Foreground = (Brush)FindResource("Muted");
                ErrorText.Visibility = Visibility.Visible;
            }
            return;
        }

        var isNew = availableUpdate is null || update.Version.CompareTo(availableUpdate.Version) > 0;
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
        if (closed || !updatePopupPending || !IsVisible || !IsActive || WindowState == WindowState.Minimized)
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

    private void SetUpdateCheckState(bool checking)
    {
        CheckUpdatesButton.IsEnabled = !checking;
        CheckUpdatesButton.Content = checking ? "Denetleniyor…" : "Güncellemeleri denetle";
        UpdateCheckProgress.Visibility = checking ? Visibility.Visible : Visibility.Hidden;
        UpdateCheckProgress.IsIndeterminate = checking && SystemParameters.ClientAreaAnimation;
        UpdateCheckProgress.Value = checking ? 45 : 0;
    }

    private void InitializeTray()
    {
        if (trayIcon is not null)
            return;
        appIcon = Environment.ProcessPath is { } path ? System.Drawing.Icon.ExtractAssociatedIcon(path) : null;
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("CODEGA VPN’i aç", null, (_, _) => Dispatcher.BeginInvoke(ShowFromTray));
        menu.Items.Add("Güncellemeleri denetle", null, (_, _) => Dispatcher.BeginInvoke(async () =>
        {
            ShowFromTray();
            await CheckForUpdateAsync(manual: true);
        }));
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Çıkış", null, (_, _) => Dispatcher.BeginInvoke(async () => await ExitAsync()));
        trayIcon = new Forms.NotifyIcon
        {
            Icon = appIcon ?? System.Drawing.SystemIcons.Information,
            Text = "CODEGA VPN",
            ContextMenuStrip = menu,
            Visible = true
        };
        trayIcon.MouseDoubleClick += (_, args) =>
        {
            if (args.Button == Forms.MouseButtons.Left)
                Dispatcher.BeginInvoke(ShowFromTray);
        };
        trayIcon.BalloonTipClicked += (_, _) => Dispatcher.BeginInvoke(ShowFromTray);
        RenderStatus();
    }

    private void HideToTray()
    {
        if (exiting || trayIcon is null)
            return;
        if (UpdatePopup.IsOpen)
        {
            UpdatePopup.IsOpen = false;
            updatePopupPending = true;
        }
        Hide();
    }

    internal void ShowFromTray()
    {
        if (closed || exiting)
            return;
        var previousState = windowBeforeHiding;
        Show();
        WindowState = previousState;
        Activate();
        ShowPendingUpdatePopup();
    }

    internal void AllowSessionEnd() => exiting = true;

    private async Task ExitAsync()
    {
        if (exiting)
            return;
        exiting = true;
        RenderStatus();
        try
        {
            if (tunnel.IsRunning)
                await tunnel.StopAsync();
        }
        catch (Exception error) when (error is TimeoutException or System.IO.IOException or ObjectDisposedException)
        {
            tunnel.Dispose();
        }
        finally { Close(); }
    }

    private void ShowUpdateBalloon(string message) =>
        trayIcon?.ShowBalloonTip(8000, "CODEGA VPN güncellemesi", message, Forms.ToolTipIcon.Info);

    private void OpenUpdate_Click(object sender, RoutedEventArgs e) => OpenUpdate();

    private void DismissUpdate_Click(object sender, RoutedEventArgs e)
    {
        updatePopupPending = false;
        UpdatePopup.IsOpen = false;
        UpdateNotice.Visibility = Visibility.Collapsed;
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
