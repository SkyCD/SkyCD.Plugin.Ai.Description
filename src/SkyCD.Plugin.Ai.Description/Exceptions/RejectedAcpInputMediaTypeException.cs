namespace SkyCD.Plugin.Ai.Description.Exceptions;

public sealed class RejectedAcpInputMediaTypeException(string mediaType) : DescriptionAgentException($"the ACP agent does not accept '{mediaType}'");
