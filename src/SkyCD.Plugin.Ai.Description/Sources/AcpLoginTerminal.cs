using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using SkyCD.Plugin.Ai.Description.Models;

namespace SkyCD.Plugin.Ai.Description.Sources;

internal static class AcpLoginTerminal
{
    internal static bool IsAvailable(string executable) => OperatingSystem.IsWindows()
        ? string.Equals(Path.GetExtension(executable), ".exe", StringComparison.OrdinalIgnoreCase)
        : FindLinuxTerminal() is not null;

    internal static async Task<bool> RunAsync(DescriptionAgentOptions options, AcpAuthenticationMethod method,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!IsAvailable(options.Executable)) return false;

        var start = new ProcessStartInfo { UseShellExecute = false };
        if (OperatingSystem.IsWindows())
        {
            start.FileName = options.Executable;
            foreach (var variable in options.Environment) start.Environment[variable.Key] = variable.Value;
            foreach (var variable in method.Environment) start.Environment[variable.Key] = variable.Value;
            AddAgentArguments(start, options, method);
            return await WaitForExitAsync(start, cancellationToken);
        }

        if (FindLinuxTerminal() is not { } terminal) return false;

        // Terminal launchers can report their own exit code. Record the agent's exit code independently.
        var directory = Directory.CreateTempSubdirectory("skycd-acp-login-");
        try
        {
            var statusPath = Path.Combine(directory.FullName, "status");
            start.FileName = terminal.Executable;
            foreach (var argument in terminal.Arguments) start.ArgumentList.Add(argument);
            foreach (var argument in new[]
            {
                "/bin/sh", "-c", "status=$1; shift; \"$@\"; printf '%s' \"$?\" > \"$status\"",
                "skycd-acp-login", statusPath, "/usr/bin/env", "--"
            })
                start.ArgumentList.Add(argument);

            // The shell passes arguments verbatim. Apply environment overrides only to the agent.
            foreach (var variable in options.Environment) start.ArgumentList.Add($"{variable.Key}={variable.Value}");
            foreach (var variable in method.Environment) start.ArgumentList.Add($"{variable.Key}={variable.Value}");
            start.ArgumentList.Add(options.Executable);
            AddAgentArguments(start, options, method);

            return await WaitForExitAsync(start, cancellationToken) && File.Exists(statusPath)
                && await File.ReadAllTextAsync(statusPath, cancellationToken) == "0";
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private static void AddAgentArguments(ProcessStartInfo start, DescriptionAgentOptions options, AcpAuthenticationMethod method)
    {
        foreach (var argument in options.Arguments) start.ArgumentList.Add(argument);
        foreach (var argument in method.Arguments) start.ArgumentList.Add(argument);
    }

    private static async Task<bool> WaitForExitAsync(ProcessStartInfo start, CancellationToken cancellationToken)
    {
        using var process = Process.Start(start);
        if (process is null) return false;

        try
        {
            await process.WaitForExitAsync(cancellationToken);
            return process.ExitCode == 0;
        }
        catch (OperationCanceledException)
        {
            try { process.Kill(entireProcessTree: true); }
            catch (InvalidOperationException) { }
            throw;
        }
    }

    private static (string Executable, string[] Arguments)? FindLinuxTerminal()
    {
        if (!OperatingSystem.IsLinux()) return null;

        var hasX11 = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY"));
        var hasWayland = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY"));
        if (!hasX11 && !hasWayland) return null;

        var directories = (Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(Path.PathSeparator)
            .Where(Path.IsPathFullyQualified);
        (string Name, string[] Arguments)[] launchers =
        [
            ("gnome-terminal", ["--wait", "--"]),
            ("konsole", ["--nofork", "-e"]),
            ("xfce4-terminal", ["--disable-server", "-x"]),
            ("xterm", ["-e"])
        ];
        foreach (var launcher in launchers)
        {
            if (launcher.Name == "xterm" && !hasX11) continue;
            var executable = directories.Select(directory => Path.Combine(directory, launcher.Name)).FirstOrDefault(File.Exists);
            if (executable is not null) return (executable, launcher.Arguments);
        }
        return null;
    }
}
