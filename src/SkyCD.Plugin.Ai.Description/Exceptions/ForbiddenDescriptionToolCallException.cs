namespace SkyCD.Plugin.Ai.Description.Exceptions;

public sealed class ForbiddenDescriptionToolCallException() : DescriptionAgentException("agent tool calls are forbidden in description sessions except reads of the attached original file");
