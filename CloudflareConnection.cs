using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text.Json;

namespace CodegaVpn;

internal enum WarpState { Missing, Unknown, Disconnected, Connecting, Connected }

internal static class CloudflareConnection
{
    private static string Cli => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
        "Cloudflare", "Cloudflare WARP", "warp-cli.exe");
    internal static readonly Uri DownloadPage = new("https://developers.cloudflare.com/warp-client/get-started/windows/");

    public static async Task<WarpState> GetStatusAsync()
    {
        if (!File.Exists(Cli))
            return WarpState.Missing;

        try
        {
            return ParseStatus(await RunAsync("status"));
        }
        catch (Exception error) when (error is Win32Exception or IOException or OperationCanceledException or InvalidOperationException)
        {
            return WarpState.Unknown;
        }
    }

    public static Task SetConnectedAsync(bool connected) => RunAsync(connected ? "connect" : "disconnect");

    private static async Task<string> RunAsync(string command)
    {
        var start = new ProcessStartInfo(Cli)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        start.ArgumentList.Add("--json");
        start.ArgumentList.Add(command);
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Cloudflare WARP başlatılamadı.");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var output = process.StandardOutput.ReadToEndAsync(timeout.Token);
        var error = process.StandardError.ReadToEndAsync(timeout.Token);
        await Task.WhenAll(output, error, process.WaitForExitAsync(timeout.Token));
        if (process.ExitCode != 0)
            throw new InvalidOperationException("Cloudflare WARP komutu tamamlanamadı. Resmi istemcinin ayarlarını kontrol edin.");
        return await output;
    }

    internal static bool IsActiveStatus(string output) => ParseStatus(output) is WarpState.Connected or WarpState.Connecting;

    internal static WarpState ParseStatus(string output)
    {
        try
        {
            using var document = JsonDocument.Parse(output);
            if (document.RootElement.ValueKind != JsonValueKind.Object ||
                !document.RootElement.TryGetProperty("status", out var status) || status.ValueKind != JsonValueKind.String)
                return WarpState.Unknown;
            return status.GetString() switch
            {
                "Connected" => WarpState.Connected,
                "Connecting" => WarpState.Connecting,
                "Disconnected" => WarpState.Disconnected,
                _ => WarpState.Unknown
            };
        }
        catch (JsonException) { return WarpState.Unknown; }
    }
}
