namespace SkyCD.Plugin.Ai.Description.Exceptions;

public sealed class InvalidPrivateUvReleaseException()
    : DescriptionAgentException("the latest uv release does not provide a verifiable archive for this platform");
