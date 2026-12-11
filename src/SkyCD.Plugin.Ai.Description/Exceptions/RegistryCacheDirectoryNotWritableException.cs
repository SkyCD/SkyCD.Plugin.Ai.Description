namespace SkyCD.Plugin.Ai.Description.Exceptions;

public sealed class RegistryCacheDirectoryNotWritableException(string directory, string detail) : AcpRegistryException($"the ACP registry cache directory '{directory}' is not writable: {detail}");
