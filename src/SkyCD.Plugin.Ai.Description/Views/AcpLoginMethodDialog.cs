using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using SkyCD.Plugin.Ai.Description.Models;
using SkyCD.UI.Localization;

namespace SkyCD.Plugin.Ai.Description.Views;

internal sealed class AcpLoginMethodDialog : Window
{
    internal AcpLoginMethodDialog(string title, IReadOnlyList<AcpAuthenticationMethod> methods)
    {
        Title = title;
        Width = 440;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var choices = new ListBox
        {
            ItemsSource = methods.Select(method => new TextBlock { Text = method.Name, TextWrapping = TextWrapping.Wrap }),
            SelectedIndex = 0,
            MaxHeight = 220
        };
        var description = new TextBlock { TextWrapping = TextWrapping.Wrap };
        var ok = new Button { Content = LocalizationService.Current.Get(UiKeys.Ok), IsDefault = true };
        var cancel = new Button { Content = LocalizationService.Current.Get(UiKeys.Cancel), IsCancel = true };
        ok.Classes.Add("text-action");
        cancel.Classes.Add("text-action");

        void UpdateSelection()
        {
            var selected = choices.SelectedIndex;
            ok.IsEnabled = selected >= 0;
            description.Text = selected >= 0 ? methods[selected].Description : null;
            description.IsVisible = !string.IsNullOrWhiteSpace(description.Text);
        }

        choices.SelectionChanged += (_, _) => UpdateSelection();
        UpdateSelection();
        ok.Click += (_, _) =>
        {
            if (choices.SelectedIndex >= 0) Close(methods[choices.SelectedIndex]);
        };
        cancel.Click += (_, _) => Close();
        Opened += (_, _) => choices.Focus();

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Children = { ok, cancel }
        };
        buttons.Bind(StackPanel.SpacingProperty, buttons.GetResourceObservable("SkySpaceSm"));
        var content = new StackPanel { Children = { choices, description, buttons } };
        content.Bind(StackPanel.MarginProperty, content.GetResourceObservable("SkyInsetMd"));
        content.Bind(StackPanel.SpacingProperty, content.GetResourceObservable("SkySpaceMd"));
        Content = content;
    }
}
