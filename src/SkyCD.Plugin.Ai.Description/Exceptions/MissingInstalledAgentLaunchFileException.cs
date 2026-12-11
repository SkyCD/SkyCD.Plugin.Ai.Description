namespace SkyCD.Plugin.Ai.Description.Exceptions;

public sealed class MissingInstalledAgentLaunchFileException() : DescriptionAgentException("the installed agent's launch file could not be found");
