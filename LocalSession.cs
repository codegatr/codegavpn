using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.Json;

namespace CodegaVpn;

internal sealed class LocalSession : IDisposable
{
    private Process? engine;
    private TaskCompletionSource<TrafficSample>? statsRequest;
    private const int PreferredPort = 19385;
    public int ProxyPort { get; private set; }

    private static readonly string Data = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CODEGA VPN");

    public bool IsRunning => engine is { HasExited: false };

    public async Task StartAsync()
    {
        if (IsRunning)
            return;
        Dispose();
        ProxyPort = FindAvailablePort();
        var start = new ProcessStartInfo(ExtractEngine())
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        foreach (var argument in new[] { "--listen", "127.0.0.1", "--port", ProxyPort.ToString(), "--auto", "--doh" })
            start.ArgumentList.Add(argument);

        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        engine = Process.Start(start) ?? throw new InvalidOperationException("Yerel ağ motoru başlatılamadı.");
        var process = engine;
        var processId = process.Id;
        process.EnableRaisingEvents = true;
        process.Exited += (_, _) => ready.TrySetException(new InvalidOperationException("Yerel ağ motoru beklenmedik şekilde kapandı."));
        process.OutputDataReceived += (_, line) =>
        {
            if (line.Data?.StartsWith("{\"type\":\"ready\",", StringComparison.Ordinal) == true)
                ready.TrySetResult();
            else if (line.Data?.StartsWith("{\"type\":\"stats\",", StringComparison.Ordinal) == true && ReferenceEquals(engine, process))
                ReadStats(processId, line.Data);
        };
        engine.ErrorDataReceived += (_, _) => { };
        engine.BeginOutputReadLine();
        engine.BeginErrorReadLine();
        try { await ready.Task.WaitAsync(TimeSpan.FromSeconds(12)); }
        catch
        {
            Dispose();
            throw;
        }
    }

    public async Task<TrafficSample?> ReadTrafficAsync()
    {
        var process = engine;
        if (process is null || process.HasExited)
            return null;

        var request = new TaskCompletionSource<TrafficSample>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (Interlocked.CompareExchange(ref statsRequest, request, null) is not null)
            return null;
        try
        {
            await process.StandardInput.WriteLineAsync("STATS");
            return await request.Task.WaitAsync(TimeSpan.FromSeconds(1));
        }
        catch (Exception error) when (error is IOException or TimeoutException or InvalidOperationException)
        {
            return null;
        }
        finally { Interlocked.CompareExchange(ref statsRequest, null, request); }
    }

    private void ReadStats(int processId, string line)
    {
        var request = Volatile.Read(ref statsRequest);
        if (request is null)
            return;
        try
        {
            using var json = JsonDocument.Parse(line);
            var data = json.RootElement;
            if (data.TryGetProperty("bytes_down", out var down) && down.TryGetUInt64(out var received) &&
                data.TryGetProperty("bytes_up", out var up) && up.TryGetUInt64(out var sent))
                request.TrySetResult(new TrafficSample(processId.ToString(), new TrafficBytes(received, sent)));
        }
        catch (JsonException) { }
    }

    public void OpenBrowser(Uri? page = null)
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
        var profile = ProxyPort == PreferredPort ? "Browser" : $"Browser-{ProxyPort}";
        var start = new ProcessStartInfo(browser) { UseShellExecute = false };
        foreach (var argument in new[] {
            $"--user-data-dir={Path.Combine(Data, profile)}",
            $"--proxy-server=socks5://127.0.0.1:{ProxyPort}",
            "--no-first-run", "--disable-quic", "--new-window", page?.AbsoluteUri ?? "about:blank"
        })
            start.ArgumentList.Add(argument);
        Process.Start(start)?.Dispose();
    }

    private static int FindAvailablePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, PreferredPort);
        try { listener.Start(); }
        catch (SocketException)
        {
            listener.Stop();
            listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
        }
        try { return ((IPEndPoint)listener.LocalEndpoint).Port; }
        finally { listener.Stop(); }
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
        var process = engine;
        if (process is null)
            return;
        engine = null;
        try
        {
            try { process.StandardInput.Close(); }
            catch (IOException) { }
            if (!process.WaitForExit(1200))
            {
                process.Kill();
                process.WaitForExit(1200);
            }
        }
        catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        finally { process.Dispose(); }
    }
}
