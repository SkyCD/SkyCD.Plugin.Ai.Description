namespace SkyCD.Plugin.Ai.Description.Exceptions;

public sealed class MissingRegistryAgentListException() : AcpRegistryException("the cached registry file has no agent list");
