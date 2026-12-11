namespace SkyCD.Plugin.Ai.Description.Exceptions;

public sealed class AgentInstallerExitFailureException(string installer, int exitCode) : DescriptionAgentException($"{installer} exited with code {exitCode}");
