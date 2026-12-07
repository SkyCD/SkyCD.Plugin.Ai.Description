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

    private sealed class RecordingLogger : ILogger
    {
        public List<string> Messages { get; } = [];

        public PluginLogLevel MinimumLevel => PluginLogLevel.Trace;

        public bool IsEnabled(PluginLogLevel level) => true;

        public void Log(PluginLogLevel level, string message) => Messages.Add(message);
    }
}
