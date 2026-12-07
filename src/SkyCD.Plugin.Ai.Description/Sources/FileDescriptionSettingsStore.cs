using System.IO;
using System.Text.Json;
using SkyCD.Plugin.Ai.Description.Exceptions;
using SkyCD.Plugin.Ai.Description.Models;

namespace SkyCD.Plugin.Ai.Description.Sources;

/// <summary>
/// Reads the legacy JSON configuration for one-time migration into host-provided settings storage.
/// </summary>
internal sealed class FileDescriptionSettingsStore(string path)
{
    internal const int MaximumBytes = 65536;

    private static readonly JsonSerializerOptions ReadOptions =
        new() { PropertyNameCaseInsensitive = true, MaxDepth = 16 };

    public DescriptionAgentOptions? Load()
    {
        var info = new FileInfo(path);
        if (!info.Exists) return null;
        if (info.Length > MaximumBytes) throw new DescriptionAgentException("configuration exceeds 64 KiB");
        var options = JsonSerializer.Deserialize<DescriptionAgentOptions>(File.ReadAllText(path), ReadOptions)
            ?? throw new DescriptionAgentException("configuration is invalid");
        return options with { Arguments = options.Arguments ?? [] };
    }
}
