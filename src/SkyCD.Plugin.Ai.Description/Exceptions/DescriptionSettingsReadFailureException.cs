namespace SkyCD.Plugin.Ai.Description.Exceptions;

public sealed class DescriptionSettingsReadFailureException(string exceptionType) : DescriptionAgentException($"the ACP agent settings could not be read ({exceptionType})");
