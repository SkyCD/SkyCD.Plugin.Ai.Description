using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using SkyCD.Plugin.Ai.Description.Models;
using SkyCD.UI.Localization;

namespace SkyCD.Plugin.Ai.Description.Views;

internal sealed class AcpLoginMethodDialog : Window
{
    internal AcpLoginMethodDialog(string title, string prompt, IReadOnlyList<AcpAuthenticationMethod> methods)
    {
        Title = title;
        Width = 440;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var question = new TextBlock { Text = prompt, TextWrapping = TextWrapping.Wrap };
        var choices = new StackPanel();
        choices.Bind(StackPanel.SpacingProperty, choices.GetResourceObservable("SkySpaceXs"));
        var description = new TextBlock { TextWrapping = TextWrapping.Wrap };
        var ok = new Button { Content = LocalizationService.Current.Get(UiKeys.Ok), IsDefault = true, IsEnabled = false };
        var cancel = new Button { Content = LocalizationService.Current.Get(UiKeys.Cancel), IsCancel = true };
        ok.Classes.Add("text-action");
        cancel.Classes.Add("text-action");

        AcpAuthenticationMethod? selected = null;
        RadioButton? first = null;
        foreach (var method in methods)
        {
            var choice = new RadioButton
            {
                Content = new TextBlock { Text = method.Name, TextWrapping = TextWrapping.Wrap }
            };
            choice.IsCheckedChanged += (_, _) =>
            {
                if (choice.IsChecked != true) return;

                selected = method;
                description.Text = method.Description;
                description.IsVisible = !string.IsNullOrWhiteSpace(method.Description);
                ok.IsEnabled = true;
            };
            choices.Children.Add(choice);
            first ??= choice;
        }

        if (first is not null) first.IsChecked = true;
        ok.Click += (_, _) => Close(selected);
        cancel.Click += (_, _) => Close();
        Opened += (_, _) => first?.Focus();

        var scroll = new ScrollViewer
        {
            Content = choices,
            MaxHeight = 220,
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled
        };

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Children = { ok, cancel }
        };
        buttons.Bind(StackPanel.SpacingProperty, buttons.GetResourceObservable("SkySpaceSm"));
        var content = new StackPanel { Children = { question, scroll, description, buttons } };
        content.Bind(StackPanel.MarginProperty, content.GetResourceObservable("SkyInsetMd"));
        content.Bind(StackPanel.SpacingProperty, content.GetResourceObservable("SkySpaceMd"));
        Content = content;
    }
}
