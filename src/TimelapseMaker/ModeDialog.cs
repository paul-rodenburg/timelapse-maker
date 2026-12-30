using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using TimelapseMaker.Core;

namespace TimelapseMaker;

/// <summary>How the photos of new timelines are chosen.</summary>
/// <param name="Minimum">How many photos have to look alike to make a timeline, or null for one timeline with all photos.</param>
public sealed record TimelineMode(int? Minimum);

internal static class ModeDialog
{
    /// <summary>Asks whether all photos go in one timeline, or the app looks for photos that look alike. Returns null when cancelled.</summary>
    public static async Task<TimelineMode?> AskAsync(XamlRoot root, MainViewModel vm)
    {
        if (Shortcuts.DialogIsOpen(root)) return null; // Only one can be open.
        var L = vm.L;
        RadioButton Option(string title, string detail)
        {
            var option = new RadioButton
            {
                GroupName = "TimelineMode",
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Content = new StackPanel
                {
                    Children =
                    {
                        new TextBlock { Text = title },
                        new TextBlock { Text = detail, TextWrapping = TextWrapping.Wrap, Style = (Style)Application.Current.Resources["Help"] },
                    },
                },
            };
            AutomationProperties.SetName(option, $"{title}, {detail}");
            return option;
        }
        RadioButton manual = Option(L.ModeManual, L.ModeManualText), automatic = Option(L.ModeAutomatic, L.ModeAutomaticText);
        var minimum = new NumberBox
        {
            Header = L.MinimumSimilar,
            Description = L.MinimumSimilarHelp,
            Minimum = Grouping.LeastMinimum,
            Maximum = Grouping.MostMinimum,
            Value = vm.App.MinimumSimilar,
            SmallChange = 1,
            LargeChange = 10,
            SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Inline,
            Margin = new(28, 0, 0, 0),
        };
        void Update() => minimum.Visibility = automatic.IsChecked == true ? Visibility.Visible : Visibility.Collapsed; // Only there when it has an effect.
        automatic.Checked += (_, _) => Update();
        automatic.Unchecked += (_, _) => Update();
        (vm.App.FindSimilar ? automatic : manual).IsChecked = true;
        Update();
        var dialog = new ContentDialog
        {
            XamlRoot = root,
            RequestedTheme = ((FrameworkElement)root.Content).ActualTheme,
            Title = L.ModeTitle,
            Content = new StackPanel { Spacing = 8, Children = { manual, automatic, minimum } },
            PrimaryButtonText = L.ContinueText,
            CloseButtonText = L.Cancel,
            DefaultButton = ContentDialogButton.Primary,
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return null;
        vm.App.FindSimilar = automatic.IsChecked == true;
        if (!vm.App.FindSimilar) return new((int?)null);
        // An empty box has no value; then the previous number stays.
        if (double.IsFinite(minimum.Value)) vm.App.MinimumSimilar = (int)Math.Round(minimum.Value);
        return new(vm.App.MinimumSimilar);
    }
}
