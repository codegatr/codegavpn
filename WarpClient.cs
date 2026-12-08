using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text.Json;

namespace CodegaVpn;

internal enum WarpState
{
    NotInstalled, SetupRequired, Managed, Disconnected, DnsOnly, Connecting, Connected, Unavailable
}

internal static class WarpClient
{
    private static readonly string DirectoryPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Cloudflare", "Cloudflare WARP");
    private static readonly string CliPath = Path.Combine(DirectoryPath, "warp-cli.exe");
    private static readonly string AppPath = Path.Combine(DirectoryPath, "Cloudflare WARP.exe");
    public const string SetupPage = "https://developers.cloudflare.com/warp-client/get-started/windows/";

    public static async Task<WarpState> ReadAsync()
    {
        if (!File.Exists(CliPath))
            return WarpState.NotInstalled;

        var registration = await RunAsync("--json", "registration", "show");
        if (registration.ExitCode != 0)
        {
            var output = registration.Output + registration.Error;
            return output.Contains("registration", StringComparison.OrdinalIgnoreCase)
                   || output.Contains("terms of service", StringComparison.OrdinalIgnoreCase)
                   || output.Contains("accept-tos", StringComparison.OrdinalIgnoreCase)
                ? WarpState.SetupRequired
                : WarpState.Unavailable;
        }

        using var identity = JsonDocument.Parse(registration.Output);
        var account = identity.RootElement;
        if (!account.TryGetProperty("managed", out var managed))
            return WarpState.Unavailable;
        if (managed.GetBoolean())
            return WarpState.Managed;

        var status = await ReadJsonAsync("status");
        using (status)
        {
            return status.RootElement.GetProperty("status").GetString() switch
            {
                "Connected" => await IsTunnelModeAsync() ? WarpState.Connected : WarpState.DnsOnly,
                "Connecting" => WarpState.Connecting,
                "Disconnected" => WarpState.Disconnected,
                _ => WarpState.Unavailable
            };
        }
    }

    public static async Task SetConnectedAsync(bool connect)
    {
        var state = await ReadAsync();
        if (state is not (WarpState.Disconnected or WarpState.DnsOnly or WarpState.Connected))
            throw new InvalidOperationException("WARP şu anda bağlantı komutunu kabul edemiyor.");

        if (connect && !await IsTunnelModeAsync())
            await RunCheckedAsync("mode", "warp+doh");
        await RunCheckedAsync(connect ? "connect" : "disconnect");
    }

    public static void OpenSetup(bool installed)
    {
        var destination = installed && File.Exists(AppPath) ? AppPath : SetupPage;
        Process.Start(new ProcessStartInfo(destination) { UseShellExecute = true })?.Dispose();
    }

    public static async Task<bool> VerifyTunnelAsync()
    {
        using var client = new HttpClient(new HttpClientHandler { UseProxy = false })
        {
            Timeout = TimeSpan.FromSeconds(8),
            MaxResponseContentBufferSize = 16 * 1024
        };
        try
        {
            var trace = await client.GetStringAsync("https://www.cloudflare.com/cdn-cgi/trace");
            return trace.Split('\n').Any(line => line.TrimEnd('\r') is "warp=on" or "warp=plus");
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException)
        {
            return false;
        }
    }

    private static async Task<bool> IsTunnelModeAsync()
    {
        using var document = await ReadJsonAsync("settings");
        var mode = document.RootElement.GetProperty("settings").GetProperty("operation_mode").GetString();
        return mode is "warp" or "warp+doh" or "warp+dot" or "tunnel_only";
    }

    private static async Task<JsonDocument> ReadJsonAsync(string command)
    {
        var result = await RunAsync("--json", command);
        EnsureSuccess(result);
        return JsonDocument.Parse(result.Output);
    }

    private static async Task RunCheckedAsync(params string[] arguments) =>
        EnsureSuccess(await RunAsync(arguments));

    private static void EnsureSuccess((int ExitCode, string Output, string Error) result)
    {
        if (result.ExitCode != 0)
            throw new InvalidOperationException("Cloudflare WARP komutu tamamlanamadı. WARP uygulamasını açıp durumunu kontrol edin.");
    }

    private static async Task<(int ExitCode, string Output, string Error)> RunAsync(params string[] arguments)
    {
        var start = new ProcessStartInfo(CliPath)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        foreach (var argument in arguments)
            start.ArgumentList.Add(argument);

        using var process = Process.Start(start) ?? throw new InvalidOperationException("Cloudflare WARP başlatılamadı.");
        process.StandardInput.Close();
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        try
        {
            await process.WaitForExitAsync(timeout.Token);
        }
        catch (OperationCanceledException)
        {
            if (!process.HasExited)
                process.Kill();
            throw new TimeoutException("Cloudflare WARP zamanında yanıt vermedi.");
        }
        return (process.ExitCode, await output, await error);
    }
}
