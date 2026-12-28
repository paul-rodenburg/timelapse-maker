using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using TimelapseMaker.Core;
using Windows.UI.ViewManagement;

namespace TimelapseMaker;

/// <summary>None is for a project without photos, which is not kept.</summary>
public enum SaveState { None, Saving, Saved, Failed }

/// <summary>Shows next to the name of the project that changes are saved automatically.</summary>
public sealed partial class SaveIndicator : UserControl
{
    private SaveState? _shown;

    public SaveIndicator()
    {
        InitializeComponent();
        Finish.Completed += OnFinished;
    }

    public void Show(SaveState state, Strings L)
    {
        if (state == _shown) return;
        bool animate = _shown == SaveState.Saving && state == SaveState.Saved;
        _shown = state;

        Visibility = state == SaveState.None ? Visibility.Collapsed : Visibility.Visible;
        Label.Text = state switch { SaveState.Saving => L.Saving, SaveState.Failed => L.NotSaved, _ => L.Saved };
        AutomationProperties.SetName(this, Label.Text);
        ToolTipService.SetToolTip(this, state == SaveState.Failed ? L.NotSavedHelp : L.SavedHelp);

        Finish.Stop(); // Back to the values below.
        Ring.IsActive = state == SaveState.Saving;
        Ring.Opacity = state == SaveState.Saving ? 1 : 0;
        Done.Opacity = state == SaveState.Saved ? 1 : 0;
        Problem.Visibility = state == SaveState.Failed ? Visibility.Visible : Visibility.Collapsed;
        if (!animate || !new UISettings().AnimationsEnabled) return;
        (Ring.IsActive, Ring.Opacity, Done.Opacity) = (true, 1, 0);
        Finish.Begin();
    }

    private void OnFinished(object? sender, object e) => Ring.IsActive = _shown == SaveState.Saving;
}
