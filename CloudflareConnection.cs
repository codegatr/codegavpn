using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text.Json;

namespace CodegaVpn;

internal static class CloudflareConnection
{
    public static async Task<bool> IsConnectedAsync()
    {
        var cli = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            "Cloudflare", "Cloudflare WARP", "warp-cli.exe");
        if (!File.Exists(cli))
            return false;

        try
        {
            var start = new ProcessStartInfo(cli)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true
            };
            start.ArgumentList.Add("--json");
            start.ArgumentList.Add("status");
            using var process = Process.Start(start);
            if (process is null)
                return false;

            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            var output = await process.StandardOutput.ReadToEndAsync(timeout.Token);
            await process.WaitForExitAsync(timeout.Token);
            return process.ExitCode == 0 && IsActiveStatus(output);
        }
        catch (Exception error) when (error is Win32Exception or IOException or OperationCanceledException or InvalidOperationException)
        {
            return false;
        }
    }

    internal static bool IsActiveStatus(string output)
    {
        try
        {
            using var document = JsonDocument.Parse(output);
            return document.RootElement.ValueKind == JsonValueKind.Object &&
                document.RootElement.TryGetProperty("status", out var status) &&
                status.ValueKind == JsonValueKind.String &&
                status.GetString() is "Connected" or "Connecting";
        }
        catch (JsonException) { return false; }
    }
}
