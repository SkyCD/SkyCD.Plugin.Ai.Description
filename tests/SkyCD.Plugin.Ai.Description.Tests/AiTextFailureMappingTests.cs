using System;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using SkyCD.Plugin.Ai.Description.Exceptions;
using SkyCD.Plugin.Ai.Description.Models;
using SkyCD.SDK.Capabilities.AiText;
using SkyCD.TestSupport;
using Xunit;

namespace SkyCD.Plugin.Ai.Description.Tests;

/// <summary>Issue #2563: agent failures surface a machine-readable reason for the Translation test.</summary>
public sealed class AiTextFailureMappingTests
{
    [Theory]
    [InlineData("the configured ACP executable could not start", AiTextFailureKind.AgentNotStarted)]
    [InlineData("the ACP agent timed out; earlier accepted descriptions were retained", AiTextFailureKind.TimedOut)]
    [InlineData("the selected text-generation agent is no longer configured", AiTextFailureKind.TargetUnavailable)]
    [InlineData("the agent requires authentication (oauth); complete its documented sign-in or configure AuthMethodId",
        AiTextFailureKind.AuthenticationRequired)]
    [InlineData("only agent-managed ACP authentication is supported; complete terminal or other interactive sign-in manually and clear AuthMethodId",
        AiTextFailureKind.AuthenticationRequired)]
    [InlineData("the configured ACP authentication method is not advertised by this agent", AiTextFailureKind.Unknown)]
    [InlineData("the ACP agent did not return generated text", AiTextFailureKind.EmptyResult)]
    [InlineData("the agent returned an empty description", AiTextFailureKind.EmptyResult)]
    [InlineData("the ACP agent closed its output before completing", AiTextFailureKind.Unknown)]
    public void AgentErrorsMapToFailureKinds(string message, AiTextFailureKind kind)
    {
        var cause = new TestDescriptionAgentException(message);
        var failure = AiTextFailures.FromAgentError(cause);

        Assert.Equal(kind, failure.Kind);
        Assert.Same(cause, failure.InnerException);
    }

    [Fact]
    public async Task StaleTargetReportsUnavailable()
    {
        using var workspace = new TestWorkspace();
        var plugin = AcpPluginFixture.Create(workspace.CreateFile("ai-descriptions.json",
            JsonSerializer.Serialize(new DescriptionAgentOptions
            {
                Enabled = true,
                Executable = Environment.ProcessPath!
            })), (_, _, _) => throw new InvalidOperationException());

        var exception = await Assert.ThrowsAsync<AiTextGenerationException>(() =>
            plugin.GenerateTextAsync(new AiTextRequest("stale", "Translate.", "Hello"), CancellationToken.None));

        Assert.Equal(AiTextFailureKind.TargetUnavailable, exception.Kind);
    }
}

file sealed class TestDescriptionAgentException(string reason) : DescriptionAgentException(reason);
