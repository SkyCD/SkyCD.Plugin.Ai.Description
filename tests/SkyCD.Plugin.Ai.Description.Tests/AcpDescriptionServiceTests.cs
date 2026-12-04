using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using SkyCD.SDK.Capabilities.Logging;
using SkyCD.SDK.Capabilities.Media;
using SkyCD.Plugin.Ai.Description.Models;
using SkyCD.Plugin.Ai.Description.Sources;
using SkyCD.TestSupport;
using Xunit;

namespace SkyCD.Plugin.Ai.Description.Tests;

public sealed class AcpDescriptionServiceTests
{
    [Fact]
    public async Task ConstructionTimeLoggerReceivesRequestOutcomes()
    {
        using var workspace = new TestWorkspace();
        var logger = new RecordingLogger();
        var service = new AcpDescriptionService(logger);
        var options = new DescriptionAgentOptions
        {
            Enabled = true,
            Executable = workspace.CreateFile("agent", []),
            MaxOutputCharacters = 100
        };

        await Assert.ThrowsAnyAsync<Exception>(() => service.GenerateAsync(options,
            new DescriptionContext("entry", "source", "context", new(Text: true), []), CancellationToken.None));

        Assert.Contains("Starting an ACP agent request.", logger.Messages);
        Assert.Contains(logger.Messages,
            message => message.StartsWith("The ACP agent request failed", StringComparison.Ordinal));
    }

    [Fact]
    public void ForwardingLoggerDefersToTheHostLoggerArrivingLater()
    {
        var forwarding = new ForwardingPluginLogger();
        Assert.False(forwarding.IsEnabled(PluginLogLevel.Debug));

        var host = new RecordingLogger();
        forwarding.Initialize(host);
        forwarding.Log(PluginLogLevel.Debug, "forwarded");

        Assert.True(forwarding.IsEnabled(PluginLogLevel.Debug));
        Assert.Equal(["forwarded"], host.Messages);
    }

    private sealed class RecordingLogger : IPluginLogger
    {
        public List<string> Messages { get; } = [];

        public PluginLogLevel MinimumLevel => PluginLogLevel.Trace;

        public bool IsEnabled(PluginLogLevel level) => true;

        public void Log(PluginLogLevel level, string message) => Messages.Add(message);
    }
}
