using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;

namespace CodegaVpn;

internal sealed class NetworkTunnel : IDisposable
{
    private NamedPipeServerStream? pipe;
    private Task? completion;

    public bool IsRunning => completion is { IsCompleted: false };

    public async Task StartAsync(int proxyPort, ConnectionOptions options)
    {
        if (IsRunning)
            return;

        var id = Guid.NewGuid().ToString("N");
        var connection = new NamedPipeServerStream(PipeName(id), PipeDirection.InOut, 1,
            PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        pipe = connection;
        Process? launcher = null;
        try
        {
            if (Environment.ProcessPath is not { } executable)
                throw new InvalidOperationException("CODEGA VPN uygulama yolu bulunamadı.");

            var start = new ProcessStartInfo(executable) { UseShellExecute = true, Verb = "runas" };
            start.ArgumentList.Add("--network-worker");
            start.ArgumentList.Add(id);
            start.ArgumentList.Add((options.CompatibilityMode ? 0 : proxyPort).ToString(System.Globalization.CultureInfo.InvariantCulture));
            try { launcher = await Task.Run(() => Process.Start(start)); }
            catch (Win32Exception error) when (error.NativeErrorCode == 1223)
            {
                throw new InvalidOperationException("Windows yönetici onayı verilmedi.");
            }

            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            await connection.WaitForConnectionAsync(timeout.Token);
            await options.SendAsync(connection, timeout.Token);
            var messages = new StreamReader(connection);
            var status = await messages.ReadLineAsync(timeout.Token);
            if (status != "ready")
            {
                messages.Dispose();
                throw new InvalidOperationException(status?.StartsWith("error:", StringComparison.Ordinal) == true
                    ? status[6..] : "Windows ağ bağdaştırıcısı başlatılamadı.");
            }
            completion = WaitForStopAsync(messages);
        }
        catch (OperationCanceledException)
        {
            Dispose();
            throw new TimeoutException("Sistem genelinde bağlantı zamanında hazır olmadı.");
        }
        catch
        {
            Dispose();
            throw;
        }
        finally { launcher?.Dispose(); }
    }

    private static async Task WaitForStopAsync(StreamReader messages)
    {
        using (messages)
        {
            try { await messages.ReadToEndAsync().ConfigureAwait(false); }
            catch (IOException) { }
            catch (ObjectDisposedException) { }
        }
    }

    internal static string PipeName(string id) => $"CodegaVpn-Network-{id}";

    public async Task StopAsync()
    {
        var active = pipe;
        var stopped = completion;
        try
        {
            if (active is { IsConnected: true } && stopped is not null)
            {
                await active.WriteAsync(new byte[] { 1 });
                await stopped.WaitAsync(TimeSpan.FromSeconds(12));
            }
        }
        finally { Dispose(); }
    }

    public void Dispose()
    {
        pipe?.Dispose();
        pipe = null;
        completion = null;
    }
}
