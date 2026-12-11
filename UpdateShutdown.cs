using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace CodegaVpn;

internal static class UpdateShutdown
{
    internal static string EventName(int processId) => $@"Local\CODEGA-VPN-UpdateExit-{processId}";

    public static async Task<int> CloseInstalledCopyAsync(string target)
    {
        try
        {
            var helper = Environment.ProcessPath;
            target = Path.GetFullPath(target);
            if (helper is null || !Path.GetFileName(helper).Equals("CODEGA-VPN.pending.exe", StringComparison.OrdinalIgnoreCase) ||
                !Path.GetFileName(target).Equals("CODEGA-VPN.exe", StringComparison.OrdinalIgnoreCase))
                return 5;

            var directory = GetLongPath(Path.GetDirectoryName(helper)!);
            if (!GetLongPath(Path.GetDirectoryName(target)!).Equals(directory, StringComparison.OrdinalIgnoreCase))
                return 5;
            target = Path.Combine(directory, "CODEGA-VPN.exe");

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
                process.MainModule?.FileName is { } path &&
                string.Equals(GetLongPath(path), target, StringComparison.OrdinalIgnoreCase) &&
                !process.HasExited;
        }
        catch (Exception error) when (error is Win32Exception or InvalidOperationException)
        {
            return false;
        }
    }

    private static string GetLongPath(string path)
    {
        var buffer = new StringBuilder(260);
        var length = GetLongPathName(path, buffer, (uint)buffer.Capacity);
        if (length >= buffer.Capacity)
        {
            buffer.EnsureCapacity(checked((int)length));
            length = GetLongPathName(path, buffer, (uint)buffer.Capacity);
        }
        if (length == 0 || length >= buffer.Capacity)
            throw new Win32Exception(Marshal.GetLastWin32Error());
        return buffer.ToString();
    }

    [DllImport("kernel32.dll", EntryPoint = "GetLongPathNameW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint GetLongPathName(string shortPath, StringBuilder longPath, uint bufferLength);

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
