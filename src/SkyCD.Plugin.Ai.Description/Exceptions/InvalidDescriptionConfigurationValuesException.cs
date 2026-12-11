namespace SkyCD.Plugin.Ai.Description.Exceptions;

public sealed class InvalidDescriptionConfigurationValuesException() : DescriptionAgentException("invalid language, prompt, destination or generation limits in configuration");
