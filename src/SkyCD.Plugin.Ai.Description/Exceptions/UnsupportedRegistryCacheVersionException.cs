namespace SkyCD.Plugin.Ai.Description.Exceptions;

public sealed class UnsupportedRegistryCacheVersionException() : AcpRegistryException("the cached registry file has an unsupported format version");
