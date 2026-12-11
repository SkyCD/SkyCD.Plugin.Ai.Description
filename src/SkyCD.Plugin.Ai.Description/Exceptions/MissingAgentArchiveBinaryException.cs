namespace SkyCD.Plugin.Ai.Description.Exceptions;

public sealed class MissingAgentArchiveBinaryException(string? command) : DescriptionAgentException($"the archive did not contain {command}");
