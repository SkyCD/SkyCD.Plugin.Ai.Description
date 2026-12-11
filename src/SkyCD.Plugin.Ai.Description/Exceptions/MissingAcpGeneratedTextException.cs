namespace SkyCD.Plugin.Ai.Description.Exceptions;

public sealed class MissingAcpGeneratedTextException() : DescriptionAgentException("the ACP agent did not return generated text");
