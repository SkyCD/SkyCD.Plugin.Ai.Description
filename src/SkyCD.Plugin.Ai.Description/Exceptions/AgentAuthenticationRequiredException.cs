namespace SkyCD.Plugin.Ai.Description.Exceptions;

public sealed class AgentAuthenticationRequiredException(string methods) : DescriptionAgentException($"the agent requires authentication ({methods}); complete its documented sign-in or configure AuthMethodId");
