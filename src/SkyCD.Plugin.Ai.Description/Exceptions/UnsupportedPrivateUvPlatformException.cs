namespace SkyCD.Plugin.Ai.Description.Exceptions;

public sealed class UnsupportedPrivateUvPlatformException()
    : DescriptionAgentException("the private Python installer is unavailable on this platform");
