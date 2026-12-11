using System;

namespace SkyCD.Plugin.Ai.Description.Exceptions;

public abstract class DescriptionAgentException(string reason) : InvalidOperationException($"AI description unavailable: {reason}");
