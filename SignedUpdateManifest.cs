using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;

namespace CodegaVpn;

internal sealed record SignedUpdateManifest(ReleaseVersion Version, long Size, byte[] Sha256)
{
    public static readonly Uri Mirror = new("https://vpn.codega.com.tr/updates/");
    private const int ManifestLimit = 8192;
    public string InstallerName => $"CODEGA-VPN-{Version}-Setup-win-x64.exe";
    public UpdateAsset ToAsset() => new(new Uri(Mirror, InstallerName), Size, Sha256);

    public static async Task<SignedUpdateManifest> ReadFileAsync(string path, CancellationToken cancellationToken)
    {
        await using var stream = File.OpenRead(path);
        return await ReadAsync(stream, cancellationToken);
    }

    public static async Task<SignedUpdateManifest> FetchAsync(HttpClient client, CancellationToken cancellationToken)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(3));
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(Mirror, "stable.json"));
        request.Headers.CacheControl = new System.Net.Http.Headers.CacheControlHeaderValue { NoCache = true };
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(deadline.Token);
        return await ReadAsync(stream, deadline.Token);
    }

    private static async Task<SignedUpdateManifest> ReadAsync(Stream stream, CancellationToken cancellationToken)
    {
        var buffer = new byte[ManifestLimit + 1];
        var count = await stream.ReadAtLeastAsync(buffer, buffer.Length, false, cancellationToken);
        if (count > ManifestLimit)
            throw new InvalidDataException("Güncelleme bildirimi boyut sınırını aşıyor.");

        using var key = ECDsa.Create();
        using var resource = typeof(SignedUpdateManifest).Assembly.GetManifestResourceStream("CodegaVpn.UpdatePublicKey")
            ?? throw new InvalidOperationException("CODEGA güncelleme doğrulama anahtarı bulunamadı.");
        using var reader = new StreamReader(resource);
        key.ImportSubjectPublicKeyInfo(Convert.FromBase64String(await reader.ReadToEndAsync(cancellationToken)), out _);
        return Verify(buffer.AsMemory(0, count), key);
    }

    internal static SignedUpdateManifest Verify(ReadOnlyMemory<byte> envelope, ECDsa key)
    {
        try
        {
            using var wrapper = JsonDocument.Parse(envelope);
            var payload = wrapper.RootElement.GetProperty("payload").GetBytesFromBase64();
            var signature = wrapper.RootElement.GetProperty("signature").GetBytesFromBase64();
            if (signature.Length != 64 || !key.VerifyData(payload, signature, HashAlgorithmName.SHA256,
                    DSASignatureFormat.IeeeP1363FixedFieldConcatenation))
                throw new InvalidDataException("Güncelleme bildiriminin CODEGA imzası doğrulanamadı.");

            using var signed = JsonDocument.Parse(payload);
            var data = signed.RootElement;
            var version = ReleaseVersion.Parse(data.GetProperty("version").GetString() ?? "");
            var hash = data.GetProperty("sha256").GetString();
            var size = data.GetProperty("size").GetInt64();
            if (data.GetProperty("product").GetString() != "CODEGA VPN" || version is not { IsPreview: false } stable ||
                size is < 1 or > UpdateInstaller.MaximumBytes || hash is not { Length: 64 } || !hash.All(Uri.IsHexDigit))
                throw new InvalidDataException("Güncelleme bildirimi geçerli bir kararlı CODEGA paketi içermiyor.");

            return new SignedUpdateManifest(stable, size, Convert.FromHexString(hash));
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException or FormatException or KeyNotFoundException or CryptographicException)
        {
            throw new InvalidDataException("İmzalı güncelleme bildirimi okunamadı.", error);
        }
    }
}
