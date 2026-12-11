using System;

namespace SkyCD.Plugin.Ai.Description.Exceptions;

public sealed class RegistryDownloadDirectoryNotWritableException : AcpRegistryException
{
    public RegistryDownloadDirectoryNotWritableException(string directory, string detail) : this(directory, detail, null)
    {
    }

    internal RegistryDownloadDirectoryNotWritableException(string directory, Exception innerException)
        : this(directory, innerException.Message, innerException)
    {
    }

    private RegistryDownloadDirectoryNotWritableException(string directory, string detail, Exception? innerException)
        : base($"the ACP registry download directory '{directory}' is not writable: {detail}", innerException)
    {
        Directory = directory;
    }

    public string Directory { get; }
}
