using System;
using System.Linq;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using SkyCD.Plugin.Ai.Description.Exceptions;
using SkyCD.SDK.Localization;
using SkyCD.TestSupport;
using SkyCD.SDK.Capabilities.Menu;
using SkyCD.SDK.Capabilities.Networking;
using SkyCD.UI.Localization;
using Xunit;

namespace SkyCD.Plugin.Ai.Description.Tests;

public sealed class AcpCapabilityTests
{
    [Fact]
    public void ConstructorRequiresHttpClientAndSettingsStorage()
    {
        var storage = new FakeSettingsStorage();

        Assert.Throws<System.ArgumentNullException>("httpClient",
            () => new AiDescriptionPlugin("ai-descriptions.json", null, null!, storage));
        Assert.Throws<System.ArgumentNullException>("settingsStorage",
            () => new AiDescriptionPlugin("ai-descriptions.json", null, AcpPluginFixture.DefaultHttpClient, null!));
    }

    [Fact]
    public void DiscoverySeesOnePublicConstructor()
    {
        var constructor = Assert.Single(typeof(AiDescriptionPlugin).GetConstructors());
        Assert.Collection(constructor.GetParameters(),
            parameter => Assert.Equal(typeof(SkyCD.SDK.Services.IPluginDatabaseService), parameter.ParameterType),
            parameter => Assert.Equal(typeof(SkyCD.SDK.Capabilities.Logging.ILogger), parameter.ParameterType),
            parameter => Assert.Equal(typeof(IHttpClient), parameter.ParameterType),
            parameter => Assert.Equal(typeof(ITranslationProvider), parameter.ParameterType));
    }

    [Fact]
    public void RegistryFailureUsesTheLocalizedDirectoryAndKeepsItsCause()
    {
        using var workspace = new TestWorkspace();
        var directory = workspace.Root;
        var plugin = new AiDescriptionPlugin(Path.Combine(directory, "ai-descriptions.json"), null,
            AcpPluginFixture.DefaultHttpClient, new FakeSettingsStorage(), translations: new LithuanianTranslations());
        var underlying = new IOException("Private I/O diagnostic.");
        var failure = new RegistryDownloadDirectoryNotWritableException(directory, underlying);

        Assert.Same(underlying, failure.InnerException);
        Assert.Equal($"Nepavyko rašyti į ACP registro atsisiuntimo aplanką „{directory}“.", plugin.DescribeFailure(failure));
        Assert.DoesNotContain(underlying.Message, plugin.DescribeFailure(failure));
    }

    [Theory]
    [InlineData("en")]
    [InlineData("lt")]
    public void RegistersCatalogsForAllConcreteAcpExceptions(string culture)
    {
        Assert.Single(typeof(AiDescriptionTranslations).GetConstructors());
        var registry = new RecordingRegistry();
        _ = new AiDescriptionTranslations(registry);

        var catalog = Assert.IsType<EmbeddedTranslationCatalog>(registry.Catalog);
        var yaml = Assert.IsType<string>(catalog.GetCatalog(culture));
        var exceptions = typeof(DescriptionAgentException).Assembly.GetTypes()
            .Where(type => !type.IsAbstract && (typeof(DescriptionAgentException).IsAssignableFrom(type) ||
                typeof(AcpRegistryException).IsAssignableFrom(type)));
        Assert.All(exceptions, type =>
        {
            var key = ExceptionTranslationKey.FromType(type);
            Assert.Contains($"{key[(key.LastIndexOf('.') + 1)..]}: ", yaml, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void InstallerFailureUsesItsLocalLabelAndExitCode()
    {
        using var workspace = new TestWorkspace();
        var plugin = new AiDescriptionPlugin(Path.Combine(workspace.Root, "ai-descriptions.json"), null,
            AcpPluginFixture.DefaultHttpClient, new FakeSettingsStorage(), translations: new LithuanianTranslations());
        var failure = new AgentInstallerExitFailureException("npm", 42);

        Assert.Equal("Diegimo programa „npm“ baigė darbą su kodu 42.", plugin.DescribeFailure(failure));
        Assert.Contains("npm exited with code 42", failure.Message, StringComparison.Ordinal);
        Assert.Equal(-32600,
            Assert.IsType<int>(Assert.Single(ExceptionTranslationKey.GetArguments(new AcpRequestFailureException("initialize", -32600)))));
    }

    [Fact]
    public void MissingPlanUsesTheLocalizedSetupFailure()
    {
        using var workspace = new TestWorkspace();
        var plugin = new AiDescriptionPlugin(Path.Combine(workspace.Root, "ai-descriptions.json"), null,
            AcpPluginFixture.DefaultHttpClient, new FakeSettingsStorage(), translations: new LithuanianTranslations());

        Assert.Equal("Prieš generuodami aprašus sukonfigūruokite ACP agentą.", plugin.GetPlan().UnavailableReason);
    }

    private sealed class RecordingRegistry : ITranslationRegistry
    {
        public EmbeddedTranslationCatalog? Catalog { get; private set; }

        public void RegisterCatalog(EmbeddedTranslationCatalog catalog) => Catalog = catalog;
    }

    private sealed class LithuanianTranslations : ITranslationProvider
    {
        public IReadOnlyDictionary<string, string> GetTranslations() => new Dictionary<string, string>();

        public string Format(string key, params object[] arguments) => key switch
        {
            "exceptions.sky_cd.plugin.ai.description.exceptions.registry_download_directory_not_writable_exception" =>
                string.Format(CultureInfo.InvariantCulture, "Nepavyko rašyti į ACP registro atsisiuntimo aplanką „{0}“.", arguments),
            "exceptions.sky_cd.plugin.ai.description.exceptions.agent_installer_exit_failure_exception" =>
                string.Format(CultureInfo.InvariantCulture, "Diegimo programa „{0}“ baigė darbą su kodu {1}.", arguments),
            "exceptions.sky_cd.plugin.ai.description.exceptions.missing_description_configuration_exception" =>
                "Prieš generuodami aprašus sukonfigūruokite ACP agentą.",
            _ => key
        };
    }

    [Fact]
    public void ConfigurationPluginDoesNotContributeMenuItems()
    {
        Assert.False(typeof(IMenuPluginCapability).IsAssignableFrom(typeof(AiDescriptionPlugin)));
    }

    [Fact]
    public void ConfigurationPageJoinsTheArtificialIntelligenceGroup()
    {
        var descriptor = Assert.Single(AcpPluginFixture.Create("ai-descriptions.json", null).Configurations);

        Assert.Equal(LocalizationService.Current.Get(UiKeys.AiGroup), descriptor.Group);
    }
}
