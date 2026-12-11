namespace SkyCD.Plugin.Ai.Description.Exceptions;

public sealed class ArchiveEntrySizeMismatchException() : DescriptionAgentException("the archive entry exceeds its advertised size");
