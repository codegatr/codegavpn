using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace CodegaVpn;

public partial class MainWindow
{
    private ConnectionOptions connectionOptions = ConnectionOptions.Default;
    private bool loadingConnectionSettings = true;
    private ConnectionOptions? activeConnectionOptions;

    private void InitializeConnectionSettings()
    {
        connectionOptions = ConnectionOptions.Load();
        DnsProfile.SelectedValue = connectionOptions.Dns;
        WebProcessing.IsChecked = connectionOptions.WebProcessing;
        DiscordAccess.IsChecked = connectionOptions.UseDiscordEngine;
        PostQuantumDns.IsChecked = connectionOptions.PostQuantumDns;
        RefreshRoutingOptions();
        DirectApps.ItemsSource = connectionOptions.RoutingApps;
        loadingConnectionSettings = false;
    }

    private void DnsProfile_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (loadingConnectionSettings || DnsProfile.SelectedValue is not string dns)
            return;

        if (!SaveConnectionSettings(connectionOptions with { Dns = dns }))
        {
            loadingConnectionSettings = true;
            DnsProfile.SelectedValue = connectionOptions.Dns;
            loadingConnectionSettings = false;
        }
    }

    private void WebProcessing_Changed(object sender, RoutedEventArgs e)
    {
        if (loadingConnectionSettings)
            return;

        var requested = WebProcessing.IsChecked == true;
        if (SaveConnectionSettings(connectionOptions with { WebProcessing = requested, EncryptedDns = connectionOptions.EncryptedDns ?? connectionOptions.WebProcessing }))
        {
            RefreshRoutingOptions();
            return;
        }

        loadingConnectionSettings = true;
        WebProcessing.IsChecked = connectionOptions.WebProcessing;
        loadingConnectionSettings = false;
    }

    private void DiscordAccess_Changed(object sender, RoutedEventArgs e)
    {
        if (loadingConnectionSettings)
            return;
        SaveConnectionSettings(connectionOptions with { DiscordAccess = DiscordAccess.IsChecked == true });
        RefreshRoutingOptions();
    }

    private void EncryptedDns_Changed(object sender, RoutedEventArgs e)
    {
        if (loadingConnectionSettings)
            return;

        SaveConnectionSettings(connectionOptions with { EncryptedDns = EncryptedDns.IsChecked == true });
        RefreshRoutingOptions();
    }

    private void PostQuantumDns_Changed(object sender, RoutedEventArgs e)
    {
        if (loadingConnectionSettings)
            return;

        if (SaveConnectionSettings(connectionOptions with { PostQuantumDns = PostQuantumDns.IsChecked == true }))
        {
            RefreshRoutingOptions();
            return;
        }

        loadingConnectionSettings = true;
        PostQuantumDns.IsChecked = connectionOptions.PostQuantumDns;
        loadingConnectionSettings = false;
    }

    private void AppRoutingMode_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (loadingConnectionSettings || AppRoutingMode.SelectedValue is not string value)
            return;

        SaveConnectionSettings(connectionOptions with { SelectedAppsOnly = value == "selected" });
        RefreshRoutingOptions();
    }

    private void RefreshRoutingOptions()
    {
        AdvancedRoutingOptions.IsEnabled = connectionOptions.WebProcessing;
        var wasLoading = loadingConnectionSettings;
        loadingConnectionSettings = true;
        AppRoutingMode.SelectedValue = connectionOptions.SelectedAppsOnly ? "selected" : "exceptions";
        DiscordAccess.IsChecked = connectionOptions.UseDiscordEngine;
        RoutingHint.Text = connectionOptions.SelectedAppsOnly
            ? "Listedeki uygulamaların HTTP ve HTTPS bağlantıları yerel motordan geçer. Liste boşsa tüm uygulamalar doğrudan bağlanır."
            : "Listedeki uygulamalar yerel web işlemesini atlar.";
        EncryptedDns.IsChecked = connectionOptions.UseEncryptedDns;
        EncryptedDns.IsEnabled = !connectionOptions.PostQuantumDns;
        DnsProfile.IsEnabled = connectionOptions.UseEncryptedDns && !connectionOptions.PostQuantumDns;
        loadingConnectionSettings = wasLoading;
    }

    private void AddDirectApp_Click(object sender, RoutedEventArgs e)
    {
        var picker = new OpenFileDialog
        {
            Title = "Yönlendirme listesine eklenecek uygulamayı seçin",
            Filter = "Windows uygulamaları (*.exe)|*.exe",
            CheckFileExists = true
        };
        if (picker.ShowDialog(this) != true)
            return;

        AddRoutingApp(picker.FileName);
    }

    private async void AddRunningApp_Click(object sender, RoutedEventArgs e)
    {
        AddRunningAppButton.IsEnabled = false;
        try
        {
            var apps = await Task.Run(RunningApp.Read);
            if (closed || exiting)
                return;
            if (apps.Length == 0)
            {
                ConnectionSettingsStatus.Text = "Listelenebilen açık uygulama yok. Bir .exe dosyası seçebilirsiniz.";
                return;
            }

            var picker = new RunningAppsDialog(apps) { Owner = this };
            if (picker.ShowDialog() == true && !closed && !exiting && picker.SelectedPath is { } path)
                AddRoutingApp(path);
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            if (!closed)
                ConnectionSettingsStatus.Text = "Çalışan uygulamalar okunamadı. Bir .exe dosyası seçebilirsiniz.";
        }
        finally
        {
            if (!closed)
                AddRunningAppButton.IsEnabled = true;
        }
    }

    private void AddRoutingApp(string path)
    {
        if (!ConnectionOptions.IsExecutablePath(path))
        {
            ConnectionSettingsStatus.Text = "Yerel diskteki bir .exe dosyasını seçin.";
            return;
        }
        if (connectionOptions.RoutingApps.Contains(path, StringComparer.OrdinalIgnoreCase))
        {
            ConnectionSettingsStatus.Text = "Bu uygulama zaten listede.";
            return;
        }
        if (connectionOptions.RoutingApps.Length >= ConnectionOptions.MaxApps)
        {
            ConnectionSettingsStatus.Text = $"En fazla {ConnectionOptions.MaxApps} uygulama eklenebilir.";
            return;
        }

        if (SaveConnectionSettings(WithRoutingApps([.. connectionOptions.RoutingApps, path])))
            DirectApps.SelectedItem = path;
    }

    private void RemoveDirectApp_Click(object sender, RoutedEventArgs e)
    {
        if (DirectApps.SelectedItem is string path)
            SaveConnectionSettings(WithRoutingApps(connectionOptions.RoutingApps.Where(app => app != path).ToArray()));
    }

    private ConnectionOptions WithRoutingApps(string[] paths) => connectionOptions.SelectedAppsOnly
        ? connectionOptions with { SelectedWebApps = paths }
        : connectionOptions with { DirectApps = paths };

    private void DirectApps_SelectionChanged(object sender, SelectionChangedEventArgs e) =>
        RemoveDirectApp.IsEnabled = DirectApps.SelectedItem is string;

    private bool SaveConnectionSettings(ConnectionOptions updated)
    {
        try { updated.Save(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            ConnectionSettingsStatus.Text = "Bağlantı ayarları kaydedilemedi.";
            return false;
        }

        connectionOptions = updated;
        if (!ReferenceEquals(DirectApps.ItemsSource, updated.RoutingApps))
            DirectApps.ItemsSource = updated.RoutingApps;
        ConnectionSettingsStatus.Text = tunnel.IsRunning
            ? "Ayarlar kaydedildi."
            : "Ayarlar kaydedildi. Sistem genelinde bağlantı başladığında uygulanır.";
        RefreshApplyButton();
        return true;
    }

    private bool ConnectionSettingsPending =>
        tunnel.IsRunning && activeConnectionOptions is { } active && !active.HasSameRouting(connectionOptions);

    private void RefreshApplyButton()
    {
        ApplyConnectionSettingsButton.Visibility = ConnectionSettingsPending ? Visibility.Visible : Visibility.Collapsed;
        ApplyConnectionSettingsButton.IsEnabled = !starting && !exiting && !applyingUpdate;
    }

    private async void ApplyConnectionSettings_Click(object sender, RoutedEventArgs e)
    {
        if (ConnectionSettingsPending)
            await ChangeSystemConnectionAsync(reconnect: true);
    }
}
