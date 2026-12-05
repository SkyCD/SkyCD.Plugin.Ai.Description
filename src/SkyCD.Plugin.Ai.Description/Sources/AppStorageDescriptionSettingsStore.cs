using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;
using SkyCD.Plugin.Ai.Description.Exceptions;
using SkyCD.Plugin.Ai.Description.Models;
using SkyCD.SDK.Capabilities.Storage;

namespace SkyCD.Plugin.Ai.Description.Sources;

/// <summary>
/// Durable ACP settings stored through the host-provided application scope, so they survive restarts,
/// stay available while no catalog is open and never touch an application-data file or sidecar lock.
/// </summary>
internal sealed class AppStorageDescriptionSettingsStore(IPluginCollection collection) : IDescriptionSettingsStore
{
    internal const string DocumentId = "settings";
    internal const string JsonField = "json";
    internal const string SchemaVersionField = "schemaVersion";
    internal const int SchemaVersion = 1;

    private static readonly JsonSerializerOptions ReadOptions =
        new() { PropertyNameCaseInsensitive = true, MaxDepth = 16 };

    private static readonly JsonSerializerOptions WriteOptions = new() { WriteIndented = true };

    public DescriptionAgentOptions? Load()
    {
        try
        {
            var document = collection.Get(DocumentId);
            if (document is null) return null;
            if (!document.Fields.TryGetValue(JsonField, out var value) || value is not string json ||
                json.Length == 0)
                throw new DescriptionAgentException("configuration is invalid");
            if (Encoding.UTF8.GetByteCount(json) > FileDescriptionSettingsStore.MaximumBytes)
                throw new DescriptionAgentException("configuration exceeds 64 KiB");
            var options = JsonSerializer.Deserialize<DescriptionAgentOptions>(json, ReadOptions)
                ?? throw new DescriptionAgentException("configuration is invalid");
            return options with { Arguments = options.Arguments ?? [] };
        }
        catch (DescriptionAgentException)
        {
            throw;
        }
        catch (JsonException)
        {
            throw new DescriptionAgentException("configuration is invalid");
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            throw new DescriptionAgentException(
                $"the ACP agent settings could not be read ({exception.GetType().Name})");
        }
    }

    public void Save(DescriptionAgentOptions options)
    {
        string json;
        try
        {
            json = JsonSerializer.Serialize(options, WriteOptions);
        }
        catch (JsonException)
        {
            throw new DescriptionAgentException("configuration is invalid");
        }

        if (Encoding.UTF8.GetByteCount(json) > FileDescriptionSettingsStore.MaximumBytes)
            throw new DescriptionAgentException("configuration exceeds 64 KiB");

        try
        {
            collection.Upsert(DocumentId, new Dictionary<string, object?>
            {
                [JsonField] = json,
                [SchemaVersionField] = SchemaVersion
            });
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            throw new DescriptionAgentException(
                $"the ACP agent settings could not be saved ({exception.GetType().Name})");
        }
    }

    /// <summary>Whether the host storage already holds settings, so a legacy file is migrated only once.</summary>
    internal bool HasSettings()
    {
        try
        {
            return collection.Get(DocumentId) is not null;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            throw new DescriptionAgentException(
                $"the ACP agent settings could not be read ({exception.GetType().Name})");
        }
    }
}
