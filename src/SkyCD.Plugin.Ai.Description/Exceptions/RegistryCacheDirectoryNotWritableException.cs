using System;

namespace SkyCD.Plugin.Ai.Description.Exceptions;

public sealed class RegistryCacheDirectoryNotWritableException : AcpRegistryException
{
    public RegistryCacheDirectoryNotWritableException(string directory, string detail) : this(directory, detail, null)
    {
    }

    internal RegistryCacheDirectoryNotWritableException(string directory, Exception innerException)
        : this(directory, innerException.Message, innerException)
    {
    }

    private RegistryCacheDirectoryNotWritableException(string directory, string detail, Exception? innerException)
        : base($"the ACP registry cache directory '{directory}' is not writable: {detail}", innerException)
    {
        Directory = directory;
    }

    public string Directory { get; }
}
