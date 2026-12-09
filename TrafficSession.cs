using System.Diagnostics;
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
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private TrafficSample? previous = baseline;
    private TimeSpan? previousTime = baseline is null ? null : TimeSpan.Zero;

    public TrafficBytes Total { get; private set; }
    public TrafficBytes? PerSecond { get; private set; }
    public bool HasSample { get; private set; }
    public TimeSpan Duration => clock.Elapsed;

    public void Stop() => clock.Stop();

    public void Observe(TrafficSample? sample) => Observe(sample, clock.Elapsed);

    internal void Observe(TrafficSample? sample, TimeSpan observedAt)
    {
        if (sample is not { } current)
        {
            PerSecond = null;
            return;
        }

        var sameSource = previous is { } last && last.Source == current.Source;
        var before = sameSource ? previous!.Value.Bytes : default;
        var now = current.Bytes;
        static ulong Change(ulong current, ulong previous) => current >= previous ? current - previous : current;

        var delta = new TrafficBytes(Change(now.Download, before.Download), Change(now.Upload, before.Upload));
        Total = new TrafficBytes(Total.Download + delta.Download, Total.Upload + delta.Upload);
        var elapsed = observedAt - previousTime.GetValueOrDefault();
        PerSecond = sameSource && previousTime is not null && elapsed >= TimeSpan.FromMilliseconds(500) &&
            now.Download >= before.Download && now.Upload >= before.Upload
            ? new TrafficBytes((ulong)Math.Min(ulong.MaxValue, delta.Download / (decimal)elapsed.TotalSeconds),
                               (ulong)Math.Min(ulong.MaxValue, delta.Upload / (decimal)elapsed.TotalSeconds))
            : null;
        previous = current;
        previousTime = observedAt;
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
