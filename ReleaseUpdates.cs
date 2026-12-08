using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;

namespace CodegaVpn;

internal sealed record AvailableUpdate(Version Version, Uri ReleasePage);

internal sealed class ReleaseUpdates(HttpClient client)
{
    private static readonly Uri LatestRelease = new("https://api.github.com/repos/codegatr/codegavpn/releases/latest");

    private static readonly Version CurrentVersion =
        Assembly.GetExecutingAssembly().GetName().Version ?? new Version();

    public async Task<AvailableUpdate?> CheckAsync(CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, LatestRelease);
        request.Headers.UserAgent.ParseAdd($"CODEGA-VPN/{CurrentVersion.ToString(3)}");
        request.Headers.Accept.ParseAdd("application/vnd.github+json");
        using var response = await client.SendAsync(request, cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound)
            return null;

        response.EnsureSuccessStatusCode();
        await using var body = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var document = await JsonDocument.ParseAsync(body, cancellationToken: cancellationToken);
        var release = document.RootElement;
        if (release.GetProperty("draft").GetBoolean() || release.GetProperty("prerelease").GetBoolean())
            return null;

        var tag = release.GetProperty("tag_name").GetString();
        if (tag is null || !tag.StartsWith('v') || !Version.TryParse(tag[1..], out var version) ||
            version.Build < 0 || version.Revision >= 0 || tag != $"v{version}" ||
            version <= new Version(CurrentVersion.Major, CurrentVersion.Minor, CurrentVersion.Build))
            return null;

        var package = $"CODEGA-VPN-{version}-win-x64.zip";
        if (!release.GetProperty("assets").EnumerateArray().Any(asset =>
            asset.GetProperty("name").GetString() == package &&
            asset.GetProperty("state").GetString() == "uploaded"))
            return null;

        return new AvailableUpdate(version, new Uri($"https://github.com/codegatr/codegavpn/releases/tag/{tag}"));
    }
}
