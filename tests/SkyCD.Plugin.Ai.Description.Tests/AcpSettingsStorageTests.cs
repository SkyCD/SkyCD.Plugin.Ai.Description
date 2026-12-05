using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using SkyCD.SDK.Capabilities.Media;
using SkyCD.SDK.Capabilities.Storage;
using SkyCD.Plugin.Ai.Description;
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

    private AiDescriptionPlugin CreatePlugin() => new(SettingsFile, (_, _, _) =>
        throw new InvalidOperationException("storage tests never launch an agent"));

    private static string Executable() => Environment.ProcessPath!;

    [Fact]
    public void InitializeAppStorage_MigratesLegacyFileOnceAndLeavesItUntouched()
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
        var storage = new FakeAppStorageApi();

        var first = CreatePlugin();
        first.InitializeAppStorage(storage);
        Assert.Equal("legacy-model", first.GetPlan().Model);

        var rewritten = legacy.Replace("legacy-model", "rewritten-model", StringComparison.Ordinal);
        File.WriteAllText(SettingsFile, rewritten);
        var second = CreatePlugin();
        second.InitializeAppStorage(storage);

        Assert.Equal("legacy-model", second.GetPlan().Model);
        Assert.Equal(rewritten, File.ReadAllText(SettingsFile));
        Assert.Equal(["acp-description-settings", "acp-description-settings"], storage.OpenedCollections);
    }

    [Fact]
    public void AppStorage_PersistsSelectionAcrossInstancesWithoutLegacyFiles()
    {
        var storage = new FakeAppStorageApi();
        var executable = Executable();
        var first = CreatePlugin();
        first.InitializeAppStorage(storage);

        first.SaveAgentSettings(new AcpAgentChoice("Agent", executable, ["--acp"]), activate: true);

        Assert.IsAssignableFrom<IPluginAppStorageConsumer>(first);
        Assert.IsNotAssignableFrom<IPluginStorageConsumer>(first);
        Assert.False(Directory.Exists(Path.GetDirectoryName(SettingsFile)));

        var second = CreatePlugin();
        second.InitializeAppStorage(storage);

        Assert.Equal(executable, second.GetAgentSettings().SelectedAgent?.Executable);
        Assert.True(second.GetPlan().IsEnabled);
    }

    [Fact]
    public void AppStorage_ReadFailureReturnsUnavailablePlanWithoutLeakingDetails()
    {
        var storage = new FakeAppStorageApi();
        storage.Collection.OnGet = _ => throw new IOException("permission denied for /home/secret");
        var plugin = CreatePlugin();
        plugin.InitializeAppStorage(storage);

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
        var storage = new FakeAppStorageApi();
        var plugin = CreatePlugin();
        plugin.InitializeAppStorage(storage);
        storage.Collection.OnUpsert = () => throw new UnauthorizedAccessException("denied C:\\Users\\secret");

        var exception = Assert.Throws<DescriptionAgentException>(() =>
            plugin.SaveAgentSettings(new AcpAgentChoice("Agent", Executable(), ["--acp"])));

        Assert.Contains("could not be saved", exception.Message, StringComparison.Ordinal);
        Assert.Contains("UnauthorizedAccessException", exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("denied", exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("C:\\Users\\secret", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AppStorage_ConcurrentSavesAreSerializedAndLeaveAReadableRecord()
    {
        var storage = new FakeAppStorageApi();
        var plugin = CreatePlugin();
        plugin.InitializeAppStorage(storage);
        var executable = Executable();

        Parallel.For(0, 8, index =>
            plugin.SaveAgentSettings(new AcpAgentChoice("Agent", executable, ["--run-" + index])));

        Assert.Equal(1, storage.Collection.MaxConcurrentUpserts);
        var selected = plugin.GetAgentSettings().SelectedAgent;
        Assert.Equal(executable, selected?.Executable);
        Assert.StartsWith("--run-", Assert.Single(selected!.Arguments), StringComparison.Ordinal);
    }

    [Fact]
    public void FileFallbackWritesSettingsAtomicallyWithoutALockFile()
    {
        var plugin = CreatePlugin();

        plugin.SaveAgentSettings(new AcpAgentChoice("Agent", Executable(), ["--acp"]), activate: true);

        Assert.True(File.Exists(SettingsFile));
        Assert.Equal(SettingsFile, Assert.Single(Directory.GetFiles(Path.GetDirectoryName(SettingsFile)!)));
        Assert.True(plugin.GetPlan().IsEnabled);
    }

    private sealed class FakeAppStorageApi : IPluginAppStorageApi
    {
        public List<string> OpenedCollections { get; } = [];
        public FakeCollection Collection { get; } = new("acp-description-settings");

        public IPluginCollection OpenCollection(string name)
        {
            OpenedCollections.Add(name);
            return Collection;
        }
    }

    private sealed class FakeCollection(string name) : IPluginCollection
    {
        private readonly Dictionary<string, PluginDocumentRecord> records = new(StringComparer.Ordinal);
        private readonly object gate = new();
        private int activeUpserts;
        private int maxConcurrentUpserts;

        public string Name { get; } = name;
        public Func<string, PluginDocumentRecord?>? OnGet { get; set; }
        public Action? OnUpsert { get; set; }
        public int MaxConcurrentUpserts => Volatile.Read(ref maxConcurrentUpserts);

        public PluginDocumentRecord? Get(string id)
        {
            if (OnGet is not null) return OnGet(id);
            lock (gate) return records.TryGetValue(id, out var record) ? record : null;
        }

        public IReadOnlyList<PluginDocumentRecord> GetAll()
        {
            lock (gate) return records.Values.ToArray();
        }

        public void Upsert(string id, IReadOnlyDictionary<string, object?> fields)
        {
            var active = Interlocked.Increment(ref activeUpserts);
            int observed;
            while (active > (observed = Volatile.Read(ref maxConcurrentUpserts)) &&
                   Interlocked.CompareExchange(ref maxConcurrentUpserts, active, observed) != observed)
            {
            }

            try
            {
                OnUpsert?.Invoke();
                Thread.Sleep(15);
                lock (gate) records[id] = new PluginDocumentRecord(id, fields);
            }
            finally
            {
                Interlocked.Decrement(ref activeUpserts);
            }
        }

        public void Delete(string id)
        {
            lock (gate) records.Remove(id);
        }
    }
}
