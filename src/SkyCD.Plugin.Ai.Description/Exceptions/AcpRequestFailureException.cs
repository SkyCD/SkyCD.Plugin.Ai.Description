using System.Collections.Generic;
using SkyCD.SDK.Localization;

namespace SkyCD.Plugin.Ai.Description.Exceptions;

public sealed class AcpRequestFailureException(string method, object? code) : DescriptionAgentException($"ACP request '{method}' failed (code {code}); verify agent authentication and configuration"), IExceptionTranslationArguments
{
    public IReadOnlyList<object> TranslationArguments { get; } = code is int number ? [number] : [];
}
