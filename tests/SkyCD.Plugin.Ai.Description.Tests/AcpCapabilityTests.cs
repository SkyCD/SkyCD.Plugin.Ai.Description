using SkyCD.SDK.Capabilities.Menu;
using Xunit;

namespace SkyCD.Plugin.Ai.Description.Tests;

public sealed class AcpCapabilityTests
{
    [Fact]
    public void ConfigurationPluginDoesNotContributeMenuItems()
    {
        Assert.False(typeof(IMenuPluginCapability).IsAssignableFrom(typeof(AiDescriptionPlugin)));
    }
}
