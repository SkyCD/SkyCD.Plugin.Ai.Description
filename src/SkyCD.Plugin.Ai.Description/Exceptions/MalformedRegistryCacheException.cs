namespace SkyCD.Plugin.Ai.Description.Exceptions;

public sealed class MalformedRegistryCacheException() : AcpRegistryException("the cached registry file is not valid JSON");
