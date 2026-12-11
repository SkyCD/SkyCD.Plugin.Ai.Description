namespace SkyCD.Plugin.Ai.Description.Exceptions;

public sealed class ExtractedAgentSizeLimitExceededException() : DescriptionAgentException("the extracted agent archive exceeds its size limit");
