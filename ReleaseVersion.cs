using System.Globalization;
using System.Reflection;

namespace CodegaVpn;

internal sealed record ReleaseVersion(Version Core, int? Preview = null) : IComparable<ReleaseVersion>
{
    public static ReleaseVersion Current { get; } = ReadCurrent();
    public bool IsPreview => Preview.HasValue;

    private static ReleaseVersion ReadCurrent()
    {
        var assembly = typeof(ReleaseVersion).Assembly;
        var label = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0];
        if (Parse(label) is { } declared)
            return declared;

        var assemblyVersion = assembly.GetName().Version ?? new Version(0, 0, 0);
        return new ReleaseVersion(new Version(assemblyVersion.Major, assemblyVersion.Minor, Math.Max(0, assemblyVersion.Build)));
    }

    public static ReleaseVersion? Parse(string? label)
    {
        if (string.IsNullOrEmpty(label))
            return null;

        var pieces = label.Split('-', 2);
        if (!Version.TryParse(pieces[0], out var core) || core.Build < 0 || core.Revision >= 0 ||
            pieces[0] != core.ToString(3))
            return null;
        if (pieces.Length == 1)
            return new ReleaseVersion(core);

        const string prefix = "preview.";
        if (!pieces[1].StartsWith(prefix, StringComparison.Ordinal) ||
            !int.TryParse(pieces[1].AsSpan(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var preview) ||
            preview < 1 || pieces[1] != prefix + preview.ToString(CultureInfo.InvariantCulture))
            return null;
        return new ReleaseVersion(core, preview);
    }

    public int CompareTo(ReleaseVersion? other)
    {
        if (other is null)
            return 1;
        var coreOrder = Core.CompareTo(other.Core);
        if (coreOrder != 0)
            return coreOrder;

        // The final release wins over every preview of the same version.
        if (IsPreview != other.IsPreview)
            return IsPreview ? -1 : 1;
        return Nullable.Compare(Preview, other.Preview);
    }

    public override string ToString() => Preview is { } preview
        ? $"{Core.ToString(3)}-preview.{preview.ToString(CultureInfo.InvariantCulture)}"
        : Core.ToString(3);
}
