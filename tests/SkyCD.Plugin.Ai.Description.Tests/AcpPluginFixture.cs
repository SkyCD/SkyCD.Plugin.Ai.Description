using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using SkyCD.SDK.Capabilities.Media;
using SkyCD.SDK.Capabilities.Storage;
using SkyCD.Plugin.Ai.Description.Models;

namespace SkyCD.Plugin.Ai.Description.Tests;

internal static class AcpPluginFixture
{
    private static readonly HttpClient DefaultHttpClient = new();

    internal static AiDescriptionPlugin Create(string configurationPath,
        Func<DescriptionAgentOptions, DescriptionContext, CancellationToken, Task<GeneratedDescription>>? generate,
        HttpClient? httpClient = null,
        IPluginSettingsStorage? settingsStorage = null) =>
        new(configurationPath, generate, httpClient ?? DefaultHttpClient, settingsStorage ?? new FakeSettingsStorage());
}
