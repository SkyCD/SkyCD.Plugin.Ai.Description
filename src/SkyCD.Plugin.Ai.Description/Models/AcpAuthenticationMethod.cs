using System.Collections.Generic;

namespace SkyCD.Plugin.Ai.Description.Models;

public sealed record AcpAuthenticationMethod(string Id, string Name, string Type, string? Description)
{
    private static readonly IReadOnlyDictionary<string, string> EmptyEnvironment = new Dictionary<string, string>();

    internal IReadOnlyList<string> Arguments { get; init; } = [];
    internal IReadOnlyDictionary<string, string> Environment { get; init; } = EmptyEnvironment;
}
