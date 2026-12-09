using System.ComponentModel;
using System.Diagnostics;
using System.IO;

namespace CodegaVpn;

internal static class UpdateShutdown
{
    internal static string EventName(int processId) => $@"Local\CODEGA-VPN-UpdateExit-{processId}";

    public static async Task<int> CloseInstalledCopyAsync(string target)
    {
        try
        {
            var helper = Environment.ProcessPath;
            if (helper is null || !Path.GetFileName(helper).Equals("CODEGA-VPN.pending.exe", StringComparison.OrdinalIgnoreCase) ||
                !Path.GetFullPath(target).Equals(Path.Combine(Path.GetDirectoryName(helper)!, "CODEGA-VPN.exe"),
                    StringComparison.OrdinalIgnoreCase))
                return 5;

            using var self = Process.GetCurrentProcess();
            var processes = Process.GetProcessesByName("CODEGA-VPN");
            var found = false;
            try
            {
                foreach (var process in processes)
                {
                    if (!Matches(process, target, self.SessionId))
                        continue;
                    found = true;
                    try { await RequestExitAsync(process); }
                    catch (InvalidOperationException) when (process.HasExited) { }
                }
            }
            finally
            {
                foreach (var process in processes)
                    process.Dispose();
            }

            return found ? 10 : 0;
        }
        catch (Exception error) when (error is Win32Exception or IOException or InvalidOperationException or TimeoutException or ArgumentException)
        {
            return 5;
        }
    }

    private static bool Matches(Process process, string target, int sessionId)
    {
        try
        {
            return process.SessionId == sessionId &&
                string.Equals(process.MainModule?.FileName, target, StringComparison.OrdinalIgnoreCase) &&
                !process.HasExited;
        }
        catch (Exception error) when (error is Win32Exception or InvalidOperationException)
        {
            return false;
        }
    }

    private static async Task RequestExitAsync(Process process)
    {
        if (EventWaitHandle.TryOpenExisting(EventName(process.Id), out var request))
        {
            using (request)
                request.Set();
        }
        else
            process.CloseMainWindow();

        try { await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(14)); }
        catch (TimeoutException)
        {
            if (!process.HasExited)
            {
                try { process.Kill(); }
                catch (InvalidOperationException) when (process.HasExited) { }
            }
            await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(4));
        }
    }
}
