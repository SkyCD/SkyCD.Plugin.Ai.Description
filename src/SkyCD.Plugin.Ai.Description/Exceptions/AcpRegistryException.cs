using System;

namespace SkyCD.Plugin.Ai.Description.Exceptions;

public abstract class AcpRegistryException(string reason) : InvalidOperationException($"ACP registry unavailable: {reason}");
