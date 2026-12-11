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

    private sealed class LithuanianTranslations : ITranslationProvider
    {
        public IReadOnlyDictionary<string, string> GetTranslations() => new Dictionary<string, string>();

        public string Format(string key, params object[] arguments) =>
            key == ExceptionTranslationKey.FromType(typeof(RegistryDownloadDirectoryNotWritableException))
                ? string.Format(CultureInfo.InvariantCulture,
                    "Nepavyko rašyti į ACP registro atsisiuntimo aplanką „{0}“.", arguments)
                : key;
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
