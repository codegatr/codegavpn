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
    private string? downloadedSetup;
    private bool applyingUpdate;
    private Forms.NotifyIcon? trayIcon;
    private System.Drawing.Icon? appIcon;
    private bool updateChecking;
    private bool updatePopupPending;
    private WindowState windowBeforeHiding = WindowState.Normal;
    private bool exiting;
    private TrafficSession? tunnelTraffic;
    private TrafficSession? browserTraffic;
    private bool showTunnelTraffic = true;
    private bool readingTraffic;
    private bool starting;
    private bool activeCompatibilityMode;
    private bool closed;

    public MainWindow()
    {
        InitializeComponent();
        InitializeConnectionSettings();
        VersionText.Text = $"Sürüm {ReleaseVersion.Current}";
        if (!SystemParameters.ClientAreaAnimation)
            UpdatePopup.PopupAnimation = System.Windows.Controls.Primitives.PopupAnimation.None;
        Loaded += (_, _) =>
        {
            InitializeTray();
            _ = Task.Run(UpdateInstaller.CleanOldDownloads);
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
        statusTimer.Tick += async (_, _) =>
        {
            await StopIfLocalEngineExitedAsync();
            if (closed)
                return;

            RenderStatus();
            await RefreshTrafficAsync();
        };
        updateTimer.Tick += async (_, _) => await CheckForUpdateAsync();
        Closed += (_, _) =>
        {
            closed = true;
            statusTimer.Stop();
            updateTimer.Stop();
            tunnel.Dispose();
            session.Dispose();
            updateLifetime.Cancel();
            if (downloadedSetup is not null)
                UpdateInstaller.Remove(downloadedSetup);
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
            var engineWasRunning = session.IsRunning;
            await session.StartAsync();
            if (closed)
                return;

            var newTrafficSession = !tunnel.IsRunning && (showTunnelTraffic || browserTraffic is null || !engineWasRunning);
            var baseline = newTrafficSession ? await session.ReadTrafficAsync() : null;
            if (closed)
                return;
            session.OpenBrowser();
            if (newTrafficSession)
            {
                browserTraffic = new TrafficSession(baseline);
                showTunnelTraffic = false;
                RenderTraffic();
                await RefreshTrafficAsync();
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
            {
                await RefreshTrafficAsync();
                await tunnel.StopAsync();
                if (!closed)
                    RenderTraffic();
            }
            else
            {
                var baseline = await Task.Run(WindowsTunnelTraffic.Read);
                if (closed)
                    return;
                var options = connectionOptions;
                if (!options.CompatibilityMode)
                    await session.StartAsync();
                if (closed)
                    return;

                await tunnel.StartAsync(session.ProxyPort, options);
                if (closed)
                    return;
                activeCompatibilityMode = options.CompatibilityMode;
                tunnelTraffic = new TrafficSession(baseline);
                showTunnelTraffic = true;
                RenderTraffic();
                await RefreshTrafficAsync();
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

    private async Task StopIfLocalEngineExitedAsync()
    {
        if (starting || exiting || activeCompatibilityMode || !tunnel.IsRunning || session.IsRunning)
            return;

        starting = true;
        RenderStatus();
        try
        {
            await tunnel.StopAsync();
            if (!closed)
                ShowError("Yerel ağ motoru kapandı. Normal bağlantıya dönmek için sistem geneli oturumu durduruldu.");
        }
        catch (Exception)
        {
            if (!closed)
                ShowError("Yerel ağ motoru kapandı. Windows ağ bağdaştırıcısı kapatılırken bir hata oluştu.");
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
        StatusText.Text = starting ? "BEKLEYİN..." : tunnel.IsRunning
            ? (activeCompatibilityMode ? "UYUMLULUK MODU ETKİN" : "SİSTEM GENELİNDE ETKİN")
            : session.IsRunning ? "YEREL MOTOR ETKİN" : "HAZIR";
        NetworkButton.Content = tunnel.IsRunning ? "Sistem genelini durdur" : "Sistem genelinde başlat";
        NetworkButton.IsEnabled = !starting && !exiting;
        StatusDot.Fill = (Brush)FindResource(tunnel.IsRunning || session.IsRunning ? "Accent" : "Muted");
        OpenBrowserButton.IsEnabled = !starting && !exiting;
        ConnectionSettings.IsEnabled = !starting && !exiting;
        if (trayIcon is not null)
        {
            trayIcon.Text = tunnel.IsRunning ? "CODEGA VPN - Sistem geneli etkin"
                : session.IsRunning ? "CODEGA VPN - Yerel motor etkin" : "CODEGA VPN";
        }
    }

    private TrafficSession? VisibleTraffic => showTunnelTraffic ? tunnelTraffic : browserTraffic;
    private bool VisibleConnectionIsRunning => showTunnelTraffic ? tunnel.IsRunning : session.IsRunning;

    private async Task RefreshTrafficAsync()
    {
        if (closed || readingTraffic)
            return;

        var meter = VisibleTraffic;
        if (meter is null || !VisibleConnectionIsRunning)
        {
            RenderTraffic();
            return;
        }

        readingTraffic = true;
        try
        {
            var sample = showTunnelTraffic ? await Task.Run(WindowsTunnelTraffic.Read) : await session.ReadTrafficAsync();
            if (!closed && ReferenceEquals(meter, VisibleTraffic) && VisibleConnectionIsRunning)
                meter.Observe(sample);
        }
        finally
        {
            readingTraffic = false;
            if (!closed)
                RenderTraffic();
        }
    }

    private void RenderTraffic()
    {
        var meter = VisibleTraffic;
        var running = VisibleConnectionIsRunning;
        if (!running)
            meter?.Stop();
        TrafficDuration.Text = meter is null ? "" : string.Format("{0:00}:{1:00}:{2:00}",
            (long)meter.Duration.TotalHours, meter.Duration.Minutes, meter.Duration.Seconds);
        var speed = running ? meter?.PerSecond : null;
        DownloadSpeed.Text = speed is { } down ? $"{TrafficBytes.Format(down.Download)}/sn" : "—";
        UploadSpeed.Text = speed is { } up ? $"{TrafficBytes.Format(up.Upload)}/sn" : "—";
        TrafficScope.Text = meter is null ? "Oturum trafiği"
            : showTunnelTraffic ? (running ? "Sistem oturumu" : "Son sistem oturumu")
            : running ? "Tarayıcı oturumu" : "Son tarayıcı oturumu";
        var totals = meter?.Total ?? default;
        var waiting = meter is { HasSample: false } && running;
        WriteTraffic(DownloadTraffic, totals.Download, waiting);
        WriteTraffic(UploadTraffic, totals.Upload, waiting);
        WriteTraffic(TotalTraffic, totals.Total, waiting);
    }

    private static void WriteTraffic(System.Windows.Controls.TextBlock field, ulong bytes, bool waiting)
    {
        var text = waiting ? "—" : TrafficBytes.Format(bytes);
        if (field.Text != text)
            field.Text = text;
        field.ToolTip = waiting ? "Trafik sayacı bekleniyor." : TrafficBytes.Exact(bytes);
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
        if (updateChecking || closed || exiting || applyingUpdate)
            return;

        var cancellationToken = updateLifetime.Token;
        updateChecking = true;
        SetUpdateCheckState(checking: true);
        if (manual)
            ErrorText.Visibility = Visibility.Collapsed;
        try
        {
            var update = await new ReleaseUpdates(updateClient).CheckAsync(cancellationToken);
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
            if (isNew)
            {
                if (downloadedSetup is not null)
                    UpdateInstaller.Remove(downloadedSetup);
                downloadedSetup = null;
            }
            else if (downloadedSetup is not null && !manual)
                return;

            if (availableUpdate is not null && update.Version.CompareTo(availableUpdate.Version) < 0)
                return;

            availableUpdate = update;
            var message = $"CODEGA VPN {update.Version} yayımlandı.";
            if (downloadedSetup is null && update.Installer is { } installer)
            {
                var downloading = true;
                SetUpdateMessage($"Sürüm {update.Version} indiriliyor…", canApply: false, busy: true);
                UpdateCheckProgress.IsIndeterminate = false;
                UpdateCheckProgress.Value = 0;
                var progress = new Progress<int>(percent =>
                {
                    if (!closed && downloading)
                        UpdateCheckProgress.Value = percent;
                });
                try
                {
                    var path = await UpdateInstaller.DownloadAsync(installer, progress, cancellationToken);
                    if (closed || cancellationToken.IsCancellationRequested)
                    {
                        UpdateInstaller.Remove(path);
                        return;
                    }
                    downloadedSetup = path;
                }
                catch (Exception error) when (error is HttpRequestException or System.IO.IOException or System.IO.InvalidDataException
                                              or UnauthorizedAccessException or OperationCanceledException)
                {
                    if (closed || cancellationToken.IsCancellationRequested)
                        return;
                    message += " Otomatik indirme tamamlanamadı.";
                }
                finally { downloading = false; }
            }

            if (downloadedSetup is not null)
                message = $"Sürüm {update.Version} kuruluma hazır. Yeniden başlatırken açık bağlantılar kapanır.";
            SetUpdateMessage(message, canApply: downloadedSetup is not null);
            if (isNew || manual || downloadedSetup is not null)
            {
                updatePopupPending = true;
                ShowPendingUpdatePopup();
                if (updatePopupPending && !manual)
                    ShowUpdateBalloon(downloadedSetup is not null ? $"CODEGA VPN {update.Version} kuruluma hazır." : message);
            }
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException
                                      or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            if (manual && !closed)
                ShowError("Güncelleme denetimi tamamlanamadı. İnternet bağlantınızı kontrol edip tekrar deneyin.");
        }
        finally
        {
            updateChecking = false;
            if (!closed)
                SetUpdateCheckState(checking: false);
        }
    }

    private void SetUpdateMessage(string message, bool canApply, bool busy = false)
    {
        UpdateText.Text = message;
        UpdatePopupText.Text = message;
        UpdateBannerAction.Content = UpdatePopupAction.Content = canApply ? "Güncelle ve yeniden başlat" : "Sürüm sayfası";
        UpdateBannerAction.IsEnabled = UpdatePopupAction.IsEnabled = !busy;
        UpdateNotice.Visibility = Visibility.Visible;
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

    private async void OpenUpdate_Click(object sender, RoutedEventArgs e) => await ApplyOrOpenUpdateAsync();

    private void DismissUpdate_Click(object sender, RoutedEventArgs e)
    {
        updatePopupPending = false;
        UpdatePopup.IsOpen = false;
        UpdateNotice.Visibility = Visibility.Collapsed;
    }

    private async Task ApplyOrOpenUpdateAsync()
    {
        if (availableUpdate is null || applyingUpdate || closed)
            return;

        var update = availableUpdate;
        updatePopupPending = false;
        UpdatePopup.IsOpen = false;
        if (downloadedSetup is null || update.Installer is not { } installer)
        {
            try { Process.Start(new ProcessStartInfo(update.ReleasePage.AbsoluteUri) { UseShellExecute = true })?.Dispose(); }
            catch (Exception error) { ShowError(error.Message); }
            return;
        }

        if (starting)
        {
            ShowError("Bağlantı işlemi bitince güncellemeyi yeniden başlatın.");
            return;
        }

        applyingUpdate = true;
        UpdateBannerAction.IsEnabled = UpdatePopupAction.IsEnabled = false;
        try
        {
            await UpdateInstaller.LaunchAsync(downloadedSetup, installer, updateLifetime.Token);
            downloadedSetup = null;
            await ExitAsync();
        }
        catch (Exception error)
        {
            if (!closed)
            {
                ShowError(error.Message);
                UpdateBannerAction.IsEnabled = UpdatePopupAction.IsEnabled = true;
            }
        }
        finally { applyingUpdate = false; }
    }
}
