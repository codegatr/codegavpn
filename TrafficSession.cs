using System.Globalization;
using System.Net;
using System.Net.NetworkInformation;

namespace CodegaVpn;

internal readonly record struct TrafficBytes(ulong Download, ulong Upload)
{
    public ulong Total => Download + Upload;

    public static string Format(ulong bytes)
    {
        ReadOnlySpan<string> units = ["B", "KiB", "MiB", "GiB", "TiB", "PiB", "EiB"];
        var value = (decimal)bytes;
        var unit = 0;
        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }
        return value.ToString(unit == 0 ? "N0" : "N2", CultureInfo.CurrentCulture) + " " + units[unit];
    }

    public static string Exact(ulong bytes) => $"{bytes:N0} bayt";
}

internal readonly record struct TrafficSample(string Source, TrafficBytes Bytes);

internal sealed class TrafficSession(TrafficSample? baseline)
{
    private TrafficSample? previous = baseline;
    public TrafficBytes Total { get; private set; }
    public bool HasSample { get; private set; }

    public void Observe(TrafficSample sample)
    {
        var before = previous is { } last && last.Source == sample.Source ? last.Bytes : default;
        var now = sample.Bytes;
        static ulong Change(ulong current, ulong previous) => current >= previous ? current - previous : current;

        Total = new TrafficBytes(
            Total.Download + Change(now.Download, before.Download),
            Total.Upload + Change(now.Upload, before.Upload));
        previous = sample;
        HasSample = true;
    }
}

internal static class WindowsTunnelTraffic
{
    private static readonly IPAddress TunnelAddress = IPAddress.Parse("198.18.193.1");

    public static TrafficSample? Read()
    {
        try
        {
            var adapter = NetworkInterface.GetAllNetworkInterfaces().FirstOrDefault(candidate =>
                candidate.Name.Equals("CODEGA VPN", StringComparison.OrdinalIgnoreCase) &&
                candidate.GetIPProperties().UnicastAddresses.Any(address => address.Address.Equals(TunnelAddress)));
            if (adapter is null)
                return null;

            var statistics = adapter.GetIPStatistics();
            return new TrafficSample(adapter.Id,
                new TrafficBytes(unchecked((ulong)statistics.BytesReceived), unchecked((ulong)statistics.BytesSent)));
        }
        catch (NetworkInformationException)
        {
            return null;
        }
    }
}
