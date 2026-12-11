namespace SkyCD.Plugin.Ai.Description.Exceptions;

public sealed class EmptyAgentRegistryException() : AcpRegistryException("download contains no supported agents");
