namespace SkyCD.Plugin.Ai.Description.Exceptions;

public sealed class MissingAgentSessionIdException() : DescriptionAgentException("the agent returned no session identity");
