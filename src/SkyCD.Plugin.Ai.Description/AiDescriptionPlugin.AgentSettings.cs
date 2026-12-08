using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using SkyCD.SDK.Capabilities.Media;
using SkyCD.Plugin.Ai.Description.Exceptions;
using SkyCD.Plugin.Ai.Description.Sources;
using SkyCD.Plugin.Ai.Description.Models;

namespace SkyCD.Plugin.Ai.Description;

public sealed partial class AiDescriptionPlugin
{
    public async Task RefreshRegistryAsync(CancellationToken cancellationToken)
    {
        var directory = dataDirectory;
        Directory.CreateDirectory(directory);
        var downloadFolder = Path.Combine(Path.GetTempPath(), "skycd-acp-registry-" + Guid.NewGuid().ToString("N"));
        var temporaryPath = Path.Combine(downloadFolder, AcpAgentRegistry.FileName);
        try
        {
            AcpAgentRegistry registry;
            try
            {
                Directory.CreateDirectory(downloadFolder);
                using var headersDeadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                headersDeadline.CancelAfter(TimeSpan.FromSeconds(20));
                using var request = new HttpRequestMessage(HttpMethod.Get, AcpAgentRegistry.OfficialIndexUrl);
                using var response = await httpClient.SendAsync(request, headersDeadline.Token);
                response.EnsureSuccessStatusCode();
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                deadline.CancelAfter(TimeSpan.FromSeconds(20));
                await using var source = await response.Content.ReadAsStreamAsync(deadline.Token);
                await using (var file = File.Create(temporaryPath))
                {
                    var buffer = new byte[8192];
                    int count;
                    while ((count = await source.ReadAsync(buffer, deadline.Token)) > 0)
                    {
                        if (file.Length + count > AcpAgentRegistry.MaximumBytes)
                            throw new AcpRegistryException("download exceeds the 8 MiB limit");
                        await file.WriteAsync(buffer.AsMemory(0, count), deadline.Token);
                    }
                }

                registry = AcpAgentRegistry.Load(temporaryPath);
                if (registry.Agents.Count == 0)
                    throw new AcpRegistryException("download contains no supported agents");
                cancellationToken.ThrowIfCancellationRequested();
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                throw new AcpRegistryException(
                    $"the ACP registry download directory '{downloadFolder}' is not writable: {exception.Message}");
            }

            // The validated download is published to the cache. Across volumes File.Move falls
            // back to copy and delete, which is acceptable for a cache: a truncated copy fails
            // AcpAgentRegistry.Load and is simply re-downloaded on the next refresh.
            var cachePath = Path.Combine(directory, AcpAgentRegistry.FileName);
            try
            {
                File.Move(temporaryPath, cachePath, overwrite: true);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                throw new AcpRegistryException(
                    $"the ACP registry cache directory '{directory}' is not writable: {exception.Message}");
            }

            try
            {
                await RefreshAgentIconsAsync(registry, directory, cancellationToken);
            }
            catch (Exception exception) when ((exception is IOException or UnauthorizedAccessException) &&
                !cancellationToken.IsCancellationRequested)
            {
                // The registry itself is already published; an icon that cannot be written
                // degrades to the agent card initials instead of failing the refresh.
            }
        }
        finally
        {
            try
            {
                Directory.Delete(downloadFolder, recursive: true);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Best effort: a leftover download folder must not mask the refresh result.
            }
        }
    }

    public AcpAgentSettings GetAgentSettings()
    {
        var options = ReadAgentSettings();
        var directory = dataDirectory;
        var registryPath = Path.Combine(directory, AcpAgentRegistry.FileName);
        List<AcpAgentChoice> agents = [];
        string? status = null;
        var localDirectory = Path.Combine(directory, "acp-agents");
        try
        {
            var searchDirectories = new[] { localDirectory }
                .Concat((System.Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(Path.PathSeparator))
                .Where(Path.IsPathFullyQualified)
                .ToArray();
            foreach (var agent in AcpAgentRegistry.Load(registryPath).Agents)
            {
                var executable = FindExecutable(agent.BinaryCommand, searchDirectories);
                var npmChoice = executable is null ? FindInstalledNpmAgent(agent, searchDirectories) : null;
                var launch = ReadManagedLaunch(localDirectory, agent.Id);
                var choice = (launch is null ? null : ResolveManagedAgent(agent.Id, agent.Name, localDirectory, launch)) ?? npmChoice ??
                    new AcpAgentChoice(agent.Name, executable, agent.BinaryArguments);
                agents.Add(WithRegistryDetails(choice, agent) with { IconPaths = ReadAgentIcon(agent, directory) });
            }
        }
        catch (AcpRegistryException exception)
        {
            status = exception.Message;
        }

        if (Directory.Exists(localDirectory))
        {
            foreach (var receipt in Directory.EnumerateFiles(localDirectory, "*.json"))
            {
                if (ReadUnlistedManagedAgent(receipt, localDirectory) is { } managed &&
                    !agents.Any(agent => agent.RegistryId == managed.RegistryId)) agents.Add(managed);
            }
            foreach (var executable in Directory.EnumerateFiles(localDirectory).Where(IsExecutable))
            {
                if (agents.Any(agent => SameExecutable(agent.Executable, executable))) continue;
                agents.Add(new AcpAgentChoice(Path.GetFileName(executable), executable, []));
            }
        }

        AcpAgentChoice? selected = null;
        if (!string.IsNullOrWhiteSpace(options.Executable))
        {
            selected = agents.FirstOrDefault(agent => SameExecutable(agent.Executable, options.Executable)
                && agent.Arguments.SequenceEqual(options.Arguments));
            if (selected is null)
            {
                var installed = Path.IsPathFullyQualified(options.Executable) && File.Exists(options.Executable);
                selected = new AcpAgentChoice(Path.GetFileName(options.Executable), installed ? options.Executable : null, options.Arguments);
                agents.Insert(0, selected);
            }
        }

        return new AcpAgentSettings(agents, selected, status) { IsGenerationEnabled = options.Enabled };
    }

    public void SaveAgentSettings(AcpAgentChoice agent, bool activate = false)
    {
        lock (settingsLock)
        {
            var options = ReadAgentSettings();
            if (agent.Executable is { } executable)
            {
                if (!Path.IsPathFullyQualified(executable) || !File.Exists(executable))
                    throw new DescriptionAgentException("select an installed ACP executable");
                if (!SameExecutable(executable, options.Executable) || !agent.Arguments.SequenceEqual(options.Arguments)
                    || !string.Equals(agent.Name, options.AgentName, StringComparison.Ordinal)
                    || !string.Equals(agent.RegistryId, options.RegistryId, StringComparison.Ordinal))
                {
                    if (!IsExecutable(executable))
                        throw new DescriptionAgentException("the selected ACP file is not executable");
                    options = options with
                    {
                        AgentName = agent.Name,
                        RegistryId = agent.RegistryId,
                        Executable = executable,
                        Arguments = agent.Arguments,
                        Environment = new Dictionary<string, string>(),
                        AuthMethodId = null,
                        Model = null,
                        ProcessingDestination = "unknown"
                    };
                }
            }
            else
            {
                throw new DescriptionAgentException("select an installed ACP executable");
            }

            if (activate) options = options with { Enabled = true };
            options.ValidateSettings();
            WriteAgentSettings(options);
        }
    }

    private void WriteAgentSettings(DescriptionAgentOptions options) => settingsStore.Save(options);

    private DescriptionAgentOptions ReadAgentSettings() => settingsStore.Load() ?? new DescriptionAgentOptions();

    private static bool SameExecutable(string? first, string second) => string.Equals(first, second,
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    private static string? FindExecutable(string? command, IEnumerable<string> searchDirectories)
    {
        if (command is null) return null;
        if (command.StartsWith("./", StringComparison.Ordinal) || command.StartsWith(".\\", StringComparison.Ordinal))
            command = command[2..];
        if (command.Length == 0 || command is "." or ".." || command.IndexOfAny(['/', '\\', ':']) >= 0 ||
            command.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            return null;
        if (OperatingSystem.IsWindows())
        {
            if (!Path.HasExtension(command)) command += ".exe";
            if (!command.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return null;
        }

        foreach (var directory in searchDirectories)
        {
            var candidate = Path.Combine(directory, command);
            if (File.Exists(candidate) && IsExecutable(candidate))
                return candidate;
        }

        return null;
    }

    private static bool IsExecutable(string path)
    {
        if (OperatingSystem.IsWindows()) return path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
        try
        {
            return (File.GetUnixFileMode(path) &
                (UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute)) != 0;
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }
}
