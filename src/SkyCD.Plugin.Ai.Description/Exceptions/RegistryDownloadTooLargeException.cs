namespace SkyCD.Plugin.Ai.Description.Exceptions;

public sealed class RegistryDownloadTooLargeException() : AcpRegistryException("download exceeds the 8 MiB limit");
