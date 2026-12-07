using SkyCD.SDK.Capabilities.Menu;
using SkyCD.UI.Localization;
using Xunit;

namespace SkyCD.Plugin.Ai.Description.Tests;

public sealed class AcpCapabilityTests
{
    [Fact]
    public void ConfigurationPluginDoesNotContributeMenuItems()
    {
        Assert.False(typeof(IMenuPluginCapability).IsAssignableFrom(typeof(AiDescriptionPlugin)));
    }

    [Fact]
    public void ConfigurationPageJoinsTheArtificialIntelligenceGroup()
    {
        var descriptor = Assert.Single(new AiDescriptionPlugin("ai-descriptions.json", null).Configurations);

        Assert.Equal(LocalizationService.Current.Get(UiKeys.AiGroup), descriptor.Group);
    }
}
