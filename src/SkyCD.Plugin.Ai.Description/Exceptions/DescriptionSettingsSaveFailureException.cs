namespace SkyCD.Plugin.Ai.Description.Exceptions;

public sealed class DescriptionSettingsSaveFailureException(string exceptionType) : DescriptionAgentException($"the ACP agent settings could not be saved ({exceptionType})");
