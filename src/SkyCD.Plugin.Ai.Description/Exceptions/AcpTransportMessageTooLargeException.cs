namespace SkyCD.Plugin.Ai.Description.Exceptions;

public sealed class AcpTransportMessageTooLargeException() : DescriptionAgentException("an ACP message exceeded the 1 MiB transport limit");
