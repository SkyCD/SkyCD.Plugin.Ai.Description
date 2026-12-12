using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using SkyCD.Plugin.Ai.Description.Exceptions;
using SkyCD.Plugin.Ai.Description.Sources;

namespace SkyCD.Plugin.Ai.Description;

public sealed partial class AiDescriptionPlugin
{
    private const string PrivateUvVersion = "0.13.15";

    private async Task<string> GetPrivateUvAsync(string runtimeRoot, CancellationToken cancellationToken)
    {
        // SHA-256 digests are from the pinned Astral release assets.
        var (target, checksum) = AcpAgentRegistry.PlatformKey() switch
        {
            "darwin-aarch64" => ("aarch64-apple-darwin", "fd5de59c5e2bb987ee79ecfc4176973a0ad0befa8a8833e2dbf09a17678a6c21"),
            "darwin-x86_64" => ("x86_64-apple-darwin", "75e3ab5a3697d6dcc63c1a164d22e1737b7f3d14f81ee0a139eae6727f95def5"),
            "linux-aarch64" => ("aarch64-unknown-linux-musl", "eab6756903bfbaf27015064efa62cf673666824af90cae099f5ba309005fd133"),
            "linux-x86_64" => ("x86_64-unknown-linux-musl", "9312d81a64fc84137f4dadcd7159dbe5d646abb5d1d409a7f3c5a3ba2f6eed3b"),
            "windows-aarch64" => ("aarch64-pc-windows-msvc", "3992b7145b046670430ef0b7797c6df30072f934c944cc3cd0ef67630eef2055"),
            "windows-x86_64" => ("x86_64-pc-windows-msvc", "acd56d3aa1f34368c52f7f5d3230abdf3e17f43247c396c0096821f5219b5c6c"),
            _ => throw new UnsupportedPrivateUvPlatformException()
        };
        var executableName = OperatingSystem.IsWindows() ? "uv.exe" : "uv";
        var destination = Path.Combine(runtimeRoot, $"uv-{PrivateUvVersion}-{target}");
        var executable = Path.Combine(destination, executableName);
        if (File.Exists(executable) && IsExecutable(executable)) return executable;

        Directory.CreateDirectory(destination);
        var staging = Directory.CreateDirectory(Path.Combine(destination, Guid.NewGuid().ToString("N")));
        try
        {
            var archiveName = OperatingSystem.IsWindows() ? $"uv-{target}.zip" : $"uv-{target}.tar.gz";
            var command = OperatingSystem.IsWindows() ? executableName : $"uv-{target}/{executableName}";
            var uri = new Uri($"https://github.com/astral-sh/uv/releases/download/{PrivateUvVersion}/{archiveName}");

            var stagedExecutable = await DownloadAndExtractExecutableAsync(uri, checksum, command, staging.FullName, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                File.Move(stagedExecutable, executable, overwrite: true);
            }
            catch (IOException) when (File.Exists(executable) && IsExecutable(executable))
            {
                // A concurrent install published the same release.
            }

            return executable;
        }
        finally
        {
            TryDeleteInstallDirectory(staging.FullName);
        }
    }
}
