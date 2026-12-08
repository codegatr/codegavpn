using System.Runtime.InteropServices;
using System.Text;

namespace CodegaVpn;

internal static class RasConnection
{
    private const uint BufferTooSmall = 603;

    public static bool Connect(VpnProfile profile, IntPtr owner)
    {
        var dialog = new DialDialog { Size = (uint)Marshal.SizeOf<DialDialog>(), Owner = owner };
        var connected = RasDialDlg(profile.Phonebook, profile.Name, null, ref dialog);
        if (!connected && dialog.Error != 0 && dialog.Error != 1223)
            throw RasError(dialog.Error);
        return connected;
    }

    public static async Task DisconnectAsync(VpnProfile profile)
    {
        foreach (var connection in ActiveConnections().Where(connection => Matches(connection, profile)))
        {
            var result = RasHangUp(connection.Handle);
            if (result != 0 && result != 6)
                throw RasError(result);
        }

        for (var attempt = 0; attempt < 30; attempt++)
        {
            if (!ActiveConnections().Any(connection => Matches(connection, profile)))
                return;
            await Task.Delay(200);
        }
        throw new TimeoutException("Windows bağlantıyı kapatmaya devam ediyor.");
    }

    private static bool Matches(Connection connection, VpnProfile profile) =>
        profile.Guid != Guid.Empty && connection.EntryGuid != Guid.Empty
            ? connection.EntryGuid == profile.Guid
            : string.Equals(connection.Entry, profile.Name, StringComparison.OrdinalIgnoreCase)
              && string.Equals(connection.Phonebook, profile.Phonebook, StringComparison.OrdinalIgnoreCase);

    private static Connection[] ActiveConnections()
    {
        var size = Marshal.SizeOf<Connection>();
        uint bytes = (uint)size;
        for (var attempt = 0; attempt < 3; attempt++)
        {
            var buffer = Marshal.AllocHGlobal(checked((int)bytes));
            try
            {
                Marshal.WriteInt32(buffer, size);
                var result = RasEnumConnections(buffer, ref bytes, out var count);
                if (result == BufferTooSmall)
                    continue;
                if (result != 0)
                    throw RasError(result);

                var connections = new Connection[count];
                for (var index = 0; index < connections.Length; index++)
                    connections[index] = Marshal.PtrToStructure<Connection>(buffer + index * size);
                return connections;
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
        throw new InvalidOperationException("Etkin VPN bağlantıları okunamadı.");
    }

    private static InvalidOperationException RasError(uint code)
    {
        var message = new StringBuilder(512);
        var detail = RasGetErrorString(code, message, (uint)message.Capacity) == 0
            ? message.ToString()
            : "Windows VPN işlemi başarısız oldu.";
        return new InvalidOperationException($"{detail} ({code})");
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct DialDialog
    {
        public uint Size;
        public IntPtr Owner;
        public uint Flags;
        public int X;
        public int Y;
        public uint SubEntry;
        public uint Error;
        public UIntPtr Reserved;
        public UIntPtr Reserved2;
    }

    // The Windows SDK packs RAS structs on four-byte boundaries on x64.
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 4)]
    private struct Connection
    {
        public uint Size;
        public IntPtr Handle;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 257)] public string Entry;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 17)] public string DeviceType;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 129)] public string DeviceName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Phonebook;
        public uint SubEntry;
        public Guid EntryGuid;
        public uint Flags;
        public uint LuidLow;
        public int LuidHigh;
        public Guid CorrelationId;
    }

    [DllImport("rasdlg.dll", EntryPoint = "RasDialDlgW", CharSet = CharSet.Unicode, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RasDialDlg(string phonebook, string entry, string? phoneNumber, ref DialDialog dialog);

    [DllImport("rasapi32.dll", EntryPoint = "RasEnumConnectionsW", ExactSpelling = true)]
    private static extern uint RasEnumConnections(IntPtr connections, ref uint bytes, out uint count);

    [DllImport("rasapi32.dll", EntryPoint = "RasHangUpW", ExactSpelling = true)]
    private static extern uint RasHangUp(IntPtr connection);

    [DllImport("rasapi32.dll", EntryPoint = "RasGetErrorStringW", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint RasGetErrorString(uint code, StringBuilder message, uint capacity);
}
