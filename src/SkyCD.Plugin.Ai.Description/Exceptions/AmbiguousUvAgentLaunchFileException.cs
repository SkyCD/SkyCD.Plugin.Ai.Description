namespace SkyCD.Plugin.Ai.Description.Exceptions;

public sealed class AmbiguousUvAgentLaunchFileException() : DescriptionAgentException("the uv package did not provide an unambiguous ACP launch file");
