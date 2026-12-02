using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;

namespace TomatoMix.Views;

/// <summary>
/// Keeps keyboard focus inside an overlay "modal" while it is open:
/// moves focus to a designated control when the backdrop becomes visible
/// and restores it to the previously focused element when it closes.
/// </summary>
public static class ModalFocusHelper
{
    public static void Attach(Control backdrop, Control initialFocus)
    {
        IInputElement? restoreFocus = null;

        backdrop.PropertyChanged += (_, e) =>
        {
            if (e.Property != Visual.IsVisibleProperty)
                return;

            if (backdrop.IsVisible)
            {
                restoreFocus = TopLevel.GetTopLevel(backdrop)?.FocusManager?.GetFocusedElement();
                Dispatcher.UIThread.Post(() => initialFocus.Focus(), DispatcherPriority.Loaded);
            }
            else
            {
                restoreFocus?.Focus();
                restoreFocus = null;
            }
        };
    }
}
