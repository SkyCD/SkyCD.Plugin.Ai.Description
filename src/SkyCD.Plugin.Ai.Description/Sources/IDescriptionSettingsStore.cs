using SkyCD.Plugin.Ai.Description.Models;

namespace SkyCD.Plugin.Ai.Description.Sources;

/// <summary>
/// Durable storage for the ACP agent description settings. Implementations never expose secrets in
/// their errors; a failed read or write is reported as an actionable <c>DescriptionAgentException</c>.
/// </summary>
internal interface IDescriptionSettingsStore
{
    /// <summary>Reads the saved settings, or <c>null</c> when none have been stored yet.</summary>
    DescriptionAgentOptions? Load();

    /// <summary>Replaces the saved settings. The caller serializes concurrent mutations.</summary>
    void Save(DescriptionAgentOptions options);
}
