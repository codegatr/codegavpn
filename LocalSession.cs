using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;

namespace CodegaVpn;

internal sealed class LocalSession : IDisposable
{
    private Process? engine;
    private const int Port = 19385;

    private static readonly string Data = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CODEGA VPN");

    public bool IsRunning => engine is { HasExited: false };

    public async Task StartAsync()
    {
        if (IsRunning)
            return;
        Dispose();
        var start = new ProcessStartInfo(ExtractEngine())
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        foreach (var argument in new[] { "--listen", "127.0.0.1", "--port", Port.ToString(), "--auto", "--doh" })
            start.ArgumentList.Add(argument);

        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        engine = Process.Start(start) ?? throw new InvalidOperationException("Yerel ağ motoru başlatılamadı.");
        engine.EnableRaisingEvents = true;
        engine.Exited += (_, _) => ready.TrySetException(new InvalidOperationException("Yerel ağ motoru beklenmedik şekilde kapandı."));
        engine.OutputDataReceived += (_, line) =>
        {
            if (line.Data?.StartsWith("{\"type\":\"ready\",", StringComparison.Ordinal) == true)
                ready.TrySetResult();
        };
        engine.ErrorDataReceived += (_, _) => { };
        engine.BeginOutputReadLine();
        engine.BeginErrorReadLine();
        try { await ready.Task.WaitAsync(TimeSpan.FromSeconds(6)); }
        catch
        {
            Dispose();
            throw;
        }
    }

    public void OpenBrowser()
    {
        if (!IsRunning)
            throw new InvalidOperationException("Yerel ağ motoru etkin değil.");

        var paths = new[]
        {
            (Environment.SpecialFolder.ProgramFilesX86, @"Microsoft\Edge\Application\msedge.exe"),
            (Environment.SpecialFolder.ProgramFiles, @"Microsoft\Edge\Application\msedge.exe"),
            (Environment.SpecialFolder.ProgramFiles, @"Google\Chrome\Application\chrome.exe"),
            (Environment.SpecialFolder.LocalApplicationData, @"Google\Chrome\Application\chrome.exe")
        };
        var browser = paths.Select(item => Path.Combine(Environment.GetFolderPath(item.Item1), item.Item2))
                           .FirstOrDefault(File.Exists)
            ?? throw new FileNotFoundException("Microsoft Edge veya Google Chrome bulunamadı.");
        var start = new ProcessStartInfo(browser) { UseShellExecute = false };
        foreach (var argument in new[] {
            $"--user-data-dir={Path.Combine(Data, "Browser")}",
            $"--proxy-server=socks5://127.0.0.1:{Port}",
            "--no-first-run", "--disable-quic", "--new-window", "about:blank"
        })
            start.ArgumentList.Add(argument);
        Process.Start(start)?.Dispose();
    }

    private static string ExtractEngine()
    {
        using var stream = typeof(LocalSession).Assembly.GetManifestResourceStream("CodegaVpn.shroudly-core.exe")
            ?? throw new InvalidOperationException("Pakette yerel ağ motoru bulunamadı.");
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        var bytes = buffer.ToArray();
        var hash = Convert.ToHexString(SHA256.HashData(bytes));
        var directory = Path.Combine(Data, "Engine", hash);
        Directory.CreateDirectory(directory);
        var executable = Path.Combine(directory, "shroudly-core.exe");
        if (!File.Exists(executable) ||
            !string.Equals(Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(executable))), hash, StringComparison.Ordinal))
        {
            var temporary = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                File.WriteAllBytes(temporary, bytes);
                File.Move(temporary, executable, overwrite: true);
            }
            finally { File.Delete(temporary); }
        }
        return executable;
    }

    public void Dispose()
    {
        if (engine is null)
            return;
        try { engine.StandardInput.Close(); }
        catch (IOException) { }
        engine.Dispose();
        engine = null;
    }
}
