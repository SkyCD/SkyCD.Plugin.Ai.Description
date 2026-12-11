namespace SkyCD.Plugin.Ai.Description.Exceptions;

public sealed class UnknownAcpAuthenticationMethodException() : DescriptionAgentException("the configured ACP authentication method is not advertised by this agent");
