using System;
using System.Collections.Generic;
using System.Text.Json;
using SkyCD.Plugin.Ai.Description.Models;
using SkyCD.SDK.Capabilities.Media;
using SkyCD.TestSupport;
using Xunit;

namespace SkyCD.Plugin.Ai.Description.Tests;

public sealed class AcpConfigurationMatrixTests
{
    public static IEnumerable<object[]> Configurations()
    {
        foreach (var destination in new[] { "unknown", "local-inference", "cloud" })
            foreach (var enabled in new[] { false, true })
                foreach (var metadataOnly in new[] { false, true })
                    for (var sources = 0; sources < 8; sources++)
                        yield return new object[] { destination, enabled, metadataOnly, sources };
    }

    [Theory]
    [MemberData(nameof(Configurations))]
    public void SavedAgentSettingsDriveThePlan(string destination, bool enabled, bool metadataOnly, int sources)
    {
        using var workspace = new TestWorkspace();
        var options = new DescriptionAgentOptions
        {
            Enabled = enabled,
            Executable = Environment.ProcessPath!,
            Model = "test-model",
            ProcessingDestination = destination,
            AllowMetadataOnlyInference = metadataOnly,
            Sources = new DescriptionContextOptions(Text: (sources & 1) != 0,
                Images: (sources & 2) != 0, Audio: (sources & 4) != 0)
        };
        var path = workspace.CreateFile("ai-descriptions.json", JsonSerializer.Serialize(options));
        var plugin = new AiDescriptionPlugin(path, (_, _, _) => throw new InvalidOperationException());

        var plan = plugin.GetPlan();

        Assert.Equal(enabled, plan.IsEnabled);
        Assert.Equal(options.Model, plan.Model);
        Assert.Equal(destination, plan.ProcessingDestination);
        Assert.Equal(options.Sources, plan.ContextOptions);
    }
}
