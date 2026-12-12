using System.Collections.Generic;
using SkyCD.SDK.Localization;

namespace SkyCD.Plugin.Ai.Description.Exceptions;

public sealed class AgentInstallerExitFailureException(string installer, int exitCode) : DescriptionAgentException($"{installer} exited with code {exitCode}"), IExceptionTranslationArguments
{
    public IReadOnlyList<object> TranslationArguments { get; } = [installer, exitCode];
}
