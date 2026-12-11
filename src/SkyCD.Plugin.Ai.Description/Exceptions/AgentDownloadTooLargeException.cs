namespace SkyCD.Plugin.Ai.Description.Exceptions;

public sealed class AgentDownloadTooLargeException() : DescriptionAgentException("the agent download exceeds 1 GiB");
