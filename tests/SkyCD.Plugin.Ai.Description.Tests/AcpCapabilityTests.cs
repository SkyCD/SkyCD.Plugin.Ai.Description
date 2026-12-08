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
            parameter => Assert.Equal(typeof(SkyCD.SDK.Capabilities.Storage.IPluginSettingsStorage), parameter.ParameterType),
            parameter => Assert.Equal(typeof(SkyCD.SDK.Capabilities.Logging.ILogger), parameter.ParameterType),
            parameter => Assert.Equal(typeof(IHttpClient), parameter.ParameterType));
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
