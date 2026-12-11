using SkyCD.SDK.Services;
using System;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using SkyCD.SDK.Capabilities.Media;
using SkyCD.SDK.Capabilities.Storage;
using SkyCD.Plugin.Ai.Description.Exceptions;
using SkyCD.Plugin.Ai.Description.Models;
using SkyCD.TestSupport;
using Xunit;

namespace SkyCD.Plugin.Ai.Description.Tests;

/// <summary>
/// Issue #2511: ACP settings use the host-provided application storage, so saving no longer needs
/// an ai-descriptions.json.agent-lock file next to the legacy JSON configuration.
/// </summary>
public sealed class AcpSettingsStorageTests : IDisposable
{
    private readonly TestWorkspace workspace = new();

    public void Dispose() => workspace.Dispose();

    private string SettingsFile => Path.Combine(workspace.Root, "config", "ai-descriptions.json");

    private AiDescriptionPlugin CreatePlugin(IPluginDatabaseService storage) => AcpPluginFixture.Create(SettingsFile, (_, _, _) =>
        throw new InvalidOperationException("storage tests never launch an agent"), settingsStorage: storage);

    private static string Executable() => Environment.ProcessPath!;

    [Fact]
    public void Constructor_MigratesLegacyFileOnceAndLeavesItUntouched()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsFile)!);
        var legacy = JsonSerializer.Serialize(new
        {
            enabled = true,
            executable = Executable(),
            arguments = Array.Empty<string>(),
            model = "legacy-model",
            processingDestination = "unknown"
        });
        File.WriteAllText(SettingsFile, legacy);
        var storage = new FakeSettingsStorage();

        var first = CreatePlugin(storage);
        Assert.Equal("legacy-model", first.GetPlan().Model);

        var rewritten = legacy.Replace("legacy-model", "rewritten-model", StringComparison.Ordinal);
        File.WriteAllText(SettingsFile, rewritten);
        var second = CreatePlugin(storage);

        Assert.Equal("legacy-model", second.GetPlan().Model);
        Assert.Equal(rewritten, File.ReadAllText(SettingsFile));
        Assert.Equal(["acp-description-settings", "acp-description-settings"], storage.OpenedCollections);
    }

    [Fact]
    public void AppStorage_PersistsSelectionAcrossInstancesWithoutLegacyFiles()
    {
        var storage = new FakeSettingsStorage();
        var executable = Executable();
        var first = CreatePlugin(storage);

        first.SaveAgentSettings(new AcpAgentChoice("Agent", executable, ["--acp"]), activate: true);

        Assert.Equal(["acp-description-settings"], storage.OpenedCollections);
        Assert.False(Directory.Exists(Path.GetDirectoryName(SettingsFile)));

        var second = CreatePlugin(storage);

        Assert.Equal(executable, second.GetAgentSettings().SelectedAgent?.Executable);
        Assert.True(second.GetPlan().IsEnabled);
    }

    [Fact]
    public void AppStorage_ReadFailureReturnsUnavailablePlanWithoutLeakingDetails()
    {
        var storage = new FakeSettingsStorage();
        storage.Collection.OnGet = _ => throw new IOException("permission denied for /home/secret");
        var plugin = CreatePlugin(storage);

        var plan = plugin.GetPlan();

        Assert.False(plan.IsEnabled);
        Assert.Contains("could not be read", plan.UnavailableReason, StringComparison.Ordinal);
        Assert.Contains("IOException", plan.UnavailableReason, StringComparison.Ordinal);
        Assert.DoesNotContain("permission denied", plan.UnavailableReason, StringComparison.Ordinal);
        Assert.DoesNotContain("/home/secret", plan.UnavailableReason, StringComparison.Ordinal);
    }

    [Fact]
    public void AppStorage_SaveFailureReportsActionableErrorWithoutLeakingDetails()
    {
        var storage = new FakeSettingsStorage();
        var plugin = CreatePlugin(storage);
        storage.Collection.OnUpsert = () => throw new UnauthorizedAccessException("denied C:\\Users\\secret");

        var exception = Assert.ThrowsAny<DescriptionAgentException>(() =>
            plugin.SaveAgentSettings(new AcpAgentChoice("Agent", Executable(), ["--acp"])));

        Assert.Contains("could not be saved", exception.Message, StringComparison.Ordinal);
        Assert.Contains("UnauthorizedAccessException", exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("denied", exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("C:\\Users\\secret", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AppStorage_ConcurrentSavesAreSerializedAndLeaveAReadableRecord()
    {
        var storage = new FakeSettingsStorage();
        storage.Collection.OnUpsert = () => Thread.Sleep(15);
        var plugin = CreatePlugin(storage);
        var executable = Executable();

        Parallel.For(0, 8, index =>
            plugin.SaveAgentSettings(new AcpAgentChoice("Agent", executable, ["--run-" + index])));

        Assert.Equal(1, storage.Collection.MaxConcurrentUpserts);
        var selected = plugin.GetAgentSettings().SelectedAgent;
        Assert.Equal(executable, selected?.Executable);
        Assert.StartsWith("--run-", Assert.Single(selected!.Arguments), StringComparison.Ordinal);
    }

    [Fact]
    public void SavingNeverCreatesALegacySettingsFile()
    {
        var storage = new FakeSettingsStorage();
        var plugin = CreatePlugin(storage);

        plugin.SaveAgentSettings(new AcpAgentChoice("Agent", Executable(), ["--acp"]), activate: true);

        Assert.False(File.Exists(SettingsFile));
        Assert.False(Directory.Exists(Path.GetDirectoryName(SettingsFile)));
        Assert.True(CreatePlugin(storage).GetPlan().IsEnabled);
    }
}
