using System;
using System.Collections.Generic;
using System.Globalization;
using Avalonia.Data.Converters;
using SkyCD.Plugin.Ai.Description.Models;

namespace SkyCD.Plugin.Ai.Description.Views;

public sealed class AcpAgentLoginLabelConverter : IMultiValueConverter
{
    public object? Convert(IList<object?> values, Type targetType, object? parameter, CultureInfo culture)
    {
        if (values is [AcpAgentChoice agent, IReadOnlyDictionary<string, string> labels, _] &&
            labels.TryGetValue(AcpAgentsPageViewModel.AgentLoginKey(agent), out var label))
            return label;
        return values.Count == 3 ? values[2] as string : null;
    }
}
