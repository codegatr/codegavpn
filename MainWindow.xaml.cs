using System.Diagnostics;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace CodegaVpn;

public partial class MainWindow : Window
{
    private readonly DispatcherTimer refreshTimer = new() { Interval = TimeSpan.FromSeconds(8) };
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
    private VpnProfile[] profiles = [];
    private bool loading = true;
    private bool busy;
    private bool readFailed;
    private VpnProfile? Selected => ProfilePicker.SelectedItem as VpnProfile;

    public MainWindow()
    {
        InitializeComponent();
        Loaded += async (_, _) =>
        {
            StartWarpStatus();
            updateTimer.Start();
            _ = CheckForUpdateAsync();
            await RefreshAsync();
            if (IsLoaded)
                refreshTimer.Start();
        };
        refreshTimer.Tick += async (_, _) => await RefreshAsync(background: true);
        updateTimer.Tick += async (_, _) => await CheckForUpdateAsync();
        Closed += (_, _) =>
        {
            refreshTimer.Stop();
            warpTimer.Stop();
            updateTimer.Stop();
            updateLifetime.Cancel();
            updateClient.Dispose();
            updateIcon?.Dispose();
            appIcon?.Dispose();
            updateLifetime.Dispose();
        };
        RenderStatus();
    }

    private async Task RefreshAsync(bool background = false)
    {
        if (busy)
            return;
        busy = true;
        RenderStatus();
        try
        {
            await ReadProfilesAsync();
        }
        catch (Exception error)
        {
            readFailed = true;
            if (!background)
                ShowNotice(error.Message, isError: true);
        }
        finally
        {
            loading = false;
            busy = false;
            RenderStatus();
        }
    }

    private async Task ReadProfilesAsync(string? selectName = null)
    {
        var selected = Selected;
        var latest = (await VpnProfiles.ReadAsync())
            .OrderBy(profile => profile.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(profile => profile.Shared)
            .ToArray();
        readFailed = false;
        if (selectName is null && profiles.SequenceEqual(latest))
            return;

        profiles = latest;
        ProfilePicker.ItemsSource = profiles;
        ProfilePicker.SelectedItem =
            profiles.FirstOrDefault(profile => selectName is not null && !profile.Shared &&
                                               string.Equals(profile.Name, selectName, StringComparison.OrdinalIgnoreCase))
            ?? profiles.FirstOrDefault(profile => profile.Guid == selected?.Guid && profile.Shared == selected.Shared)
            ?? profiles.FirstOrDefault(profile => profile.Connected)
            ?? profiles.FirstOrDefault();
    }

    private void RenderStatus()
    {
        var profile = Selected;
        var connected = !readFailed && profile?.Connected == true;
        var transitioning = profile?.Status is "Connecting" or "Disconnecting";
        StatusTitle.Text = loading ? "Profiller okunuyor" : readFailed ? "Durum alınamadı" : profile?.Status switch
        {
            "Connected" => "Bağlı",
            "Connecting" => "Bağlanıyor",
            "Disconnecting" => "Bağlantı kapanıyor",
            _ => profile is null ? "VPN profili yok" : "Bağlı değil"
        };
        ProfileDetail.Text = profile is null ? (loading ? "Profiller yükleniyor." : "Seçilebilecek VPN profili yok.")
            : $"{profile.Protocol}  ·  {profile.Server}  ·  {(profile.Shared ? "Tüm kullanıcılar" : "Kişisel profil")}";
        ProfilePicker.Visibility = profiles.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        ConnectButton.Content = connected ? "Bağlantıyı kes" : "Bağlan";
        ConnectButton.IsEnabled = !busy && !readFailed && !transitioning && profile is not null;
        RefreshButton.IsEnabled = !busy;
        ProfilePicker.IsEnabled = !busy;
        AddButton.IsEnabled = !busy;
        SaveButton.IsEnabled = !busy;
    }

    private async void Connect_Click(object sender, RoutedEventArgs e)
    {
        if (busy || Selected is not { } profile)
            return;
        busy = true;
        NoticePanel.Visibility = Visibility.Collapsed;
        RenderStatus();
        try
        {
            if (profile.Connected)
                await RasConnection.DisconnectAsync(profile);
            else if (!RasConnection.Connect(profile, new WindowInteropHelper(this).Handle))
                ShowNotice("Bağlantı işlemi iptal edildi.");
            await ReadProfilesAsync();
        }
        catch (Exception error)
        {
            ShowNotice(error.Message, isError: true);
        }
        finally
        {
            busy = false;
            RenderStatus();
        }
    }

    private async void SaveProfile_Click(object sender, RoutedEventArgs e)
    {
        if (busy)
            return;
        var name = ProfileName.Text.Trim();
        var server = ServerAddress.Text.Trim();
        if (name.Length == 0 || name.Any(char.IsControl) || name.IndexOfAny(['[', ']', '=', '"', '\\', '/']) >= 0)
        {
            ShowNotice("Geçerli bir profil adı girin.", isError: true);
            ProfileName.Focus();
            return;
        }
        if (Uri.CheckHostName(server) == UriHostNameType.Unknown)
        {
            ShowNotice("VPN sunucusunun alan adını veya IP adresini girin.", isError: true);
            ServerAddress.Focus();
            return;
        }

        busy = true;
        RenderStatus();
        try
        {
            await VpnProfiles.AddAsync(name, server, SplitTunnel.IsChecked == true);
            HideEditor();
            ShowNotice("IKEv2 profili Windows’a kaydedildi.");
            try
            {
                await ReadProfilesAsync(name);
            }
            catch (Exception)
            {
                readFailed = true;
                ShowNotice("Profil kaydedildi. Windows profillerini yeniden yüklemek için Yenile’yi seçin.", isError: true);
            }
        }
        catch (Exception error)
        {
            ShowNotice(error.Message, isError: true);
        }
        finally
        {
            busy = false;
            RenderStatus();
        }
    }

    private void ShowNotice(string message, bool isError = false)
    {
        NoticeText.Text = string.IsNullOrWhiteSpace(message) ? "Windows VPN işlemi tamamlanamadı." : message;
        NoticeText.Foreground = isError ? new SolidColorBrush(Color.FromRgb(255, 181, 174)) : Foreground;
        NoticePanel.Visibility = Visibility.Visible;
        if (isError && Editor.Visibility == Visibility.Visible)
            NoticePanel.BringIntoView();
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e)
    {
        NoticePanel.Visibility = Visibility.Collapsed;
        await RefreshAsync();
    }

    private void ProfilePicker_SelectionChanged(object sender, SelectionChangedEventArgs e) => RenderStatus();

    private void ShowEditor_Click(object sender, RoutedEventArgs e)
    {
        Editor.Visibility = Visibility.Visible;
        NoticePanel.Visibility = Visibility.Collapsed;
        ProfileName.Focus();
        Editor.BringIntoView();
    }

    private void HideEditor_Click(object sender, RoutedEventArgs e)
    {
        if (!busy)
            HideEditor();
    }

    private void HideEditor()
    {
        Editor.Visibility = Visibility.Collapsed;
        ProfileName.Clear();
        ServerAddress.Clear();
        SplitTunnel.IsChecked = false;
        AddButton.Focus();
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
            ShowNotice(error.Message, isError: true);
        }
    }

    private void OpenSettings_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo("ms-settings:network-vpn") { UseShellExecute = true })?.Dispose();
        }
        catch (Exception error)
        {
            ShowNotice(error.Message, isError: true);
        }
    }

    private void OpenOperaVpn_Click(object sender, RoutedEventArgs e)
    {
        const string appPath = @"Software\Microsoft\Windows\CurrentVersion\App Paths\opera.exe";
        const string help = "https://www.opera.com/tr/features/free-vpn";
        try
        {
            using var currentUser = Registry.CurrentUser.OpenSubKey(appPath);
            using var localMachine = Registry.LocalMachine.OpenSubKey(appPath);
            var opera = currentUser?.GetValue(null) as string ?? localMachine?.GetValue(null) as string;
            if (opera is not null && System.IO.Path.IsPathFullyQualified(opera) && System.IO.File.Exists(opera))
            {
                var start = new ProcessStartInfo(opera) { UseShellExecute = true };
                start.ArgumentList.Add("opera://settings/?search=VPN");
                Process.Start(start)?.Dispose();
            }
            else
                Process.Start(new ProcessStartInfo(help) { UseShellExecute = true })?.Dispose();
        }
        catch (Exception error)
        {
            ShowNotice(error.Message, isError: true);
        }
    }
}
