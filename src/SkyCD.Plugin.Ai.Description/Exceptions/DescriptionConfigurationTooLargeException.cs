namespace SkyCD.Plugin.Ai.Description.Exceptions;

public sealed class DescriptionConfigurationTooLargeException() : DescriptionAgentException("configuration exceeds 64 KiB");
