namespace SkyCD.Plugin.Ai.Description.Exceptions;

public sealed class InvalidManagedInstallRecordException() : DescriptionAgentException("the install record points outside SkyCD's managed installations");
