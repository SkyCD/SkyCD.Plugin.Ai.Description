namespace SkyCD.Plugin.Ai.Description.Exceptions;

public sealed class MissingNpmAgentLaunchScriptException() : DescriptionAgentException("the npm package did not provide a JavaScript ACP launch script");
