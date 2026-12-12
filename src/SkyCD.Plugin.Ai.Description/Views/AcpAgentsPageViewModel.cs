using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using SkyCD.Plugin.Ai.Description.Models;
using SkyCD.SDK.Capabilities.Configuration;
using SkyCD.UI.Localization;

namespace SkyCD.Plugin.Ai.Description.Views;

/// <summary>
/// Selects the installed ACP agent that generates descriptions, with registry browsing, install,
/// update, uninstall and manual executable location. Accepting persists an explicitly chosen agent.
/// </summary>
public sealed partial class AcpAgentsPageViewModel : ObservableObject, IDisposable
{
    private readonly Func<AcpAgentSettings> readSettings;
    private readonly Func<CancellationToken, Task> refreshRegistry;
    private readonly Func<string, CancellationToken, Task<AcpAgentChoice>> installAgent;
    private readonly Func<string, CancellationToken, Task<AcpAgentChoice>> updateAgent;
    private readonly Action<string> uninstallAgent;
    private readonly Action<AcpAgentChoice, bool> saveAgentSettings;
    private readonly Func<Exception, string> describeFailure;
    private readonly IReadOnlyDictionary<string, string?> currentSettings;
    private readonly CancellationTokenSource lifetime = new();
    private readonly AiDescriptionPlugin? plugin;
    private AcpAgentSettings? initialSettings;
    private bool explicitlySelectedAcpAgent;
    private bool started;

    public AcpAgentsPageViewModel(AiDescriptionPlugin plugin,
        IReadOnlyDictionary<string, string?> currentSettings)
        : this(plugin.GetAgentSettings, plugin.RefreshRegistryAsync, plugin.InstallAgentAsync,
            plugin.UpdateAgentAsync, plugin.UninstallAgent, plugin.SaveAgentSettings, currentSettings, plugin.DescribeFailure, plugin)
    {
    }

    internal AcpAgentsPageViewModel(Func<AcpAgentSettings> readSettings,
        Func<CancellationToken, Task> refreshRegistry,
        Func<string, CancellationToken, Task<AcpAgentChoice>> installAgent,
        Func<string, CancellationToken, Task<AcpAgentChoice>> updateAgent,
        Action<string> uninstallAgent,
        Action<AcpAgentChoice, bool> saveAgentSettings,
        IReadOnlyDictionary<string, string?> currentSettings,
        Func<Exception, string>? describeFailure = null, AiDescriptionPlugin? plugin = null)
    {
        this.plugin = plugin;
        this.readSettings = readSettings ?? throw new ArgumentNullException(nameof(readSettings));
        this.refreshRegistry = refreshRegistry ?? throw new ArgumentNullException(nameof(refreshRegistry));
        this.installAgent = installAgent ?? throw new ArgumentNullException(nameof(installAgent));
        this.updateAgent = updateAgent ?? throw new ArgumentNullException(nameof(updateAgent));
        this.uninstallAgent = uninstallAgent ?? throw new ArgumentNullException(nameof(uninstallAgent));
        this.saveAgentSettings = saveAgentSettings ?? throw new ArgumentNullException(nameof(saveAgentSettings));
        this.currentSettings = currentSettings ?? new Dictionary<string, string?>();
        this.describeFailure = describeFailure ?? (static exception => exception.Message);
    }

    public ObservableCollection<AcpAgentChoice> AcpAgents { get; } = [];

    public bool CanChooseAcpAgent => initialSettings is not null && !IsAcpLoading;
    public IReadOnlyList<AcpAgentChoice> InstalledAcpAgents { get; private set; } = [];
    public IReadOnlyList<AcpAgentChoice> AvailableAcpAgents { get; private set; } = [];
    public bool HasInstalledAcpAgents => InstalledAcpAgents.Count != 0;
    public bool HasAvailableAcpAgents => AvailableAcpAgents.Count != 0;
    public bool HasNoMatchingAcpAgents => !HasInstalledAcpAgents && !HasAvailableAcpAgents;

    public AcpAgentChoice? AcpCardAgent => explicitlySelectedAcpAgent || initialSettings?.IsGenerationEnabled == true
        ? SelectedAcpAgent : null;
    public bool HasAcpRegistryStatus => !string.IsNullOrWhiteSpace(AcpRegistryStatus);
    public bool HasAcpAlert => !string.IsNullOrWhiteSpace(AcpAlertMessage);
    public string AcpLoadingLabel => AcpOperationLabel ?? LocalizationService.Current.Get(UiKeys.LoadingAcpAgents);

    [ObservableProperty]
    private AcpAgentChoice? selectedAcpAgent;
    [ObservableProperty] private string acpSearchText = string.Empty;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAcpRegistryStatus))]
    private string? acpRegistryStatus;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAcpAlert))]
    private string? acpAlertMessage;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AcpLoadingLabel))]
    private string? acpOperationLabel;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanChooseAcpAgent))]
    private bool isAcpLoading;

    /// <summary>Browses the registry once and loads the local agent snapshot; safe to call repeatedly.</summary>
    public async Task InitializeAsync()
    {
        if (started)
        {
            return;
        }

        started = true;
        IsAcpLoading = true;
        try
        {
            await RefreshRegistryOnOpenAsync(lifetime.Token);
            await ReadAcpSettingsAsync(preserveSelection: false, lifetime.Token);
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested)
        {
            // Closing Options cancels background work.
        }
        finally
        {
            IsAcpLoading = false;
        }
    }

    /// <summary>Persists an explicitly chosen agent; a change of selection enables generation.</summary>
    public PluginConfigurationResult Accept()
    {
        if (IsAcpLoading && AcpOperationLabel is not null)
        {
            return new PluginConfigurationResult { Success = false, Error = AcpLoadingLabel };
        }

        AcpAlertMessage = null;
        if (initialSettings is not { } initial || SelectedAcpAgent is not { } selected ||
            (!explicitlySelectedAcpAgent && Equals(initial.SelectedAgent, selected)))
        {
            return new PluginConfigurationResult { Success = true, Settings = currentSettings };
        }

        if (!selected.IsInstalled)
        {
            AcpAlertMessage = LocalizationService.Current.Get(UiKeys.ChooseInstalledAcpAgent);
            return new PluginConfigurationResult { Success = false, Error = AcpAlertMessage };
        }

        try
        {
            saveAgentSettings(selected, explicitlySelectedAcpAgent);
            return new PluginConfigurationResult { Success = true, Settings = currentSettings };
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException
                                               or UnauthorizedAccessException or JsonException)
        {
            AcpAlertMessage = LocalizationService.Current.Format(UiKeys.AcpSettingsSaveError, describeFailure(exception));
            return new PluginConfigurationResult { Success = false, Error = AcpAlertMessage };
        }
    }

    public Task<string?> InstallAcpAgentAsync(AcpAgentChoice agent, CancellationToken cancellationToken)
        => ChangeManagedAgentAsync(agent, AcpAgentOperation.Install, cancellationToken);

    public Task<string?> UpdateAcpAgentAsync(AcpAgentChoice agent, CancellationToken cancellationToken)
        => ChangeManagedAgentAsync(agent, AcpAgentOperation.Update, cancellationToken);

    public Task<string?> UninstallAcpAgentAsync(AcpAgentChoice agent, CancellationToken cancellationToken)
        => ChangeManagedAgentAsync(agent, AcpAgentOperation.Uninstall, cancellationToken);

    private readonly Dictionary<string, string> loginButtonLabels = new(StringComparer.Ordinal);

    public string LoginLabel => LoginText("acpLogin", "Login");
    public IReadOnlyDictionary<string, string> LoginButtonLabels { get; private set; } =
        new Dictionary<string, string>();

    internal static string AgentLoginKey(AcpAgentChoice agent)
        => string.Join('\0', new[] { agent.Executable ?? string.Empty }.Concat(agent.Arguments));

    internal string LoginText(string key, string fallback) => plugin?.LoginText(key, fallback) ?? fallback;

    internal async Task LoginAsync(AcpAgentChoice agent, bool offerLogout,
        Func<IReadOnlyList<AcpAuthenticationMethod>, Task<AcpAuthenticationMethod?>> chooseMethod,
        Func<AcpAuthenticationMethod, Task<bool>> confirmTerminal, Func<Task<bool>> confirmLogout)
    {
        if (plugin is null || !CanChooseAcpAgent || !agent.IsInstalled) return;

        var token = Lifetime;
        AcpAlertMessage = null;
        AcpOperationLabel = LoginText("acpCheckingLogin", "Checking agent sign-in…");
        IsAcpLoading = true;
        try
        {
            var check = await plugin.CheckAgentConnectionAsync(agent, null, token);
            UpdateLoginLabel(agent, check);
            if (check.SessionOpened)
            {
                if (!offerLogout || !IsSignedIn(check)) return;
                if (check.CanLogout && !await confirmLogout()) return;

                if (!check.CanLogout || !await plugin.LogoutAgentAsync(agent, token))
                {
                    AcpAlertMessage = LoginText("message.options.acp_logout_external",
                        "Sign out using the agent’s own controls, then click the login button again.");
                    return;
                }

                if (loginButtonLabels.Remove(AgentLoginKey(agent)))
                    NotifyLoginButtonLabelsChanged();
                var afterLogout = await plugin.CheckAgentConnectionAsync(agent, null, token);
                UpdateLoginLabel(agent, afterLogout);
                return;
            }

            var methods = check.Methods.Where(method => method.Type == "agent" ||
                (method.Type == "terminal" && plugin.CanOpenLoginTerminal(agent))).ToArray();
            if (methods.Length == 0)
            {
                AcpAlertMessage = LoginText("acpNoSupportedLogin", "Sign-in is required. This agent offers no sign-in method SkyCD can start.");
                return;
            }

            var selected = methods.Length == 1 ? methods[0] : await chooseMethod(methods);
            if (selected is null) return;

            if (selected.Type == "terminal")
            {
                if (!await confirmTerminal(selected)) return;
                AcpOperationLabel = LoginText("acpSigningIn", "Waiting for agent sign-in…");
                if (!await plugin.OpenLoginTerminalAsync(agent, selected, token))
                {
                    AcpAlertMessage = LoginText("message.options.acp_sign_in_incomplete", "The agent did not complete sign-in.");
                    return;
                }

                check = await plugin.CheckAgentConnectionAsync(agent, null, token);
            }
            else
            {
                AcpOperationLabel = LoginText("acpSigningIn", "Waiting for agent sign-in…");
                check = await plugin.CheckAgentConnectionAsync(agent, selected.Id, token);
            }

            UpdateLoginLabel(agent, check, signedIn: check.SessionOpened);
            if (!check.SessionOpened)
                AcpAlertMessage = LoginText("message.options.acp_sign_in_incomplete", "The agent did not complete sign-in.");
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            AcpAlertMessage = exception is Exceptions.DescriptionAgentException
                ? describeFailure(exception)
                : LoginText("acpLoginFailed", "SkyCD could not check this agent’s sign-in.");
        }
        finally
        {
            AcpOperationLabel = null;
            IsAcpLoading = false;
        }
    }

    private static bool IsSignedIn(AcpConnectionCheck check) =>
        check.SessionOpened && (check.AuthState == "authenticated" ||
            (check.AuthState != "not_required" && (check.Methods.Count != 0 || check.CanLogout)));

    private void UpdateLoginLabel(AcpAgentChoice agent, AcpConnectionCheck check, bool signedIn = false)
    {
        var key = AgentLoginKey(agent);
        if (signedIn || IsSignedIn(check))
            loginButtonLabels[key] = LoginText("window.options.acp_login.signed_in", "Signed in");
        else if (check.SessionOpened)
            loginButtonLabels[key] = LoginText("window.options.acp_login.ready", "Ready");
        else
            loginButtonLabels.Remove(key);
        NotifyLoginButtonLabelsChanged();
    }

    private void NotifyLoginButtonLabelsChanged()
    {
        LoginButtonLabels = new Dictionary<string, string>(loginButtonLabels, StringComparer.Ordinal);
        OnPropertyChanged(nameof(LoginButtonLabels));
    }

    public CancellationToken Lifetime => lifetime.Token;

    private enum AcpAgentOperation { Install, Update, Uninstall }

    partial void OnAcpSearchTextChanged(string value) => NotifyAcpAgentListsChanged();

    private void NotifyAcpAgentListsChanged()
    {
        var search = AcpSearchText.Trim();
        var matching = AcpAgents.Where(agent => agent.Name.Contains(search, StringComparison.CurrentCultureIgnoreCase) ||
            agent.Description?.Contains(search, StringComparison.CurrentCultureIgnoreCase) == true).ToArray();
        InstalledAcpAgents = matching.Where(agent => agent.IsInstalled || agent.IsManaged).ToArray();
        AvailableAcpAgents = matching.Where(agent => !agent.IsInstalled && !agent.IsManaged).ToArray();
        OnPropertyChanged(nameof(InstalledAcpAgents));
        OnPropertyChanged(nameof(AvailableAcpAgents));
        OnPropertyChanged(nameof(HasInstalledAcpAgents));
        OnPropertyChanged(nameof(HasAvailableAcpAgents));
        OnPropertyChanged(nameof(HasNoMatchingAcpAgents));
    }

    private async Task RefreshRegistryOnOpenAsync(CancellationToken cancellationToken)
    {
        try
        {
            await refreshRegistry(cancellationToken);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested &&
            exception is HttpRequestException or IOException or UnauthorizedAccessException
                or InvalidOperationException or OperationCanceledException)
        {
            AcpAlertMessage = LocalizationService.Current.Format(UiKeys.AcpRegistryDownloadError, describeFailure(exception));
        }
    }

    private async Task<string?> ChangeManagedAgentAsync(AcpAgentChoice agent, AcpAgentOperation operation,
        CancellationToken cancellationToken)
    {
        if (IsAcpLoading || agent.RegistryId is not { } id)
        {
            return null;
        }

        var (allowed, progressKey, errorKey) = operation switch
        {
            AcpAgentOperation.Update => (agent.CanUpdate, UiKeys.UpdatingAcpAgent, UiKeys.AcpAgentUpdateError),
            AcpAgentOperation.Uninstall => (agent.IsManaged, UiKeys.UninstallingAcpAgent, UiKeys.AcpAgentUninstallError),
            _ => (agent.CanInstall, UiKeys.InstallingAcpAgent, UiKeys.AcpAgentInstallError)
        };
        if (!allowed)
        {
            return null;
        }

        IsAcpLoading = true;
        AcpOperationLabel = LocalizationService.Current.Format(progressKey, agent.Name);
        AcpAlertMessage = null;
        try
        {
            var wasPending = explicitlySelectedAcpAgent && SelectedAcpAgent?.RegistryId == id;
            AcpAgentChoice? installed = null;
            if (operation == AcpAgentOperation.Uninstall)
                await Task.Run(() => uninstallAgent(id), cancellationToken);
            else if (operation == AcpAgentOperation.Update)
                installed = await Task.Run(() => updateAgent(id, cancellationToken), cancellationToken);
            else
                installed = await Task.Run(() => installAgent(id, cancellationToken), cancellationToken);

            if (loginButtonLabels.Remove(AgentLoginKey(agent)))
                NotifyLoginButtonLabelsChanged();
            if (wasPending) explicitlySelectedAcpAgent = false;
            await ReadAcpSettingsAsync(preserveSelection: true, cancellationToken, replacedRegistryId: id);
            if (installed is not null && (operation == AcpAgentOperation.Install || wasPending))
                SelectAcpAgent(AcpAgents.FirstOrDefault(candidate => candidate.RegistryId == id && candidate.IsInstalled) ?? installed);
            return null;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return null;
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or InvalidDataException or
            UnauthorizedAccessException or InvalidOperationException or OperationCanceledException or JsonException or
            ArgumentException or NotSupportedException or System.ComponentModel.Win32Exception)
        {
            return LocalizationService.Current.Format(errorKey, describeFailure(exception));
        }
        finally
        {
            AcpOperationLabel = null;
            IsAcpLoading = false;
        }
    }

    private async Task ReadAcpSettingsAsync(bool preserveSelection, CancellationToken cancellationToken,
        string? replacedRegistryId = null)
    {
        try
        {
            var settings = await Task.Run(readSettings, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            var pending = preserveSelection && SelectedAcpAgent is { } current &&
                (replacedRegistryId is null || current.RegistryId != replacedRegistryId) &&
                !Equals(SelectedAcpAgent, initialSettings?.SelectedAgent)
                ? SelectedAcpAgent : null;
            initialSettings = settings;
            AcpRegistryStatus = settings.RegistryStatus;

            AcpAgents.Clear();
            foreach (var agent in settings.Agents)
            {
                AcpAgents.Add(agent);
            }

            SelectedAcpAgent = settings.SelectedAgent;
            if (pending?.Executable is { } executable)
            {
                SelectedAcpAgent = AcpAgents.FirstOrDefault(agent => agent.Executable == executable &&
                    agent.Arguments.SequenceEqual(pending.Arguments));
                if (SelectedAcpAgent is null)
                {
                    AcpAgents.Add(pending);
                    SelectedAcpAgent = pending;
                }
            }

            NotifyAcpAgentListsChanged();
            OnPropertyChanged(nameof(AcpCardAgent));
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException
                                               or UnauthorizedAccessException or JsonException)
        {
            AcpRegistryStatus = LocalizationService.Current.Format(UiKeys.AcpSettingsLoadError, describeFailure(exception));
        }
    }

    public void ChooseLocalAcpAgent(AcpAgentChoice agent, string path)
    {
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (!string.Equals(Path.GetFileName(path), agent.ExpectedExecutable, comparison) || !File.Exists(path))
        {
            AcpAlertMessage = LocalizationService.Current.Format(UiKeys.AcpFindExecutable, agent.ExpectedExecutable ?? string.Empty);
            return;
        }

        AcpAlertMessage = null;
        var local = agent with { Executable = path, CanInstall = false };
        AcpAgents.Remove(agent);
        AcpAgents.Add(local);
        SelectAcpAgent(local);
        NotifyAcpAgentListsChanged();
    }

    public void SelectAcpAgent(AcpAgentChoice agent)
    {
        explicitlySelectedAcpAgent = true;
        SelectedAcpAgent = agent;
        OnPropertyChanged(nameof(AcpCardAgent));
    }

    public void Dispose()
    {
        try { lifetime.Cancel(); }
        catch (Exception exception) when (exception is ObjectDisposedException) { }
        lifetime.Dispose();
    }
}
