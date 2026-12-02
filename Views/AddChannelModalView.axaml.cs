using Avalonia.Controls;
using Avalonia.Input;
using TomatoMix.ViewModels;

namespace TomatoMix.Views;

public partial class AddChannelModalView : UserControl
{
    public AddChannelModalView()
    {
        InitializeComponent();
        ModalFocusHelper.Attach(AddChannelBackdrop, ChannelNameBox);
    }

    private void OnBackdropPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.Source == sender && DataContext is MainWindowViewModel vm)
        {
            vm.CancelAddChannelCommand.Execute(null);
        }
    }
}
