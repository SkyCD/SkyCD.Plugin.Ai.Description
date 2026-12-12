using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using SkyCD.SDK.Capabilities.Media;
using SkyCD.SDK.Capabilities.Logging;
using SkyCD.SDK.Capabilities.Ai;
using SkyCD.SDK.Capabilities.AiText;
using SkyCD.Plugin.Ai.Description.Exceptions;
using SkyCD.Plugin.Ai.Description.Models;

namespace SkyCD.Plugin.Ai.Description.Sources;

/// <summary>Runs ACP agent requests; the process and its protocol session live only for one request.</summary>
public sealed class AcpDescriptionService
{
    private readonly ILogger? logger;

    public AcpDescriptionService(ILogger? logger = null)
    {
        this.logger = logger;
    }

    public Task<GeneratedDescription> GenerateAsync(DescriptionAgentOptions options, DescriptionContext context,
        CancellationToken cancellationToken) =>
        RunAsync(options, (client, directory, token) => client.DescribeAsync(options, context, directory, token),
            cancellationToken);

    public Task<string> GenerateTextAsync(DescriptionAgentOptions options, AiTextRequest request,
        CancellationToken cancellationToken) =>
        GenerateContentAsync(options,
            new AiGenerationRequest(request.TargetId, request.Instructions, [new AiContent.Text(request.Input)],
                ["text/plain"]), cancellationToken);

    public Task<string> GenerateContentAsync(DescriptionAgentOptions options, AiGenerationRequest request,
        CancellationToken cancellationToken) =>
        RunAsync(options, (client, directory, token) => client.CompleteContentAsync(options, request, directory, token),
            cancellationToken);

    internal Task<AcpConnectionCheck> CheckConnectionAsync(
        DescriptionAgentOptions options, CancellationToken cancellationToken) =>
        RunAsync(options, (client, directory, token) => client.CheckConnectionAsync(options, directory, token,
                AcpLoginTerminal.IsAvailable(options.Executable)),
            cancellationToken);

    internal Task<bool> LogoutAsync(DescriptionAgentOptions options, CancellationToken cancellationToken) =>
        RunAsync(options, (client, _, token) => client.LogoutAsync(options, token), cancellationToken);

    private async Task<TResult> RunAsync<TResult>(DescriptionAgentOptions options,
        Func<AcpDescriptionClient, string, CancellationToken, Task<TResult>> invoke,
        CancellationToken cancellationToken)
    {
        options.Validate();
        var workingDirectory = Path.Combine(Path.GetTempPath(), "skycd-description-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(workingDirectory);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(options.TimeoutSeconds));
        var start = new ProcessStartInfo(options.Executable)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = workingDirectory,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        foreach (var argument in options.Arguments) start.ArgumentList.Add(argument);
        foreach (var pair in options.Environment) start.Environment[pair.Key] = pair.Value;
        var process = new Process { StartInfo = start };
        AcpDescriptionClient? client = null;
        try
        {
            logger?.Log(PluginLogLevel.Debug, "Starting an ACP agent request.");
            if (!process.Start()) throw new AcpExecutableStartFailureException();
            // Drain without retaining or logging stderr: agent output can contain credentials.
            var drain = DrainAsync(process.StandardError, timeout.Token);
            client = new AcpDescriptionClient(process.StandardOutput, process.StandardInput, options.MaxOutputCharacters);
            try
            {
                var result = await invoke(client, workingDirectory, timeout.Token);
                logger?.Log(PluginLogLevel.Debug, "The ACP agent request completed.");
                return result;
            }
            finally
            {
                _ = drain.ContinueWith(task => _ = task.Exception, TaskContinuationOptions.OnlyOnFaulted);
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            logger?.Log(PluginLogLevel.Warning, "The ACP agent request timed out.");
            throw new AcpGenerationTimeoutException();
        }
        catch (OperationCanceledException)
        {
            logger?.Log(PluginLogLevel.Debug, "The ACP agent request was canceled.");
            throw;
        }
        catch (Exception exception)
        {
            if (logger?.IsEnabled(PluginLogLevel.Warning) == true)
            {
                logger.Log(PluginLogLevel.Warning, $"The ACP agent request failed ({exception.GetType().Name}).");
            }

            throw;
        }
        finally
        {
            if (client?.SessionId is { } session && timeout.IsCancellationRequested)
            {
                try
                {
                    await client.SendAsync(new { jsonrpc = "2.0", method = "session/cancel", @params = new { sessionId = session } }, CancellationToken.None)
                        .WaitAsync(TimeSpan.FromMilliseconds(250));
                }
                catch (Exception) { }
            }
            try
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                    await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(2));
                }
            }
            catch (InvalidOperationException) { }
            finally
            {
                process.Dispose();
                await DeleteWorkingDirectoryAsync(workingDirectory);
            }
        }
    }

    private static async Task DeleteWorkingDirectoryAsync(string workingDirectory)
    {
        const int maxAttempts = 20;
        for (var attempt = 1; attempt <= maxAttempts; attempt++)
        {
            try
            {
                Directory.Delete(workingDirectory, recursive: true);
                return;
            }
            catch (DirectoryNotFoundException) { return; }
            catch (IOException) when (attempt < maxAttempts)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(100));
            }
            catch (IOException) { return; }
        }
    }

    private static async Task DrainAsync(TextReader reader, CancellationToken cancellationToken)
    {
        var scratch = new char[1024];
        while (await reader.ReadAsync(scratch.AsMemory(), cancellationToken) > 0) { }
    }
}
