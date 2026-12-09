using System.Net;
using System.Net.Http;
using System.Text.Json;

namespace CodegaVpn;

internal sealed record AvailableUpdate(ReleaseVersion Version, Uri ReleasePage);

internal sealed class ReleaseUpdates(HttpClient client, ReleaseVersion? installed = null)
{
    private const string ReleasesApi = "https://api.github.com/repos/codegatr/codegavpn/releases";
    private readonly ReleaseVersion current = installed ?? ReleaseVersion.Current;

    public async Task<AvailableUpdate?> CheckAsync(CancellationToken cancellationToken)
    {
        var feed = current.IsPreview ? ReleasesApi + "?per_page=30" : ReleasesApi + "/latest";
        using var request = new HttpRequestMessage(HttpMethod.Get, feed);
        request.Headers.UserAgent.ParseAdd($"CODEGA-VPN/{current}");
        request.Headers.Accept.ParseAdd("application/vnd.github+json");
        using var response = await client.SendAsync(request, cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound)
            return null;
        response.EnsureSuccessStatusCode();

        await using var body = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var document = await JsonDocument.ParseAsync(body, cancellationToken: cancellationToken);
        var root = document.RootElement;
        if (!current.IsPreview)
            return ReadUpdate(root);

        AvailableUpdate? latest = null;
        foreach (var release in root.EnumerateArray())
        {
            var candidate = ReadUpdate(release);
            if (candidate is not null && (latest is null || candidate.Version.CompareTo(latest.Version) > 0))
                latest = candidate;
        }
        return latest;
    }

    private AvailableUpdate? ReadUpdate(JsonElement release)
    {
        if (release.GetProperty("draft").GetBoolean())
            return null;

        var tag = release.GetProperty("tag_name").GetString();
        if (tag is null || !tag.StartsWith('v') || ReleaseVersion.Parse(tag[1..]) is not { } version ||
            release.GetProperty("prerelease").GetBoolean() != version.IsPreview ||
            (version.IsPreview && !current.IsPreview) || version.CompareTo(current) <= 0)
            return null;

        var portable = $"CODEGA-VPN-{version}-win-x64.zip";
        var installer = $"CODEGA-VPN-{version}-Setup-win-x64.exe";
        if (!release.GetProperty("assets").EnumerateArray().Any(asset =>
                asset.GetProperty("state").GetString() == "uploaded" &&
                asset.GetProperty("name").GetString() is { } name &&
                (name == portable || name == installer)))
            return null;

        return new AvailableUpdate(version, new Uri($"https://github.com/codegatr/codegavpn/releases/tag/{tag}"));
    }
}
