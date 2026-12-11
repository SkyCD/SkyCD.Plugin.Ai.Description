namespace SkyCD.Plugin.Ai.Description.Exceptions;

public sealed class AgentInstallerStartFailureException(string installer) : DescriptionAgentException($"{installer} could not be started");
