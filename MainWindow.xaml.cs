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
    private CancellationTokenSource? updateDownload;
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
    private bool activeWebProcessing;
    private bool activeDiscordOnly;
    private bool activeSelectedAppsOnly;
    private bool activePostQuantumDns;
    private bool activeEncryptedDns;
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
            CloseDiscordRelay();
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
            await RefreshWarpAsync();
            await MonitorInternetAsync();
            if (closed)
                return;
            if (!starting && discordRelay is not null && discordViaLocalEngine && !session.IsRunning)
            {
                CloseDiscordRelay();
                DiscordRepairStatus.Text = "Yerel motor kapandı. Discord onarımını yeniden başlatabilirsiniz.";
            }
            else if (!starting)
                RenderDiscordRepair();

            RenderStatus();
            await RefreshTrafficAsync();
        };
        updateTimer.Tick += async (_, _) => await CheckForUpdateAsync();
        Closed += (_, _) =>
        {
            closed = true;
            statusTimer.Stop();
            updateTimer.Stop();
            CloseDiscordRelay();
            tunnel.Dispose();
            session.Dispose();
            connectivity.Dispose();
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

    private async void OpenBrowser_Click(object sender, RoutedEventArgs e) => await OpenLocalBrowserAsync();

    private async Task OpenLocalBrowserAsync(Uri? page = null)
    {
        if (starting || exiting || applyingUpdate)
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
            session.OpenBrowser(page);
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

    private async void Network_Click(object sender, RoutedEventArgs e) =>
        await ChangeSystemConnectionAsync(reconnect: false);

    private async Task ChangeSystemConnectionAsync(bool reconnect)
    {
        if (starting || exiting || applyingUpdate || (reconnect && !tunnel.IsRunning))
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
                if (closed)
                    return;

                RenderTraffic();
                if (!reconnect)
                    return;
            }

            await StartSystemConnectionAsync(connectionOptions, reconnect);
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

    private async Task StartSystemConnectionAsync(ConnectionOptions options, bool reconnect)
    {
        warpState = await CloudflareConnection.GetStatusAsync();
        if (warpState is WarpState.Connected or WarpState.Connecting or WarpState.Unknown)
        {
            if (!closed)
                ShowError("Cloudflare WARP etkin veya durumu doğrulanamadı. Bağlantı çakışmasını önlemek için CODEGA sistem geneli modu başlatılmadı.");
            return;
        }
        if (closed)
            return;

        var baseline = await Task.Run(WindowsTunnelTraffic.Read);
        if (closed)
            return;
        if (options.UseWebEngine)
            await session.StartAsync();
        if (closed)
            return;

        if (!await connectivity.IsReachableAsync(updateLifetime.Token))
        {
            if (!closed)
                ShowError("İnternet doğrulanamadı. Windows bağlantısını korumak için sistem geneli mod açılmadı.");
            return;
        }
        if (closed)
            return;

        await tunnel.StartAsync(session.ProxyPort, options);
        if (closed)
            return;
        activeWebProcessing = options.UseWebEngine;
        activeDiscordOnly = options.UseDiscordEngine && !options.UseGeneralWebEngine;
        activeSelectedAppsOnly = options.SelectedAppsOnly;
        activePostQuantumDns = options.PostQuantumDns;
        activeEncryptedDns = options.UseEncryptedDns;
        if (!await WaitForInternetAfterStartAsync(updateLifetime.Token) && !closed)
        {
            await StopForInternetAsync("Sistem geneli bağlantı açılınca internet erişimi doğrulanamadı.");
            return;
        }
        if (closed)
            return;

        activeConnectionOptions = options;
        if (reconnect)
            ConnectionSettingsStatus.Text = "Ayarlar bu bağlantıya uygulandı.";
        ResetInternetMonitor();
        tunnelTraffic = new TrafficSession(baseline);
        showTunnelTraffic = true;
        RenderTraffic();
        await RefreshTrafficAsync();
    }

    private string ActiveRoutingStatus() =>
        activeDiscordOnly ? "DISCORD WEB İŞLEME ETKİN" : activeWebProcessing
            ? (activeSelectedAppsOnly ? "WEB İŞLEME · SEÇİLİ UYGULAMALAR" : "WEB İŞLEME ETKİN")
            : "SİSTEM GENELİNDE ETKİN · DOĞRUDAN";

    private void RenderStatus()
    {
        RenderWarp();
        StatusText.Text = starting ? "BEKLEYİN..." : tunnel.IsRunning
            ? ActiveRoutingStatus()
            : session.IsRunning ? "YEREL MOTOR ETKİN" : "HAZIR";
        if (!starting && tunnel.IsRunning && activeEncryptedDns)
            StatusText.Text += activePostQuantumDns ? " · POST-KUANTUM DNS" : " · ŞİFRELİ DNS";
        NetworkButton.Content = tunnel.IsRunning ? "Sistem genelini durdur" : "Sistem genelinde başlat";
        NetworkButton.IsEnabled = !starting && !exiting;
        StatusDot.Fill = (Brush)FindResource(tunnel.IsRunning || session.IsRunning ? "Accent" : "Muted");
        OpenBrowserButton.IsEnabled = OpenDiscordButton.IsEnabled = !starting && !exiting;
        RepairDiscordButton.IsEnabled = RestartDiscordButton.IsEnabled = !starting && !exiting && !applyingUpdate;
        ConnectionSettings.IsEnabled = !starting && !exiting;
        RefreshApplyButton();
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
            var downloadCancelled = false;
            if (downloadedSetup is null && update.Installer is { } installer)
            {
                if (isNew)
                    NotifyUpdate($"CODEGA VPN {update.Version} bulundu. İndirme başlatılıyor.", manual);

                var result = await DownloadUpdateAsync(update, installer, cancellationToken);
                downloadCancelled = result.Cancelled;
                if (closed || cancellationToken.IsCancellationRequested)
                    return;
                if (result.Message is not null)
                    message = result.Message;
            }

            if (downloadedSetup is not null)
                message = $"Sürüm {update.Version} kuruluma hazır. Yeniden başlatırken açık bağlantılar kapanır.";
            SetUpdateMessage(message, canApply: downloadedSetup is not null,
                canRetry: downloadedSetup is null && update.Installer is not null);
            if (!downloadCancelled && (manual || downloadedSetup is not null || isNew && update.Installer is null))
                NotifyUpdate(downloadedSetup is not null ? $"CODEGA VPN {update.Version} kuruluma hazır." : message, manual);
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException
                                      or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            if ((manual || availableUpdate is null) && !closed && !cancellationToken.IsCancellationRequested)
                SetUpdateMessage("Sürüm bilgisi alınamadı. Yeniden denetleyebilir veya sürüm sayfasını açabilirsiniz.",
                    canApply: downloadedSetup is not null, canRetry: availableUpdate?.Installer is not null);
        }
        finally
        {
            updateChecking = false;
            if (!closed)
                SetUpdateCheckState(checking: false);
        }
    }

    private async Task<(string? Message, bool Cancelled)> DownloadUpdateAsync(AvailableUpdate update, UpdateAsset installer, CancellationToken cancel)
    {
        using var download = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        updateDownload = download;
        UpdateDismissButton.Content = "İndirmeyi iptal et";
        CheckUpdatesButton.Content = "İndiriliyor…";
        UpdateCheckProgress.IsIndeterminate = false;

        try
        {
            for (var attempt = 1; ; attempt++)
            {
                UpdateCheckProgress.Value = 0;
                var phase = attempt == 1 ? "İndirme başlatılıyor" : "İndirme yeniden deneniyor";
                SetUpdateMessage($"Sürüm {update.Version} · {phase}…", canApply: false, busy: true);
                var receiving = true;
                var progress = new Progress<int>(percent =>
                {
                    if (closed || !receiving || download.IsCancellationRequested)
                        return;
                    UpdateCheckProgress.Value = percent;
                    UpdateText.Text = UpdatePopupText.Text = percent == 100
                        ? $"Sürüm {update.Version} doğrulandı."
                        : $"Sürüm {update.Version} indiriliyor · %{percent}";
                });

                try
                {
                    var source = attempt > 1 && installer.Url.IdnHost == SignedUpdateManifest.Mirror.IdnHost
                        ? installer with { Url = ReleaseUpdates.GitHubInstaller(update.Version) }
                        : installer;
                    var path = await UpdateInstaller.DownloadAsync(source, progress, download.Token);
                    if (closed || download.IsCancellationRequested)
                    {
                        UpdateInstaller.Remove(path);
                        return ("İndirme iptal edildi. Yeniden denetleyebilir veya sürüm sayfasını açabilirsiniz.", true);
                    }
                    downloadedSetup = path;
                    return (null, false);
                }
                catch (Exception error) when (attempt == 1 && !download.IsCancellationRequested &&
                                              ShouldRetryDownload(error, installer))
                {
                    await Task.Delay(TimeSpan.FromSeconds(1.5), download.Token);
                }
                catch (TimeoutException error)
                {
                    return ($"{error.Message} Yeniden denetleyebilir veya sürüm sayfasını açabilirsiniz.", false);
                }
                catch (Exception error) when (error is HttpRequestException or System.IO.IOException
                                              or System.IO.InvalidDataException or UnauthorizedAccessException)
                {
                    return ("Otomatik indirme tamamlanamadı. Yeniden denetleyebilir veya sürüm sayfasını açabilirsiniz.", false);
                }
                finally { receiving = false; }
            }
        }
        catch (OperationCanceledException) when (download.IsCancellationRequested)
        {
            return ("İndirme iptal edildi. Yeniden denetleyebilir veya sürüm sayfasını açabilirsiniz.", true);
        }
        finally
        {
            updateDownload = null;
            if (!closed)
                UpdateDismissButton.Content = "Kapat";
        }
    }

    private static bool ShouldRetryDownload(Exception error, UpdateAsset installer) =>
        error is TimeoutException ||
        error is HttpRequestException request &&
            (installer.Url.IdnHost == SignedUpdateManifest.Mirror.IdnHost ||
             request.StatusCode is null || (int)request.StatusCode is 408 or 429 or 500 or 502 or 503 or 504) ||
        error is System.IO.InvalidDataException && installer.Url.IdnHost == SignedUpdateManifest.Mirror.IdnHost;

    private void NotifyUpdate(string message, bool manual)
    {
        if (UpdatePopup.IsOpen)
            return;

        updatePopupPending = true;
        ShowPendingUpdatePopup();
        if (updatePopupPending && !manual)
            ShowUpdateBalloon(message);
    }

    private void SetUpdateMessage(string message, bool canApply, bool busy = false, bool canRetry = false)
    {
        UpdateHeading.Text = busy ? "Güncelleme indiriliyor" : canApply ? "Güncelleme hazır" : "Güncelleme mevcut";
        UpdatePopupHeading.Text = canApply ? "Yeni sürüm hazır" : "Yeni sürüm mevcut";
        UpdateText.Text = message;
        UpdatePopupText.Text = message;
        UpdateBannerAction.Content = UpdatePopupAction.Content = canApply ? "Güncelle ve yeniden başlat"
            : canRetry ? "Yeniden dene" : "Sürüm sayfası";
        UpdateReleaseLink.Visibility = canRetry ? Visibility.Visible : Visibility.Collapsed;
        UpdateBannerAction.IsEnabled = true;
        UpdatePopupAction.IsEnabled = !busy;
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
        CheckUpdatesButton.IsEnabled = LocalUpdateButton.IsEnabled = !checking;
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
        menu.Items.Add("Geri bildirim gönder", null, (_, _) => Dispatcher.BeginInvoke(OpenFeedback));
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

    internal async Task ExitAsync()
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

    private void OpenUpdateRelease_Click(object sender, RoutedEventArgs e) => OpenUpdateRelease();

    private void OpenUpdateRelease()
    {
        try
        {
            Process.Start(new ProcessStartInfo((availableUpdate?.ReleasePage ?? ReleaseUpdates.PublicReleasePage).AbsoluteUri)
                { UseShellExecute = true })?.Dispose();
        }
        catch (Exception error) { ShowError(error.Message); }
    }

    private void DismissUpdate_Click(object sender, RoutedEventArgs e)
    {
        if (updateDownload is { } activeDownload)
        {
            activeDownload.Cancel();
            return;
        }

        updatePopupPending = false;
        UpdatePopup.IsOpen = false;
        UpdateNotice.Visibility = Visibility.Collapsed;
    }

    private async Task ApplyOrOpenUpdateAsync()
    {
        if (applyingUpdate || closed)
            return;

        var update = availableUpdate;
        updatePopupPending = false;
        UpdatePopup.IsOpen = false;
        if (downloadedSetup is null || update?.Installer is not { } installer)
        {
            if (!updateChecking && update?.Installer is not null)
            {
                await CheckForUpdateAsync(manual: true);
                return;
            }

            OpenUpdateRelease();
            return;
        }

        if (updateChecking)
            return;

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
