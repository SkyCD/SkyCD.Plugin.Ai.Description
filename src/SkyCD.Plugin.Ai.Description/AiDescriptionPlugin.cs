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
using SkyCD.Plugin.Ai.Description.Exceptions;
using SkyCD.Plugin.Ai.Description.Models;
using SkyCD.Plugin.Ai.Description.Sources;

namespace SkyCD.Plugin.Ai.Description;

public sealed partial class AiDescriptionPlugin : IDescriptionGeneratorCapability, IDescriptionGenerationPlanner,
    IPluginConfigurationCapability, IAiTextGenerationCapability, IAiGenerationCapability, IPluginLoggerConsumer
{
    public static readonly string PluginVersion = typeof(AiDescriptionPlugin).Assembly
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion.Split('+', 2)[0];
    private readonly string configurationPath;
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
        this.configurationPath = configurationPath;
        this.generate = generate;
        service = new AcpDescriptionService(logger);
        this.agentDownloadClient = agentDownloadClient ?? AgentDownloads;
        this.registryClient = registryClient ?? RegistryDownloads;
    }

    public void InitializeLogger(IPluginLogger hostLogger) => logger.Initialize(hostLogger);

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

    public IReadOnlyList<AiTextTarget> GetTargets()
    {
        var plan = GetPlan();
        if (!plan.IsEnabled)
        {
            return [];
        }
        return [new AiTextTarget(TextTargetId(plan.ProviderName, plan.Model), $"{plan.ProviderName} · ACP",
            plan.ProcessingDestination)];
    }

    public async Task<string> GenerateTextAsync(AiTextRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var options = await LoadOptionsAsync(cancellationToken);
        if (request.TargetId != TextTargetId(Path.GetFileName(options.Executable), options.Model))
        {
            throw new DescriptionAgentException("the selected text-generation agent is no longer configured");
        }
        return await service.GenerateTextAsync(options, request, cancellationToken);
    }

    IReadOnlyList<AiGenerationTarget> IAiGenerationApi.GetTargets()
    {
        var plan = GetPlan();
        if (!plan.IsEnabled)
        {
            return [];
        }

        var mediaTypes = new List<string> { "text/plain" };
        if (plan.ContextOptions.Images)
        {
            mediaTypes.Add("image/*");
        }

        if (plan.ContextOptions.Audio)
        {
            mediaTypes.Add("audio/*");
        }

        return [new(TextTargetId(plan.ProviderName, plan.Model), $"{plan.ProviderName} · ACP",
            plan.ProcessingDestination, mediaTypes, ["text/plain"])];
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
            var info = new FileInfo(configurationPath);
            if (!info.Exists)
            {
                return Unavailable("configuration is missing");
            }
            if (info.Length > 65536)
            {
                return Unavailable("configuration exceeds 64 KiB");
            }

            var options = JsonSerializer.Deserialize<DescriptionAgentOptions>(File.ReadAllText(configurationPath),
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true, MaxDepth = 16 });
            if (options is null)
            {
                return Unavailable("configuration is invalid");
            }

            var providerName = string.IsNullOrWhiteSpace(options.Executable)
                ? "ACP agent"
                : Path.GetFileName(options.Executable);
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

    private async Task<DescriptionAgentOptions> LoadOptionsAsync(CancellationToken cancellationToken)
    {
        var info = new FileInfo(configurationPath);
        if (!info.Exists || info.Length > 65536) throw new DescriptionAgentException("configuration is missing or exceeds 64 KiB");
        var options = JsonSerializer.Deserialize<DescriptionAgentOptions>(await File.ReadAllTextAsync(configurationPath, cancellationToken),
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true, MaxDepth = 16 })
            ?? throw new DescriptionAgentException("configuration is invalid");
        options.Validate();
        return options;
    }
}
