namespace SkyCD.Plugin.Ai.Description.Exceptions;

public sealed class OriginalFileChangedDuringAttachmentException() : DescriptionAgentException("the original file changed while it was being attached");
