using SkyCD.SDK.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using SkyCD.SDK.Capabilities.Storage;

namespace SkyCD.Plugin.Ai.Description.Tests;

internal sealed class FakeSettingsStorage : IPluginDatabaseService
{
    public List<string> OpenedCollections { get; } = [];
    public FakeCollection Collection { get; } = new("acp-description-settings");

    public IPluginCollection OpenCollection(string name)
    {
        OpenedCollections.Add(name);
        return Collection;
    }

    public IPluginTemporaryCollection CreateTemporaryCollection(string name) =>
        throw new NotSupportedException("The description settings live in a durable collection.");
}

internal sealed class FakeCollection(string name) : IPluginCollection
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
