namespace SkyCD.Plugin.Ai.Description.Exceptions;

public sealed class AgentOutputLimitExceededException() : DescriptionAgentException("agent output exceeded the configured limit");
