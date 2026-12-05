using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using SkyCD.SDK.Capabilities.Configuration;
using SkyCD.SDK.Capabilities.Ai;
using SkyCD.SDK.Capabilities.AiText;
using SkyCD.SDK.Capabilities.Media;
using SkyCD.SDK.Capabilities.Logging;
using SkyCD.SDK.Capabilities.Storage;
using SkyCD.Plugin.Ai.Description.Exceptions;
using SkyCD.Plugin.Ai.Description.Models;
using SkyCD.Plugin.Ai.Description.Sources;

namespace SkyCD.Plugin.Ai.Description;

public sealed partial class AiDescriptionPlugin : IDescriptionGeneratorCapability, IDescriptionGenerationPlanner,
    IPluginConfigurationCapability, IAiTextGenerationCapability, IAiGenerationCapability, IPluginLoggerConsumer,
    IPluginAppStorageConsumer
{
    private const string SettingsCollectionName = "acp-description-settings";

    public static readonly string PluginVersion = typeof(AiDescriptionPlugin).Assembly
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion.Split('+', 2)[0];
    private readonly string dataDirectory;
    private readonly IDescriptionSettingsStore fileStore;
    private readonly object settingsLock = new();
    private readonly SemaphoreSlim installGate = new(1, 1);
    private IDescriptionSettingsStore settingsStore;
    private readonly Func<DescriptionAgentOptions, DescriptionContext, CancellationToken, Task<GeneratedDescription>>? generate;
    private readonly ForwardingPluginLogger logger = new();
    private readonly AcpDescriptionService service;

    public string ImplementationId => "acp";

    public string ImplementationName => "ACP agent";

    public AiDescriptionPlugin() : this(Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.ApplicationData),
        "SkyCD", "ai-descriptions.json"), null)
    { }

    public AiDescriptionPlugin(string configurationPath,
        Func<DescriptionAgentOptions, DescriptionContext, CancellationToken, Task<GeneratedDescription>>? generate,
        HttpClient? agentDownloadClient = null,
        HttpClient? registryClient = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(configurationPath);
        dataDirectory = Path.GetDirectoryName(Path.GetFullPath(configurationPath))!;
        fileStore = new FileDescriptionSettingsStore(configurationPath);
        settingsStore = fileStore;
        this.generate = generate;
        service = new AcpDescriptionService(logger);
        this.agentDownloadClient = agentDownloadClient ?? AgentDownloads;
        this.registryClient = registryClient ?? RegistryDownloads;
    }

    public void InitializeLogger(IPluginLogger hostLogger) => logger.Initialize(hostLogger);

    /// <summary>
    /// Switches settings to the host-provided application storage so they survive restarts and stay
    /// usable without an open catalog. A legacy settings file is imported once and then left untouched.
    /// </summary>
    public void InitializeAppStorage(IPluginAppStorageApi storage)
    {
        ArgumentNullException.ThrowIfNull(storage);
        var appStore = new AppStorageDescriptionSettingsStore(storage.OpenCollection(SettingsCollectionName));
        TryMigrateLegacySettings(appStore);
        settingsStore = appStore;
    }

    private void TryMigrateLegacySettings(AppStorageDescriptionSettingsStore appStore)
    {
        try
        {
            if (appStore.HasSettings()) return;
            if (fileStore.Load() is { } legacy) appStore.Save(legacy);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
            or DescriptionAgentException or JsonException)
        {
            // Migration is best effort: the host store stays usable and the legacy file is left in place.
        }
    }

    public MediaMetadataSchema Schema => new("skycd.ai-description.metadata", 1,
        new[] { "AiDescription", "AiDescriptionAgent", "AiDescriptionModel", "AiDescriptionPromptVersion", "AiDescriptionLanguage", "AiDescriptionOrigin", "AiDescriptionProcessingDestination", "AiDescriptionContextFingerprint", "AiDescriptionSourceFingerprint" }
            .Select(key => new MediaMetadataField(key, MediaMetadataType.Text)).ToArray());

    public async Task<GeneratedDescription> GenerateAsync(DescriptionContext context, CancellationToken cancellationToken)
    {
        var options = await LoadOptionsAsync(cancellationToken);
        return await (generate is null
            ? service.GenerateAsync(options, context, cancellationToken)
            : generate(options, context, cancellationToken));
    }

    public IReadOnlyList<AiTextTarget> GetTargets() => CreateTextTarget() is { } created ? [created.Target] : [];

    public async Task<string> GenerateTextAsync(AiTextRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var options = await LoadOptionsAsync(cancellationToken);
        if (request.TargetId != TextTargetId(Path.GetFileName(options.Executable), options.Model))
        {
            throw new AiTextGenerationException(AiTextFailureKind.TargetUnavailable,
                "the selected text-generation agent is no longer configured");
        }

        try
        {
            return await service.GenerateTextAsync(options, request, cancellationToken);
        }
        catch (DescriptionAgentException exception)
        {
            throw AiTextFailures.FromAgentError(exception);
        }
    }

    IReadOnlyList<AiGenerationTarget> IAiGenerationApi.GetTargets()
    {
        if (CreateTextTarget() is not { } created)
        {
            return [];
        }

        var mediaTypes = new List<string> { "text/plain" };
        if (created.Sources.Images)
        {
            mediaTypes.Add("image/*");
        }

        if (created.Sources.Audio)
        {
            mediaTypes.Add("audio/*");
        }

        return [new AiGenerationTarget(created.Target.Id, created.Target.DisplayName,
            created.Target.ProcessingDestination, mediaTypes, ["text/plain"])
        {
            Brand = created.Target.Brand,
            IconPaths = created.Target.IconPaths
        }];
    }

    /// <summary>
    /// Advertises the configured agent with its recognizable registry name and cached icon.
    /// The target id stays derived from the executable file name so saved selections survive the rename.
    /// </summary>
    private (AiTextTarget Target, DescriptionContextOptions Sources)? CreateTextTarget()
    {
        DescriptionAgentOptions options;
        try
        {
            options = settingsStore.Load() ?? throw new DescriptionAgentException("configuration is missing");
            options.Validate();
        }
        catch (Exception exception) when (exception is DescriptionAgentException or JsonException
            or IOException or UnauthorizedAccessException)
        {
            return null;
        }

        var name = ResolveAgentDisplayName(options);
        var target = new AiTextTarget(TextTargetId(Path.GetFileName(options.Executable), options.Model),
            $"{name} · ACP", options.ProcessingDestination)
        {
            IconPaths = ResolveAgentIconPaths(options)
        };
        return (target, options.Sources);
    }

    private static string ResolveAgentDisplayName(DescriptionAgentOptions options) =>
        string.IsNullOrWhiteSpace(options.AgentName)
            ? string.IsNullOrWhiteSpace(options.Executable) ? "ACP agent" : Path.GetFileName(options.Executable)
            : options.AgentName;

    private IReadOnlyList<string>? ResolveAgentIconPaths(DescriptionAgentOptions options)
    {
        if (string.IsNullOrWhiteSpace(options.RegistryId))
        {
            return null;
        }

        try
        {
            var agent = AcpAgentRegistry.Load(Path.Combine(dataDirectory, AcpAgentRegistry.FileName))
                .Find(options.RegistryId);
            if (agent is null)
            {
                return null;
            }

            var paths = ReadAgentIcon(agent, dataDirectory);
            return paths.Count == 0 ? null : paths;
        }
        catch (Exception exception) when (exception is AcpRegistryException or IOException
            or UnauthorizedAccessException)
        {
            // A missing or unreadable registry cache keeps the neutral glyph.
            return null;
        }
    }

    async Task<IReadOnlyList<AiContent>> IAiGenerationApi.GenerateAsync(AiGenerationRequest request,
        CancellationToken cancellationToken)
    {
        var options = await LoadOptionsAsync(cancellationToken);
        if (request.TargetId != TextTargetId(Path.GetFileName(options.Executable), options.Model))
        {
            throw new DescriptionAgentException("the selected generation agent is no longer configured");
        }

        var text = await service.GenerateContentAsync(options, request, cancellationToken);
        return [new AiContent.Text(text)];
    }

    private static string TextTargetId(string provider, string? model) => model is null ? provider : provider + ":" + model;

    /// <summary>
    /// Reports the locally configured provider without launching it or sending context. A missing, disabled
    /// or invalid configuration is reported as unavailable instead of failing the Properties view.
    /// </summary>
    public DescriptionGenerationPlan GetPlan()
    {
        try
        {
            var options = settingsStore.Load();
            if (options is null)
            {
                return Unavailable("configuration is missing");
            }

            var providerName = ResolveAgentDisplayName(options);
            if (!options.Enabled)
                return new DescriptionGenerationPlan(false, providerName, PluginVersion, options.Model,
                    options.ProcessingDestination, options.Sources,
                    "generation is disabled; enable the configured ACP agent explicitly");
            options.Validate();
            return new DescriptionGenerationPlan(true, providerName, PluginVersion, options.Model,
                options.ProcessingDestination, options.Sources);
        }
        catch (DescriptionAgentException exception)
        {
            return Unavailable(exception.Message);
        }
        catch (JsonException)
        {
            return Unavailable("configuration is invalid");
        }
        catch (IOException exception)
        {
            return Unavailable($"configuration cannot be read: {exception.GetType().Name}");
        }
        catch (UnauthorizedAccessException exception)
        {
            return Unavailable($"configuration cannot be read: {exception.GetType().Name}");
        }
    }

    private static DescriptionGenerationPlan Unavailable(string reason) =>
        new(false, string.Empty, PluginVersion, null, "unknown", new DescriptionContextOptions(), reason);

    private Task<DescriptionAgentOptions> LoadOptionsAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var options = settingsStore.Load() ?? throw new DescriptionAgentException("configuration is missing");
        options.Validate();
        return Task.FromResult(options);
    }
}
