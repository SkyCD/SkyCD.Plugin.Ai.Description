namespace SkyCD.Plugin.Ai.Description.Exceptions;

public sealed class AcpOutputClosedException() : DescriptionAgentException("the ACP agent closed its output before completing");
