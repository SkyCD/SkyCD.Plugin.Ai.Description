namespace SkyCD.Plugin.Ai.Description.Exceptions;

public sealed class AgentArchivePathEscapesInstallFolderException() : DescriptionAgentException("the agent archive contains a path outside its install folder");
