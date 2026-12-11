namespace SkyCD.Plugin.Ai.Description.Exceptions;

public sealed class NonPlainTextDescriptionException() : DescriptionAgentException("description output must be plain text");
