using Avalonia.Controls;
using Avalonia.Input;
using TomatoMix.ViewModels;

namespace TomatoMix.Views;

public partial class EqStudioModalView : UserControl
{
    public EqStudioModalView()
    {
        InitializeComponent();
        ModalFocusHelper.Attach(EqBackdrop, EqProfileCombo);
    }

    private void OnBackdropPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.Source == sender && DataContext is MainWindowViewModel vm)
        {
            vm.CloseEqEditorCommand.Execute(null);
        }
    }
}
