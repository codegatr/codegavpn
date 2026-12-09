using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text.Json.Nodes;

namespace CodegaVpn;

internal static class TunnelWorker
{
    private const uint CtrlC = 0;

    public static async Task RunAsync(string id, string port)
    {
        if (!Guid.TryParseExact(id, "N", out _) || !int.TryParse(port, out var proxyPort) || proxyPort is not (0 or >= 1024 and <= 65535))
            return;

        using var channel = new NamedPipeClientStream(".", NetworkTunnel.PipeName(id), PipeDirection.InOut,
            PipeOptions.Asynchronous, TokenImpersonationLevel.Identification);
        try { await channel.ConnectAsync(10000); }
        catch (Exception error) when (error is IOException or TimeoutException or UnauthorizedAccessException) { return; }

        using var output = new StreamWriter(channel, leaveOpen: true) { AutoFlush = true };
        Process? engine = null;
        string? config = null;
        var hasConsole = false;
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            if (!new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator))
                throw new InvalidOperationException("Sistem genelinde bağlantı Windows yönetici onayı gerektirir.");

            using var startupTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var options = await ConnectionOptions.ReceiveAsync(channel, startupTimeout.Token);
            if (options.CompatibilityMode != (proxyPort == 0))
                throw new InvalidOperationException("Sistem geneli bağlantı ayarları geçersiz.");

            if (!AllocConsole())
                throw new InvalidOperationException("Windows ağ motoru için bağımsız işlem açılamadı.");
            hasConsole = true;
            var console = GetConsoleWindow();
            if (console != IntPtr.Zero)
                ShowWindow(console, 0);
            Console.CancelKeyPress += IgnoreInterrupt;

            var binary = InstallEngine();
            config = Path.Combine(Path.GetDirectoryName(binary)!, $"{id}.json");
            using (var source = Payload("windows-tun.json"))
            using (var file = new FileStream(config, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                var definition = JsonNode.Parse(source)!.AsObject();
                TunnelConfiguration.Apply(definition, proxyPort, options);
                await System.Text.Json.JsonSerializer.SerializeAsync(file, definition);
            }

            var start = new ProcessStartInfo(binary)
            {
                UseShellExecute = false,
                CreateNoWindow = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                WorkingDirectory = Path.GetDirectoryName(binary)
            };
            foreach (var argument in new[] { "run", "--disable-color", "-c", config })
                start.ArgumentList.Add(argument);

            var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            engine = Process.Start(start) ?? throw new InvalidOperationException("Windows ağ motoru başlatılamadı.");
            engine.EnableRaisingEvents = true;
            engine.Exited += (_, _) => ready.TrySetException(new InvalidOperationException("Windows sanal ağ bağdaştırıcısı açılamadı."));
            engine.OutputDataReceived += (_, line) => CheckReady(line.Data, ready);
            engine.ErrorDataReceived += (_, line) => CheckReady(line.Data, ready);
            engine.BeginOutputReadLine();
            engine.BeginErrorReadLine();

            Task<int> requestStop = channel.ReadAsync(new byte[1]).AsTask();
            var startup = ready.Task.WaitAsync(TimeSpan.FromSeconds(15));
            if (await Task.WhenAny(startup, requestStop) == requestStop)
                return;
            await startup;
            await output.WriteLineAsync("ready");
            await Task.WhenAny(requestStop, engine.WaitForExitAsync());
        }
        catch (Exception error)
        {
            try
            {
                var message = error is InvalidOperationException ? error.Message : "Windows sanal ağ bağdaştırıcısı açılamadı.";
                await output.WriteLineAsync($"error:{message}");
            }
            catch (IOException) { }
        }
        finally
        {
            if (engine is not null)
            {
                try { await EndEngineAsync(engine); }
                finally { engine.Dispose(); }
            }
            if (config is not null)
            {
                try { File.Delete(config); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            if (hasConsole)
            {
                Console.CancelKeyPress -= IgnoreInterrupt;
                FreeConsole();
            }
        }
    }

    private static void CheckReady(string? line, TaskCompletionSource ready)
    {
        if (line?.Contains("sing-box started", StringComparison.OrdinalIgnoreCase) == true)
            ready.TrySetResult();
    }

    private static async Task EndEngineAsync(Process engine)
    {
        if (engine.HasExited)
            return;
        _ = GenerateConsoleCtrlEvent(CtrlC, 0);
        try { await engine.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(7)); }
        catch (TimeoutException)
        {
            if (!engine.HasExited)
                engine.Kill();
            await engine.WaitForExitAsync();
        }
    }

    private static string InstallEngine()
    {
        using var source = Payload("sing-box.exe");
        var expected = Convert.ToHexString(SHA256.HashData(source));
        source.Position = 0;

        // The elevated process never runs software from a user-writable data directory.
        var root = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var product = ProtectedDirectory(Path.Combine(root, "CODEGA VPN"));
        var cache = ProtectedDirectory(Path.Combine(product, "Network"));
        var directory = ProtectedDirectory(Path.Combine(cache, expected));
        var executable = Path.Combine(directory, "sing-box.exe");
        if (File.Exists(executable))
        {
            using var existing = new FileStream(executable, FileMode.Open, FileAccess.Read, FileShare.Read);
            if ((File.GetAttributes(executable) & FileAttributes.ReparsePoint) != 0 ||
                Convert.ToHexString(SHA256.HashData(existing)) != expected)
                throw new InvalidOperationException("Kurulu Windows ağ motoru paketle eşleşmiyor.");
            return executable;
        }

        var pending = Path.Combine(directory, $"{Guid.NewGuid():N}.tmp");
        try
        {
            using (var output = new FileStream(pending, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                source.CopyTo(output);
            File.Move(pending, executable);
        }
        finally { File.Delete(pending); }
        return executable;
    }

    private static string ProtectedDirectory(string path)
    {
        Directory.CreateDirectory(path);
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidOperationException("Windows ağ motoru klasörü güvenli biçimde açılamadı.");
        return path;
    }

    private static Stream Payload(string name) => typeof(TunnelWorker).Assembly
        .GetManifestResourceStream($"CodegaVpn.{name}")
        ?? throw new InvalidOperationException("Windows ağ bileşeni bu pakette bulunamadı.");

    private static void IgnoreInterrupt(object? sender, ConsoleCancelEventArgs e) => e.Cancel = true;

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AllocConsole();

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool FreeConsole();

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetConsoleWindow();

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GenerateConsoleCtrlEvent(uint controlEvent, uint processGroupId);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShowWindow(IntPtr hwnd, int command);
}
