using Avalonia.Controls;
using Avalonia.Input;
using TomatoMix.ViewModels;

namespace TomatoMix.Views;

public partial class SettingsModalView : UserControl
{
    public SettingsModalView()
    {
        InitializeComponent();
        ModalFocusHelper.Attach(SettingsBackdrop, ThemeToggleButton);
    }

    private void OnBackdropPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.Source == sender && DataContext is MainWindowViewModel vm)
        {
            vm.CloseSettingsPageCommand.Execute(null);
        }
    }
}
