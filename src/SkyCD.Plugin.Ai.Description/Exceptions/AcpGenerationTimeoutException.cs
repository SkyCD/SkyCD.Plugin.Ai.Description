namespace SkyCD.Plugin.Ai.Description.Exceptions;

public sealed class AcpGenerationTimeoutException() : DescriptionAgentException("the ACP agent timed out; earlier accepted descriptions were retained");
