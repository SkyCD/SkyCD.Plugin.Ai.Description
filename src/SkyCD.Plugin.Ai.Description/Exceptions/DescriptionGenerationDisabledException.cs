namespace SkyCD.Plugin.Ai.Description.Exceptions;

public sealed class DescriptionGenerationDisabledException() : DescriptionAgentException("generation is disabled; enable the configured ACP agent explicitly");
