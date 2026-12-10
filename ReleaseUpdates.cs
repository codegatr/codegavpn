using System.IO;
using System.Net.Http;
using System.Text.Json;

namespace CodegaVpn;

internal sealed record AvailableUpdate(ReleaseVersion Version, Uri ReleasePage, UpdateAsset? Installer);

internal sealed class ReleaseUpdates(HttpClient client, ReleaseVersion? installed = null)
{
    private const string ReleasesApi = "https://api.github.com/repos/codegatr/codegavpn/releases";
    internal static readonly Uri StableFeed = new(ReleasesApi + "/latest");
    internal static readonly Uri PublicReleasePage = new("https://github.com/codegatr/codegavpn/releases/latest");
    private readonly ReleaseVersion current = installed ?? ReleaseVersion.Current;

    public async Task<AvailableUpdate?> CheckAsync(CancellationToken cancellationToken)
    {
        if (!current.IsPreview)
        {
            var mirror = await CheckMirrorAsync(cancellationToken);
            if (mirror is not null)
                return mirror;
        }

        var feed = current.IsPreview ? new Uri(ReleasesApi + "?per_page=30") : StableFeed;
        using var request = new HttpRequestMessage(HttpMethod.Get, feed);
        request.Headers.CacheControl = new System.Net.Http.Headers.CacheControlHeaderValue { NoCache = true };
        request.Headers.UserAgent.ParseAdd($"CODEGA-VPN/{current}");
        request.Headers.Accept.ParseAdd("application/vnd.github+json");
        using var response = await client.SendAsync(request, cancellationToken);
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

    private async Task<AvailableUpdate?> CheckMirrorAsync(CancellationToken cancellationToken)
    {
        try
        {
            var manifest = await SignedUpdateManifest.FetchAsync(client, cancellationToken);
            if (manifest.Version.CompareTo(current) > 0)
                return new AvailableUpdate(manifest.Version, SignedUpdateManifest.Mirror, manifest.ToAsset());
        }
        catch (Exception error) when (!cancellationToken.IsCancellationRequested &&
                                      error is HttpRequestException or OperationCanceledException or InvalidDataException or IOException)
        {
            // If the CODEGA mirror is unavailable, the public release feed can still provide updates.
        }
        return null;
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
        var assets = release.GetProperty("assets").EnumerateArray()
            .Where(asset => asset.GetProperty("state").GetString() == "uploaded").ToArray();
        if (!assets.Any(asset => asset.GetProperty("name").GetString() is { } name &&
                                 (name == portable || name == installer)))
            return null;

        var page = new Uri($"https://github.com/codegatr/codegavpn/releases/tag/{tag}");
        var download = GitHubInstaller(version);
        var setup = assets.FirstOrDefault(asset => asset.GetProperty("name").GetString() == installer);
        return new AvailableUpdate(version, page, ReadInstaller(setup, download));
    }

    internal static Uri GitHubInstaller(ReleaseVersion version) => new(
        $"https://github.com/codegatr/codegavpn/releases/download/v{version}/CODEGA-VPN-{version}-Setup-win-x64.exe");

    private static UpdateAsset? ReadInstaller(JsonElement asset, Uri expected)
    {
        if (asset.ValueKind != JsonValueKind.Object ||
            !asset.TryGetProperty("browser_download_url", out var url) || url.GetString() != expected.AbsoluteUri ||
            !asset.TryGetProperty("size", out var declaredSize) || !declaredSize.TryGetInt64(out var size) ||
            size is < 1 or > UpdateInstaller.MaximumBytes ||
            !asset.TryGetProperty("digest", out var value) || value.GetString() is not { } digest ||
            digest.Length != 71 || !digest.StartsWith("sha256:", StringComparison.Ordinal) ||
            !digest[7..].All(Uri.IsHexDigit))
            return null;

        return new UpdateAsset(expected, size, Convert.FromHexString(digest[7..]));
    }
}
