using System;
using SkyCD.Plugin.Ai.Description.Exceptions;
using SkyCD.SDK.Capabilities.AiText;

namespace SkyCD.Plugin.Ai.Description;

/// <summary>
/// Maps the agent's fixed failure messages to the shared machine-readable reason so the
/// Translation test can explain what happened without exposing agent output (issue #2563).
/// </summary>
internal static class AiTextFailures
{
    internal static AiTextGenerationException FromAgentError(DescriptionAgentException exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        return new AiTextGenerationException(Classify(exception.Message), exception.Message, exception);
    }

    internal static AiTextFailureKind Classify(string message) =>
        message.Contains("requires authentication", StringComparison.OrdinalIgnoreCase) ||
        message.Contains("sign-in", StringComparison.OrdinalIgnoreCase) ||
        message.Contains("sign in", StringComparison.OrdinalIgnoreCase)
            ? AiTextFailureKind.AuthenticationRequired
        : message.Contains("could not start", StringComparison.OrdinalIgnoreCase)
            ? AiTextFailureKind.AgentNotStarted
        : message.Contains("timed out", StringComparison.OrdinalIgnoreCase)
            ? AiTextFailureKind.TimedOut
        : message.Contains("no longer configured", StringComparison.OrdinalIgnoreCase)
            ? AiTextFailureKind.TargetUnavailable
        : message.Contains("did not return generated text", StringComparison.OrdinalIgnoreCase) ||
          message.Contains("returned an empty description", StringComparison.OrdinalIgnoreCase)
            ? AiTextFailureKind.EmptyResult
        : AiTextFailureKind.Unknown;
}
