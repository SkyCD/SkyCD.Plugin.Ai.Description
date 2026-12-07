using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using SkyCD.Plugin.Ai.Description.Models;
using SkyCD.TestSupport;
using Xunit;

namespace SkyCD.Plugin.Ai.Description.Tests;

/// <summary>
/// Issue #2562: translation targets advertise the recognizable registry agent name and icon
/// while the target id stays executable-based so saved selections survive the rename.
/// </summary>
public sealed class AcpTargetAdvertisementTests
{
    [Fact]
    public void SavedAgentNameDrivesTargetDisplayName()
    {
        using var workspace = new TestWorkspace();
        var plugin = OpenPlugin(workspace, new DescriptionAgentOptions
        {
            Enabled = true,
            AgentName = "Gemini CLI",
            RegistryId = "gemini-cli",
            Executable = Environment.ProcessPath!
        });

        var target = Assert.Single(plugin.GetTargets());

        Assert.Equal("Gemini CLI · ACP", target.DisplayName);
        Assert.Null(target.Brand);
        Assert.Null(target.IconPaths);
    }

    [Fact]
    public void TargetIdStaysExecutableBased()
    {
        using var workspace = new TestWorkspace();
        var plugin = OpenPlugin(workspace, new DescriptionAgentOptions
        {
            Enabled = true,
            AgentName = "Gemini CLI",
            RegistryId = "gemini-cli",
            Executable = Environment.ProcessPath!,
            Model = "gemini-2.5-flash"
        });

        var target = Assert.Single(plugin.GetTargets());

        Assert.Equal(Path.GetFileName(Environment.ProcessPath!) + ":gemini-2.5-flash", target.Id);
    }

    [Fact]
    public void LegacySettingsKeepExecutableDisplayName()
    {
        using var workspace = new TestWorkspace();
        var plugin = OpenPlugin(workspace, new DescriptionAgentOptions
        {
            Enabled = true,
            Executable = Environment.ProcessPath!
        });

        var target = Assert.Single(plugin.GetTargets());

        Assert.Equal(Path.GetFileName(Environment.ProcessPath!) + " · ACP", target.DisplayName);
    }

    [Fact]
    public void CachedRegistryIconFlowsToTarget()
    {
        using var workspace = new TestWorkspace();
        var directory = Path.GetDirectoryName(workspace.CreateFile("ai-descriptions.json",
            JsonSerializer.Serialize(new DescriptionAgentOptions
            {
                Enabled = true,
                AgentName = "Gemini CLI",
                RegistryId = "gemini-cli",
                Executable = Environment.ProcessPath!
            })))!;
        workspace.CreateFile("acp-registry.json", RegistryCache);
        Directory.CreateDirectory(Path.Combine(directory, "acp-icons"));
        File.WriteAllText(Path.Combine(directory, "acp-icons", IconReceipt + ".json.svg"), IconSvg);
        var plugin = AcpPluginFixture.Create(Path.Combine(directory, "ai-descriptions.json"),
            (_, _, _) => throw new InvalidOperationException());

        var target = Assert.Single(plugin.GetTargets());

        Assert.Equal(["M0 0h10v10H0z"], target.IconPaths);
    }

    [Fact]
    public void MissingRegistryCacheKeepsNeutralGlyph()
    {
        using var workspace = new TestWorkspace();
        var plugin = OpenPlugin(workspace, new DescriptionAgentOptions
        {
            Enabled = true,
            AgentName = "Autohand",
            RegistryId = "autohand",
            Executable = Environment.ProcessPath!
        });

        var target = Assert.Single(plugin.GetTargets());

        Assert.Null(target.IconPaths);
    }

    [Fact]
    public void SaveAgentSettingsRecordsDisplayName()
    {
        using var workspace = new TestWorkspace();
        var plugin = AcpPluginFixture.Create(workspace.CreateFile("ai-descriptions.json", "{}"),
            (_, _, _) => throw new InvalidOperationException());

        plugin.SaveAgentSettings(
            new AcpAgentChoice("Gemini CLI", Environment.ProcessPath!, []) { RegistryId = "gemini-cli" },
            activate: true);

        Assert.Equal("Gemini CLI · ACP", Assert.Single(plugin.GetTargets()).DisplayName);
        Assert.Equal("Gemini CLI", plugin.GetPlan().ProviderName);
    }

    [Fact]
    public void PlanUsesSavedAgentName()
    {
        using var workspace = new TestWorkspace();
        var plugin = OpenPlugin(workspace, new DescriptionAgentOptions
        {
            Enabled = true,
            AgentName = "Gemini CLI",
            Executable = Environment.ProcessPath!
        });

        Assert.Equal("Gemini CLI", plugin.GetPlan().ProviderName);
    }

    private static AiDescriptionPlugin OpenPlugin(TestWorkspace workspace, DescriptionAgentOptions options) =>
        AcpPluginFixture.Create(workspace.CreateFile("ai-descriptions.json", JsonSerializer.Serialize(options)),
            (_, _, _) => throw new InvalidOperationException());

    private const string RegistryCache = """
        {"version":"1.0","agents":[{"id":"gemini-cli","name":"Gemini CLI","version":"0.2.0","distribution":{"npx":{"package":"@google/gemini-cli"}}}]}
        """;

    private const string IconSvg = """
        <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 10 10"><path d="M0 0h10v10H0z"/></svg>
        """;

    private static string IconReceipt =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("gemini-cli")));
}
