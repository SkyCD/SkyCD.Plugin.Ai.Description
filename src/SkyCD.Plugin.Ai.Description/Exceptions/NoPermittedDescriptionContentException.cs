namespace SkyCD.Plugin.Ai.Description.Exceptions;

public sealed class NoPermittedDescriptionContentException() : DescriptionAgentException("no permitted supported content is cached; enable explicit metadata-only inference or extract supported content first");
