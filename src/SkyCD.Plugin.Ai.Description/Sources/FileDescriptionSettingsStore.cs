using System;
using System.IO;
using System.Text.Json;
using SkyCD.Plugin.Ai.Description.Exceptions;
using SkyCD.Plugin.Ai.Description.Models;

namespace SkyCD.Plugin.Ai.Description.Sources;

/// <summary>
/// Legacy JSON-file settings store. It remains the source for the one-time migration into
/// host-provided storage and the fallback when a host does not supply application storage.
/// Writes stay atomic (temp file plus move) and no sidecar lock file is created.
/// </summary>
internal sealed class FileDescriptionSettingsStore(string path) : IDescriptionSettingsStore
{
    internal const int MaximumBytes = 65536;

    private static readonly JsonSerializerOptions ReadOptions =
        new() { PropertyNameCaseInsensitive = true, MaxDepth = 16 };

    private static readonly JsonSerializerOptions WriteOptions = new() { WriteIndented = true };

    public DescriptionAgentOptions? Load()
    {
        var info = new FileInfo(path);
        if (!info.Exists) return null;
        if (info.Length > MaximumBytes) throw new DescriptionAgentException("configuration exceeds 64 KiB");
        var options = JsonSerializer.Deserialize<DescriptionAgentOptions>(File.ReadAllText(path), ReadOptions)
            ?? throw new DescriptionAgentException("configuration is invalid");
        return options with { Arguments = options.Arguments ?? [] };
    }

    public void Save(DescriptionAgentOptions options)
    {
        var content = JsonSerializer.SerializeToUtf8Bytes(options, WriteOptions);
        if (content.Length > MaximumBytes) throw new DescriptionAgentException("configuration exceeds 64 KiB");
        var fullPath = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        var temporaryPath = fullPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            var fileOptions = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
            if (!OperatingSystem.IsWindows())
                fileOptions.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            using (var stream = new FileStream(temporaryPath, fileOptions))
                stream.Write(content);
            File.Move(temporaryPath, fullPath, overwrite: true);
        }
        finally
        {
            File.Delete(temporaryPath);
        }
    }
}
