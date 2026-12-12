using SkyCD.SDK.Services;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using SkyCD.SDK.Capabilities.Configuration;
using SkyCD.SDK.Capabilities.Ai;
using SkyCD.SDK.Capabilities.AiText;
using SkyCD.SDK.Capabilities.Media;
using SkyCD.SDK.Capabilities.Logging;
using SkyCD.SDK.Capabilities.Networking;
using SkyCD.SDK.Capabilities.Storage;
using SkyCD.Plugin.Ai.Description.Exceptions;
using SkyCD.Plugin.Ai.Description.Models;
using SkyCD.Plugin.Ai.Description.Sources;
using SkyCD.SDK.Localization;

namespace SkyCD.Plugin.Ai.Description;

public sealed partial class AiDescriptionPlugin : IDescriptionGeneratorCapability, IDescriptionGenerationPlanner,
    IPluginConfigurationCapability, IAiTextGenerationCapability, IAiGenerationCapability
{
    private const string SettingsCollectionName = "acp-description-settings";

    public static readonly string PluginVersion = typeof(AiDescriptionPlugin).Assembly
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion.Split('+', 2)[0];
    private readonly string dataDirectory;
    private readonly IHttpClient httpClient;
    private readonly object settingsLock = new();
    private readonly SemaphoreSlim installGate = new(1, 1);
    private readonly IDescriptionSettingsStore settingsStore;
    private readonly Func<DescriptionAgentOptions, DescriptionContext, CancellationToken, Task<GeneratedDescription>>? generate;
    private readonly AcpDescriptionService service;

    public string ImplementationId => "acp";

    public string ImplementationName => "ACP agent";

    private readonly ITranslationProvider? translations;

    public AiDescriptionPlugin(IPluginDatabaseService settingsStorage, ILogger logger, IHttpClient httpClient,
        ITranslationProvider? translations = null) : this(
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SkyCD", "ai-descriptions.json"),
        null, httpClient, settingsStorage, logger, translations)
    {
    }

    internal AiDescriptionPlugin(string configurationPath,
        Func<DescriptionAgentOptions, DescriptionContext, CancellationToken, Task<GeneratedDescription>>? generate,
        IHttpClient httpClient,
        IPluginDatabaseService settingsStorage, ILogger? logger = null, ITranslationProvider? translations = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(configurationPath);
        ArgumentNullException.ThrowIfNull(httpClient);
        ArgumentNullException.ThrowIfNull(settingsStorage);

        dataDirectory = Path.GetDirectoryName(Path.GetFullPath(configurationPath))!;
        var appStore = new AppStorageDescriptionSettingsStore(settingsStorage.OpenCollection(SettingsCollectionName));
        TryMigrateLegacySettings(configurationPath, appStore);
        settingsStore = appStore;
        this.generate = generate;
        this.httpClient = httpClient;
        service = new AcpDescriptionService(logger);
        this.translations = translations;
    }

    internal string DescribeFailure(Exception exception)
    {
        if (translations is null)
        {
            return exception.Message;
        }

        var path = exception switch
        {
            RegistryDownloadDirectoryNotWritableException download => download.Directory,
            RegistryCacheDirectoryNotWritableException cache => cache.Directory,
            _ => null
        };
        return (path is null ? translations.FindExceptionTranslation(exception)
            : translations.FindExceptionTranslation(exception, path)) ?? exception.Message;
    }

    private static void TryMigrateLegacySettings(string configurationPath, AppStorageDescriptionSettingsStore appStore)
    {
        try
        {
            if (appStore.HasSettings()) return;
            if (new FileDescriptionSettingsStore(configurationPath).Load() is { } legacy) appStore.Save(legacy);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
            or DescriptionAgentException or JsonException)
        {
            // Migration is best effort: the host store stays usable and the legacy file is left in place.
        }
    }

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
            options = settingsStore.Load() ?? throw new MissingDescriptionConfigurationException();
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
            throw new GenerationAgentNotConfiguredException();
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
                return Unavailable(DescribeFailure(new MissingDescriptionConfigurationException()));
            }

            var providerName = ResolveAgentDisplayName(options);
            if (!options.Enabled)
                return new DescriptionGenerationPlan(false, providerName, PluginVersion, options.Model,
                    options.ProcessingDestination, options.Sources,
                    DescribeFailure(new DescriptionGenerationDisabledException()));
            options.Validate();
            return new DescriptionGenerationPlan(true, providerName, PluginVersion, options.Model,
                options.ProcessingDestination, options.Sources);
        }
        catch (DescriptionAgentException exception)
        {
            return Unavailable(DescribeFailure(exception));
        }
        catch (JsonException)
        {
            return Unavailable(DescribeFailure(new InvalidDescriptionConfigurationException()));
        }
        catch (IOException exception)
        {
            return Unavailable(DescribeFailure(new DescriptionSettingsReadFailureException(exception.GetType().Name)));
        }
        catch (UnauthorizedAccessException exception)
        {
            return Unavailable(DescribeFailure(new DescriptionSettingsReadFailureException(exception.GetType().Name)));
        }
    }

    private static DescriptionGenerationPlan Unavailable(string reason) =>
        new(false, string.Empty, PluginVersion, null, "unknown", new DescriptionContextOptions(), reason);

    private Task<DescriptionAgentOptions> LoadOptionsAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var options = settingsStore.Load() ?? throw new MissingDescriptionConfigurationException();
        options.Validate();
        return Task.FromResult(options);
    }
}
