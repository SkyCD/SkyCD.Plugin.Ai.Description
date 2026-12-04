using System;
using SkyCD.SDK.Capabilities.Logging;

namespace SkyCD.Plugin.Ai.Description.Sources;

/// <summary>Delivers log calls to the host logger that arrives after the consuming service is constructed.</summary>
internal sealed class ForwardingPluginLogger : IPluginLogger
{
    private IPluginLogger? target;

    public void Initialize(IPluginLogger logger) => target = logger ?? throw new ArgumentNullException(nameof(logger));

    public PluginLogLevel MinimumLevel => target?.MinimumLevel ?? PluginLogLevel.None;

    public bool IsEnabled(PluginLogLevel level) => target?.IsEnabled(level) == true;

    public void Log(PluginLogLevel level, string message) => target?.Log(level, message);
}
