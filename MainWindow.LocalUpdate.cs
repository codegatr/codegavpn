using System.IO;
using System.Windows;
using Microsoft.Win32;

namespace CodegaVpn;

public partial class MainWindow
{
    private async void LocalUpdate_Click(object sender, RoutedEventArgs e)
    {
        if (updateChecking || applyingUpdate || exiting)
            return;

        var picker = new OpenFileDialog
        {
            Title = "İmzalı CODEGA güncelleme bildirimini seçin",
            Filter = "CODEGA güncelleme bildirimi (*.json)|*.json",
            CheckFileExists = true
        };
        if (picker.ShowDialog(this) != true)
            return;

        var token = updateLifetime.Token;
        updateChecking = true;
        SetUpdateCheckState(checking: true);
        CheckUpdatesButton.Content = "Doğrulanıyor…";
        try
        {
            var manifest = await SignedUpdateManifest.ReadFileAsync(picker.FileName, token);
            if (manifest.Version.CompareTo(ReleaseVersion.Current) <= 0)
                throw new InvalidDataException("Yerel paket, yüklü sürümden daha yeni olmalı.");

            var installer = Path.Combine(Path.GetDirectoryName(picker.FileName)!, manifest.InstallerName);
            if (!File.Exists(installer))
                throw new InvalidDataException($"İmzalı bildirimle aynı klasörde {manifest.InstallerName} bulunamadı.");

            var asset = manifest.ToAsset();
            var staged = await UpdateInstaller.StageLocalAsync(installer, asset, token);
            if (closed)
            {
                UpdateInstaller.Remove(staged);
                return;
            }

            if (downloadedSetup is not null)
                UpdateInstaller.Remove(downloadedSetup);
            downloadedSetup = staged;
            availableUpdate = new AvailableUpdate(manifest.Version, SignedUpdateManifest.Mirror, asset);
            SetUpdateMessage($"Sürüm {manifest.Version} yerel paketten doğrulandı. Kuruluma hazır.", canApply: true);
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or OperationCanceledException)
        {
            if (!closed)
                ShowError(error is InvalidDataException ? error.Message : "Yerel güncelleme paketi okunamadı.");
        }
        finally
        {
            updateChecking = false;
            if (!closed)
                SetUpdateCheckState(checking: false);
        }
    }
}
