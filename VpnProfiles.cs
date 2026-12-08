using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;

namespace CodegaVpn;

internal sealed record VpnProfile(string Name, Guid Guid, string Server, string Protocol, string Status, bool Shared)
{
    public bool Connected => Status == "Connected";
    public string Phonebook => Path.Combine(
        Environment.GetFolderPath(Shared ? Environment.SpecialFolder.CommonApplicationData : Environment.SpecialFolder.ApplicationData),
        "Microsoft", "Network", "Connections", "Pbk", "rasphone.pbk");
}

internal static class VpnProfiles
{
    public static async Task<VpnProfile[]> ReadAsync()
    {
        var json = await RunAsync("""
            $profiles = @(
                Get-VpnConnection
                Get-VpnConnection -AllUserConnection
            )
            $rows = @($profiles | ForEach-Object {
                @{ Name = $_.Name; Guid = ([guid]$_.Guid).ToString('D'); Server = [string]$_.ServerAddress
                   Protocol = [string]$_.TunnelType; Status = [string]$_.ConnectionStatus
                   Shared = [bool]$_.AllUserConnection }
            })
            ConvertTo-Json -InputObject $rows -Compress
            """);
        return JsonSerializer.Deserialize<VpnProfile[]>(json) ?? [];
    }

    public static Task<string> AddAsync(string name, string server, bool splitTunnel)
    {
        var data = Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(new { name, server, splitTunnel }));
        return RunAsync($$"""
            $data = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String('{{data}}')) | ConvertFrom-Json
            Add-VpnConnection -Name $data.name -ServerAddress $data.server -TunnelType Ikev2 -EncryptionLevel Required -AuthenticationMethod Eap -SplitTunneling:([bool]$data.splitTunnel) | Out-Null
            """);
    }

    private static async Task<string> RunAsync(string script)
    {
        var command = """
            $ErrorActionPreference = 'Stop'
            $ProgressPreference = 'SilentlyContinue'
            $WarningPreference = 'SilentlyContinue'
            [Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false)
            try {
            """ + Environment.NewLine + script + Environment.NewLine + """
            } catch {
                [Console]::Error.WriteLine($_.Exception.Message)
                exit 1
            }
            """;
        var start = new ProcessStartInfo
        {
            FileName = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe"),
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var arg in new[] { "-NoLogo", "-NoProfile", "-NonInteractive", "-EncodedCommand", Convert.ToBase64String(Encoding.Unicode.GetBytes(command)) })
            start.ArgumentList.Add(arg);

        using var process = Process.Start(start) ?? throw new InvalidOperationException("Windows VPN yönetimi başlatılamadı.");
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        try
        {
            await process.WaitForExitAsync(timeout.Token);
        }
        catch (OperationCanceledException)
        {
            if (!process.HasExited)
                process.Kill(entireProcessTree: true);
            throw new TimeoutException("Windows VPN yönetimi zamanında yanıt vermedi.");
        }

        if (process.ExitCode != 0)
            throw new InvalidOperationException((await error).Trim());
        return (await output).Trim();
    }
}
