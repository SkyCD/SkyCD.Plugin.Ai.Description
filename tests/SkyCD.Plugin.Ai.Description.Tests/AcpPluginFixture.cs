using SkyCD.SDK.Services;
using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using SkyCD.SDK.Capabilities.Media;
using SkyCD.SDK.Capabilities.Networking;
using SkyCD.SDK.Capabilities.Storage;
using SkyCD.Plugin.Ai.Description.Models;

namespace SkyCD.Plugin.Ai.Description.Tests;

internal static class AcpPluginFixture
{
    internal static IHttpClient DefaultHttpClient { get; } = new UnexpectedHttpClient();

    internal static AiDescriptionPlugin Create(string configurationPath,
        Func<DescriptionAgentOptions, DescriptionContext, CancellationToken, Task<GeneratedDescription>>? generate,
        IHttpClient? httpClient = null,
        IPluginDocumentService? settingsStorage = null) =>
        new(configurationPath, generate, httpClient ?? DefaultHttpClient, settingsStorage ?? new FakeSettingsStorage());

    private sealed class UnexpectedHttpClient : IHttpClient
    {
        public Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken,
            TimeSpan minimumRequestInterval = default) =>
            throw new InvalidOperationException($"Unexpected HTTP request to {request.RequestUri}.");
    }
}
