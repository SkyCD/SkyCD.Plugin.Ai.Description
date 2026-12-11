namespace SkyCD.Plugin.Ai.Description.Exceptions;

public sealed class AcpUpdateSessionMismatchException() : DescriptionAgentException("an ACP update referenced a different session");
