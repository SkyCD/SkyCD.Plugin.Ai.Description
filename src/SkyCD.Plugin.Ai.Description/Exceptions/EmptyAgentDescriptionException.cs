namespace SkyCD.Plugin.Ai.Description.Exceptions;

public sealed class EmptyAgentDescriptionException() : DescriptionAgentException("the agent returned an empty description");
