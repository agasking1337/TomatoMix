using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using TomatoMix.ViewModels;

namespace TomatoMix.Views;

public partial class ChannelsGridView : UserControl
{
    private AppSessionViewModel? _draggedApp;

    public ChannelsGridView()
    {
        InitializeComponent();
        AddHandler(DragDrop.DragOverEvent, OnChannelDragOver);
        AddHandler(DragDrop.DropEvent, OnChannelDrop);
    }

    private void OnChannelNameKeyDown(object? sender, KeyEventArgs e)
    {
        if (sender is not TextBox { DataContext: ChannelViewModel channel }) return;

        if (e.Key == Key.Enter)
        {
            channel.CommitNameEdit();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            channel.CancelNameEdit();
            e.Handled = true;
        }
    }

    private void OnChannelNameLostFocus(object? sender, RoutedEventArgs e)
    {
        if (sender is TextBox { DataContext: ChannelViewModel channel })
        {
            channel.CommitNameEdit();
        }
    }

    private async void OnAppCardPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Control control || control.DataContext is not AppSessionViewModel appVm)
            return;

        var point = e.GetCurrentPoint(control);
        if (!point.Properties.IsLeftButtonPressed)
            return;

        // Walk the visual tree so template children inside Slider / Thumb / Track / Button are properly detected
        for (Visual? v = e.Source as Visual; v != null && v != control; v = v.GetVisualParent())
        {
            if (v is Button || v is ToggleButton || v is Slider || v is Track || v is Thumb)
                return;
        }

        _draggedApp = appVm;
        var dragData = new DataObject();
        dragData.Set("TomatoMixAppKey", appVm.ProcessKey);
        await DragDrop.DoDragDrop(e, dragData, DragDropEffects.Move);
        _draggedApp = null;
    }

    private void OnChannelDragOver(object? sender, DragEventArgs e)
    {
        if (_draggedApp != null && e.Data.Contains("TomatoMixAppKey"))
        {
            e.DragEffects = DragDropEffects.Move;
        }
        else
        {
            e.DragEffects = DragDropEffects.None;
        }
    }

    private void OnChannelDrop(object? sender, DragEventArgs e)
    {
        if (_draggedApp == null || DataContext is not MainWindowViewModel mainVm)
            return;

        if (e.Source is Control sourceControl)
        {
            Control? current = sourceControl;
            while (current != null)
            {
                if (current.DataContext is ChannelViewModel targetChannel)
                {
                    mainVm.MoveAppToChannelInternal(_draggedApp, targetChannel.Id);
                    break;
                }
                current = current.Parent as Control;
            }
        }

        _draggedApp = null;
    }

    private void OnRouteAppButtonClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button btn
            || btn.DataContext is not AppSessionViewModel appVm
            || DataContext is not MainWindowViewModel mainVm)
            return;

        var menu = new MenuFlyout
        {
            Placement = PlacementMode.BottomEdgeAlignedRight
        };

        var headerItem = new MenuItem
        {
            Header = $"ROUTE {appVm.DisplayName.ToUpperInvariant()} TO:",
            IsEnabled = false
        };
        menu.Items.Add(headerItem);
        menu.Items.Add(new Separator());

        foreach (var ch in mainVm.Channels)
        {
            bool isCurrent = string.Equals(ch.Id, appVm.ChannelId, StringComparison.OrdinalIgnoreCase);
            var item = new MenuItem
            {
                Header = isCurrent ? $"✓ {ch.Name} (Current)" : $"→ {ch.Name}",
                IsEnabled = !isCurrent
            };
            var targetId = ch.Id;
            item.Click += (_, _) => mainVm.MoveAppToChannelInternal(appVm, targetId);
            menu.Items.Add(item);
        }

        menu.ShowAt(btn);
    }
}
