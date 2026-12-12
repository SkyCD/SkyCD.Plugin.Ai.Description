using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using SkyCD.Plugin.Ai.Description.Exceptions;
using SkyCD.Plugin.Ai.Description.Sources;

namespace SkyCD.Plugin.Ai.Description;

public sealed partial class AiDescriptionPlugin
{
    private const string LatestUvReleaseUrl = "https://api.github.com/repos/astral-sh/uv/releases/latest";
    private const int MaxUvReleaseMetadataBytes = 512 * 1024;
    private static readonly Regex UvReleaseTag = new(@"\Av?[0-9]+\.[0-9]+\.[0-9]+\z");
    private static readonly Regex UvAssetDigest = new(@"\Asha256:[0-9a-fA-F]{64}\z");

    private sealed record UvRelease(
        [property: JsonPropertyName("tag_name")] string? Tag,
        [property: JsonPropertyName("assets")] UvReleaseAsset?[]? Assets);

    private sealed record UvReleaseAsset(
        [property: JsonPropertyName("name")] string? Name,
        [property: JsonPropertyName("digest")] string? Digest);

    private async Task<string> GetPrivateUvAsync(string runtimeRoot, CancellationToken cancellationToken)
    {
        var target = AcpAgentRegistry.PlatformKey() switch
        {
            "darwin-aarch64" => "aarch64-apple-darwin",
            "darwin-x86_64" => "x86_64-apple-darwin",
            "linux-aarch64" => "aarch64-unknown-linux-musl",
            "linux-x86_64" => "x86_64-unknown-linux-musl",
            "windows-aarch64" => "aarch64-pc-windows-msvc",
            "windows-x86_64" => "x86_64-pc-windows-msvc",
            _ => throw new UnsupportedPrivateUvPlatformException()
        };
        var executableName = OperatingSystem.IsWindows() ? "uv.exe" : "uv";
        var destination = Path.Combine(runtimeRoot, $"uv-{target}");
        var executable = Path.Combine(destination, executableName);
        if (File.Exists(executable) && IsExecutable(executable)) return executable;

        var archiveName = OperatingSystem.IsWindows() ? $"uv-{target}.zip" : $"uv-{target}.tar.gz";
        var (uri, checksum) = await GetUvAssetAsync(archiveName, cancellationToken);

        Directory.CreateDirectory(destination);
        var staging = Directory.CreateDirectory(Path.Combine(destination, Guid.NewGuid().ToString("N")));
        try
        {
            var command = OperatingSystem.IsWindows() ? executableName : $"uv-{target}/{executableName}";

            var stagedExecutable = await DownloadAndExtractExecutableAsync(uri, checksum, command, staging.FullName, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                File.Move(stagedExecutable, executable, overwrite: true);
            }
            catch (IOException) when (File.Exists(executable) && IsExecutable(executable))
            {
                // A concurrent install provisioned the runtime.
            }

            return executable;
        }
        finally
        {
            TryDeleteInstallDirectory(staging.FullName);
        }
    }

    private async Task<(Uri Uri, string Checksum)> GetUvAssetAsync(string archiveName, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        using var request = new HttpRequestMessage(HttpMethod.Get, LatestUvReleaseUrl);
        request.Headers.UserAgent.ParseAdd("SkyCD");
        request.Headers.Accept.ParseAdd("application/vnd.github+json");

        using var response = await httpClient.SendAsync(request, timeout.Token);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
        var buffer = new byte[MaxUvReleaseMetadataBytes + 1];
        var length = await stream.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, cancellationToken: timeout.Token);
        if (length > MaxUvReleaseMetadataBytes) throw new InvalidPrivateUvReleaseException();

        UvRelease? release;
        try
        {
            release = JsonSerializer.Deserialize<UvRelease>(buffer.AsSpan(0, length));
        }
        catch (JsonException)
        {
            throw new InvalidPrivateUvReleaseException();
        }

        if (release?.Tag is not { } tag || !UvReleaseTag.IsMatch(tag) ||
            release.Assets?.FirstOrDefault(asset => asset?.Name == archiveName)?.Digest is not { } digest ||
            !UvAssetDigest.IsMatch(digest))
            throw new InvalidPrivateUvReleaseException();

        var uri = new Uri($"https://github.com/astral-sh/uv/releases/download/{tag}/{archiveName}");
        return (uri, digest["sha256:".Length..]);
    }
}
