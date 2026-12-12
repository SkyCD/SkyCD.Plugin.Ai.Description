using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using SkyCD.Plugin.Ai.Description.Views;
using SkyCD.SDK.Capabilities.Configuration;
using SkyCD.UI.Localization;

namespace SkyCD.Plugin.Ai.Description;

public sealed partial class AiDescriptionPlugin
{
    /// <summary>Configuration page that selects and manages the ACP agent.</summary>
    public const string AgentsConfigurationId = "acp";

    internal Task<Models.AcpConnectionCheck> CheckAgentConnectionAsync(
        Models.AcpAgentChoice agent, string? methodId, CancellationToken cancellationToken)
        => service.CheckConnectionAsync(CreateConnectionOptions(agent, methodId), cancellationToken);

    internal Task<bool> LogoutAgentAsync(Models.AcpAgentChoice agent, CancellationToken cancellationToken)
        => service.LogoutAsync(CreateConnectionOptions(agent, null), cancellationToken);

    internal bool CanOpenLoginTerminal(Models.AcpAgentChoice agent)
        => agent.Executable is { } executable && Sources.AcpLoginTerminal.IsAvailable(executable);

    internal Task<bool> OpenLoginTerminalAsync(Models.AcpAgentChoice agent, Models.AcpAuthenticationMethod method,
        CancellationToken cancellationToken)
        => Sources.AcpLoginTerminal.RunAsync(CreateConnectionOptions(agent, null), method, cancellationToken);

    private Models.DescriptionAgentOptions CreateConnectionOptions(Models.AcpAgentChoice agent, string? methodId)
    {
        var executable = agent.Executable ?? throw new Exceptions.AcpExecutableNotSelectedException();
        var configured = ReadAgentSettings();
        var options = SameExecutable(executable, configured.Executable) && agent.Arguments.SequenceEqual(configured.Arguments)
            ? configured
            : new Models.DescriptionAgentOptions { Executable = executable, Arguments = agent.Arguments };
        return options with
        {
            Enabled = true,
            AuthMethodId = methodId,
            TimeoutSeconds = methodId is null ? options.TimeoutSeconds : 300
        };
    }

    internal string LoginText(string key, string fallback)
    {
        var text = translations?.Get(key);
        return string.IsNullOrWhiteSpace(text) || text == key ? fallback : text;
    }

    /// <inheritdoc />
    public IReadOnlyList<PluginConfigurationDescriptor> Configurations =>
        [new(AgentsConfigurationId, LocalizationService.Current.Get(UiKeys.AcpAgents),
            Group: LocalizationService.Current.Get(UiKeys.AiGroup), Order: -20)];

    /// <inheritdoc />
    public Task<PluginConfigurationPage> CreatePageAsync(PluginConfigurationRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();
        if (!request.ConfigurationId.Equals(AgentsConfigurationId, StringComparison.OrdinalIgnoreCase))
        {
            var error = $"Unsupported configuration '{request.ConfigurationId}'.";
            return Task.FromResult(new PluginConfigurationPage(
                () => new TextBlock
                {
                    Text = error,
                    TextWrapping = Avalonia.Media.TextWrapping.Wrap
                },
                _ => Task.FromResult(new PluginConfigurationResult { Success = false, Error = error })));
        }

        var viewModel = new AcpAgentsPageViewModel(this, request.CurrentSettings);
        return Task.FromResult(new PluginConfigurationPage(
            () => new AcpAgentsView(viewModel),
            token =>
            {
                token.ThrowIfCancellationRequested();
                return Task.FromResult(viewModel.Accept());
            },
            () => viewModel.Dispose()));
    }
}
