using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.System;
using Windows.UI.Core;

namespace TimelapseMaker;

internal static class Shortcuts
{
    /// <summary>True for undo, false for redo and null for anything else.</summary>
    public static bool? UndoKey(VirtualKey key)
    {
        static bool Down(VirtualKey k) => InputKeyboardSource.GetKeyStateForCurrentThread(k).HasFlag(CoreVirtualKeyStates.Down);
        if (key is not (VirtualKey.Z or VirtualKey.Y) || !Down(VirtualKey.Control) || Down(VirtualKey.Menu)) return null;
        return key == VirtualKey.Z && !Down(VirtualKey.Shift);
    }

    /// <summary>Whether a text box has the focus. One of a number box counts only while its text differs from the number.</summary>
    public static bool IsTyping(XamlRoot root)
    {
        if (FocusManager.GetFocusedElement(root) is not TextBox text) return false;
        DependencyObject? parent = text;
        while (parent is not null and not NumberBox) parent = VisualTreeHelper.GetParent(parent);
        return parent is not NumberBox number || number.Text != text.Text;
    }

    public static bool DialogIsOpen(XamlRoot root) => VisualTreeHelper.GetOpenPopupsForXamlRoot(root).Any(p => p.Child is ContentDialog);
}
