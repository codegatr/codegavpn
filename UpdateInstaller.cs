using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using Microsoft.Win32;

namespace CodegaVpn;

internal sealed record UpdateAsset(Uri Url, long Length, byte[] Sha256);

internal static class UpdateInstaller
{
    internal const long MaximumBytes = 350 * 1024 * 1024;
    private const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\CODEGA.VPN";
    private static readonly string Cache = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CODEGA VPN", "Updates");

    public static async Task<string> DownloadAsync(UpdateAsset asset, IProgress<int> progress, CancellationToken cancel)
    {
        Directory.CreateDirectory(Cache);
        var path = Path.Combine(Cache, $"{Guid.NewGuid():N}.exe");
        try
        {
            using var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
            {
                Timeout = Timeout.InfiniteTimeSpan,
            };
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            timeout.CancelAfter(TimeSpan.FromMinutes(8));
            await using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 131072, useAsync: true);
            await TransferAsync(client, asset, output, progress, timeout.Token);
            return path;
        }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested)
        {
            Remove(path);
            throw new TimeoutException("Güncelleme indirmesi toplam süre sınırını aştı.");
        }
        catch
        {
            Remove(path);
            throw;
        }
    }

    public static async Task<string> StageLocalAsync(string source, UpdateAsset asset, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Cache);
        var path = Path.Combine(Cache, $"{Guid.NewGuid():N}.exe");
        try
        {
            await using var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read, 131072, useAsync: true);
            if (input.Length != asset.Length)
                throw new InvalidDataException("Yerel paket boyutu imzalı bildirimle eşleşmiyor.");

            await using var output = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 131072, useAsync: true);
            await input.CopyToAsync(output, cancellationToken);
            output.Position = 0;
            if (output.Length != asset.Length ||
                !CryptographicOperations.FixedTimeEquals(await SHA256.HashDataAsync(output, cancellationToken), asset.Sha256))
                throw new InvalidDataException("Yerel paketin SHA-256 doğrulaması başarısız oldu.");

            return path;
        }
        catch
        {
            Remove(path);
            throw;
        }
    }

    internal static async Task TransferAsync(HttpClient client, UpdateAsset asset, Stream output, IProgress<int> progress, CancellationToken cancel, TimeSpan? inactivityLimit = null)
    {
        using var inactivity = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        var limit = inactivityLimit ?? TimeSpan.FromSeconds(20);
        var token = inactivity.Token;
        try
        {
            inactivity.CancelAfter(limit);
            await TransferCoreAsync(client, asset, output, progress, inactivity, limit, token);
        }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested && inactivity.IsCancellationRequested)
        {
            throw new TimeoutException("Güncelleme sunucusundan 20 saniye boyunca veri alınamadı.");
        }
    }

    private static async Task TransferCoreAsync(HttpClient client, UpdateAsset asset, Stream output,
        IProgress<int> progress, CancellationTokenSource inactivity, TimeSpan limit, CancellationToken token)
    {
        using var response = await OpenDownloadAsync(client, asset.Url, token);
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength is { } declared && declared != asset.Length)
            throw new InvalidDataException("Paket boyutu yayımlanan değerle eşleşmiyor.");

        await using var input = await response.Content.ReadAsStreamAsync(token);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[131072];
        long total = 0;
        var last = -1;
        while (await input.ReadAsync(buffer, token) is > 0 and var count)
        {
            total += count;
            if (total > asset.Length)
                throw new InvalidDataException("Paket yayımlanan boyuttan büyük.");
            hash.AppendData(buffer, 0, count);
            inactivity.CancelAfter(limit);
            await output.WriteAsync(buffer.AsMemory(0, count), token);
            var percent = (int)Math.Min(99, total * 100 / asset.Length);
            if (percent != last)
            {
                last = percent;
                progress.Report(percent);
            }
        }
        if (total != asset.Length || !CryptographicOperations.FixedTimeEquals(hash.GetHashAndReset(), asset.Sha256))
            throw new InvalidDataException("Paketin SHA-256 doğrulaması başarısız oldu.");
        progress.Report(100);
    }

    private static async Task<HttpResponseMessage> OpenDownloadAsync(HttpClient client, Uri uri, CancellationToken cancel)
    {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            if (uri.Scheme != Uri.UriSchemeHttps || !uri.IsDefaultPort || uri.UserInfo.Length != 0 ||
                uri.IdnHost is not ("github.com" or "release-assets.githubusercontent.com" or "objects.githubusercontent.com") &&
                !(uri.IdnHost == SignedUpdateManifest.Mirror.IdnHost && uri.AbsolutePath.StartsWith("/updates/CODEGA-VPN-", StringComparison.Ordinal) && uri.AbsolutePath.EndsWith("-Setup-win-x64.exe", StringComparison.Ordinal)))
                throw new InvalidDataException("Güncelleme indirme adresi doğrulanamadı.");

            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancel);
            if ((int)response.StatusCode is not (301 or 302 or 303 or 307 or 308))
                return response;

            var next = response.Headers.Location;
            response.Dispose();
            if (next is null)
                break;
            uri = new Uri(uri, next);
        }
        throw new HttpRequestException("Güncelleme indirme adresine ulaşılamadı.");
    }

    public static async Task LaunchAsync(string path, UpdateAsset asset, CancellationToken cancel)
    {
        var app = Environment.ProcessPath ?? throw new InvalidOperationException("Program dosyası bulunamadı.");
        if (!string.Equals(Path.GetFileName(app), "CODEGA-VPN.exe", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Uygulama içi güncelleme için program dosyasının adı CODEGA-VPN.exe olmalı.");
        var folder = Path.GetDirectoryName(app)!;
        if (folder.IndexOfAny(['"', '\r', '\n']) >= 0)
            throw new InvalidOperationException("Program klasörü güncelleme için kullanılamıyor.");

        await using var verified = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 131072, useAsync: true);
        if (verified.Length != asset.Length ||
            !CryptographicOperations.FixedTimeEquals(await SHA256.HashDataAsync(verified, cancel), asset.Sha256))
            throw new InvalidDataException("İndirilen güncelleme paketi değişmiş.");

        var installed = IsInstalled(folder);
        var flags = installed ? "" : " /CODEGAPORTABLE";
        var start = new ProcessStartInfo(path)
        {
            UseShellExecute = false,
            Arguments = $"/S /CODEGAWAIT={Environment.ProcessId.ToString(CultureInfo.InvariantCulture)}{flags} /D={folder}"
        };
        using var process = Process.Start(start)
            ?? throw new InvalidOperationException("Güncelleme kurulumu başlatılamadı.");
    }

    private static bool IsInstalled(string folder)
    {
        using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64);
        using var entry = baseKey.OpenSubKey(UninstallKey);
        return entry?.GetValue("InstallLocation") is string installed &&
            string.Equals(Path.TrimEndingDirectorySeparator(installed), Path.TrimEndingDirectorySeparator(folder),
                          StringComparison.OrdinalIgnoreCase);
    }

    public static void Remove(string path)
    {
        try { File.Delete(path); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    public static void CleanOldDownloads()
    {
        try
        {
            if (!Directory.Exists(Cache))
                return;
            foreach (var path in Directory.EnumerateFiles(Cache, "*.exe"))
                if (Guid.TryParseExact(Path.GetFileNameWithoutExtension(path), "N", out _) &&
                    File.GetLastWriteTimeUtc(path) < DateTime.UtcNow.AddDays(-2))
                    Remove(path);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
