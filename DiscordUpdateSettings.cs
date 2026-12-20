using System.Diagnostics;
using System.IO;
using System.Text.Json.Nodes;

namespace CodegaVpn;

internal static class DiscordUpdateSettings
{
    private const string Key = "NEW_UPDATE_ENDPOINT";
    private static string Settings => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "discord", "settings.json");
    private static string Marker => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Codega", "VPN", "discord-update-owner.txt");
    private static string Installation => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Discord");

    public static void Enable(Uri endpoint)
    {
        var lastWrite = File.GetLastWriteTimeUtc(Settings);
        var settings = ReadSettings(Settings);
        if (settings.ContainsKey(Key))
            throw new InvalidOperationException("Discord'un özel güncelleme adresi var. Mevcut ayar korunuyor.");

        Directory.CreateDirectory(Path.GetDirectoryName(Marker)!);
        WriteAtomic(Marker, endpoint.AbsoluteUri);
        settings[Key] = endpoint.AbsoluteUri;
        try { WriteAtomic(Settings, settings.ToJsonString(), lastWrite); }
        catch
        {
            File.Delete(Marker);
            throw;
        }
    }

    public static void Restore()
    {
        if (!File.Exists(Marker))
            return;
        var endpoint = File.ReadAllText(Marker);
        if (File.Exists(Settings))
        {
            var lastWrite = File.GetLastWriteTimeUtc(Settings);
            var settings = ReadSettings(Settings);
            if (RemoveOwnedEndpoint(settings, endpoint))
                WriteAtomic(Settings, settings.ToJsonString(), lastWrite);
        }
        File.Delete(Marker);
    }

    internal static bool RemoveOwnedEndpoint(JsonObject settings, string endpoint) =>
        Uri.TryCreate(endpoint, UriKind.Absolute, out var address) && address.Scheme == "http" &&
        address.Host == "127.0.0.1" && address.AbsolutePath == "/" &&
        settings[Key] is JsonValue value && value.TryGetValue<string>(out var configured) &&
        configured == endpoint && settings.Remove(Key);

    private static JsonObject ReadSettings(string path)
    {
        using var file = File.OpenRead(path);
        if (file.Length > 1024 * 1024 || JsonNode.Parse(file) is not JsonObject settings)
            throw new InvalidDataException("Discord ayarları okunamadı.");
        return settings;
    }

    private static void WriteAtomic(string path, string contents, DateTime? expectedWrite = null)
    {
        var pending = Path.Combine(Path.GetDirectoryName(path)!, $"{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllText(pending, contents);
            if (expectedWrite is { } expected && File.GetLastWriteTimeUtc(path) != expected)
                throw new IOException("Discord ayarları değişti. İşlemi yeniden deneyin.");
            File.Move(pending, path, overwrite: true);
        }
        finally { File.Delete(pending); }
    }

    public static async Task RestartAsync()
    {
        var executable = Path.Combine(Installation, "Discord.exe");
        var updater = Path.Combine(Installation, "Update.exe");
        if (!File.Exists(executable) && !File.Exists(updater))
            throw new FileNotFoundException("Discord masaüstü uygulaması bulunamadı.");

        var processes = Process.GetProcessesByName("Discord");
        try
        {
            var installed = processes.Where(process => !process.HasExited &&
                process.MainModule?.FileName is { } path &&
                path.StartsWith(Installation + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)).ToArray();
            foreach (var process in installed)
            {
                try { process.Kill(); }
                catch (InvalidOperationException) when (process.HasExited) { }
            }
            await Task.WhenAll(installed.Select(process => process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(8))));
        }
        finally
        {
            foreach (var process in processes)
                process.Dispose();
        }

        var start = new ProcessStartInfo(File.Exists(executable) ? executable : updater) { UseShellExecute = true };
        if (start.FileName == updater)
        {
            start.ArgumentList.Add("--processStart");
            start.ArgumentList.Add("Discord.exe");
        }
        Process.Start(start)?.Dispose();
    }
}
