using System;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using SkyCD.Plugin.Ai.Description.Models;
using SkyCD.UI.Controls.Dialogs;
using SkyCD.UI.Localization;

namespace SkyCD.Plugin.Ai.Description.Views;

public partial class AcpAgentsView : UserControl
{
    public AcpAgentsView()
    {
        InitializeComponent();
        AttachedToVisualTree += (_, _) => _ = InitializeAsync();
    }

    public AcpAgentsView(AcpAgentsPageViewModel viewModel) : this()
    {
        DataContext = viewModel;
    }

    private async Task InitializeAsync()
    {
        if (DataContext is AcpAgentsPageViewModel viewModel)
        {
            await viewModel.InitializeAsync();
        }
    }

    private async void OnBrowseAcpAgentClicked(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not AcpAgentsPageViewModel { CanChooseAcpAgent: true } viewModel ||
            sender is not Button { DataContext: AcpAgentChoice { ExpectedExecutable: { } expected } agent }) return;
        var storage = TopLevel.GetTopLevel(this)?.StorageProvider;
        if (storage is null) return;
        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = LocalizationService.Current.Format(UiKeys.AcpFindExecutable, expected),
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType(expected) { Patterns = [expected] }]
        });
        if (files.FirstOrDefault()?.TryGetLocalPath() is { } path)
            viewModel.ChooseLocalAcpAgent(agent, path);
    }

    private async void OnInstallAcpAgentClicked(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: AcpAgentChoice agent } || DataContext is not AcpAgentsPageViewModel viewModel)
            return;

        var token = viewModel.Lifetime;
        var isUpdate = agent.IsManaged;
        var error = isUpdate
            ? await viewModel.UpdateAcpAgentAsync(agent, token)
            : await viewModel.InstallAcpAgentAsync(agent, token);
        if (token.IsCancellationRequested) return;
        if (error is not null)
        {
            viewModel.AcpAlertMessage = error;
            return;
        }

        if (!isUpdate && viewModel.AcpAgents.FirstOrDefault(candidate =>
                candidate.RegistryId == agent.RegistryId && candidate.IsInstalled) is { } installed)
            await ShowLoginAsync(viewModel, installed, offerLogout: false);
    }

    private async void OnUninstallAcpAgentClicked(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: AcpAgentChoice agent } || DataContext is not AcpAgentsPageViewModel viewModel)
            return;

        var error = await viewModel.UninstallAcpAgentAsync(agent, viewModel.Lifetime);
        if (error is not null) viewModel.AcpAlertMessage = error;
    }

    private async void OnLoginClicked(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: AcpAgentChoice agent } && DataContext is AcpAgentsPageViewModel viewModel)
            await ShowLoginAsync(viewModel, agent, offerLogout: true);
    }

    private Task ShowLoginAsync(AcpAgentsPageViewModel viewModel, AcpAgentChoice agent, bool offerLogout)
    {
        if (TopLevel.GetTopLevel(this) is not Window owner) return Task.CompletedTask;

        string Named(string key, string fallback, string name) =>
            string.Format(viewModel.LoginText(key, fallback), name);

        return viewModel.LoginAsync(agent, offerLogout,
            methods => new AcpLoginMethodDialog(
                Named("dialog.options.acp_login_method.title", "Sign in to {0}", agent.Name),
                viewModel.LoginText("window.options.acp_login.method_prompt", "How would you like to sign in?"),
                methods).ShowDialog<AcpAuthenticationMethod?>(owner),
            method => QuestionDialog.ShowAsync(owner,
                Named("dialog.options.acp_terminal_login.title", "Sign in to {0} in a terminal", agent.Name),
                Named("message.options.acp_terminal_login.prompt", "Open a terminal to sign in using {0}?", method.Name)
                + "\n\n" + string.Format(viewModel.LoginText("message.options.acp_terminal_login.details",
                    "Added arguments: {0}\nAdded environment: {1}"),
                    JsonSerializer.Serialize(method.Arguments), JsonSerializer.Serialize(method.Environment))),
            () => QuestionDialog.ShowAsync(owner,
                Named("dialog.options.acp_logout.title", "Sign out of {0}", agent.Name),
                Named("message.options.acp_logout.prompt", "Sign out of {0}?", agent.Name)));
    }

    private void OnSelectAcpAgentClicked(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: AcpAgentChoice { IsInstalled: true } agent } &&
            DataContext is AcpAgentsPageViewModel { CanChooseAcpAgent: true } viewModel)
            viewModel.SelectAcpAgent(agent);
    }
}
