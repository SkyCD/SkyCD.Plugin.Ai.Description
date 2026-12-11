namespace SkyCD.Plugin.Ai.Description.Exceptions;

public sealed class RegistryDownloadDirectoryNotWritableException(string directory, string detail) : AcpRegistryException($"the ACP registry download directory '{directory}' is not writable: {detail}");
