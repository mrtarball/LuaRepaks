using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using LuaToolsGui.Services;
using LuaToolsGui.ViewModels;

namespace LuaToolsGui.Views;

public partial class CommandPaletteOverlay : UserControl
{
    public CommandPaletteOverlay()
    {
        InitializeComponent();
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible)
            {
                MotionHelper.AnimatePageEnter(PaletteCard);
                Dispatcher.BeginInvoke(() =>
                {
                    PaletteInput.Focus();
                    Keyboard.Focus(PaletteInput);
                    PaletteInput.SelectAll();
                });
            }
        };
    }

    private void Scrim_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is CommandPaletteViewModel vm) vm.Close();
    }

    private void PaletteInput_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (DataContext is not CommandPaletteViewModel vm) return;

        if (e.Key == Key.Down)
        {
            vm.MoveSelection(1);
            e.Handled = true;
        }
        else if (e.Key == Key.Up)
        {
            vm.MoveSelection(-1);
            e.Handled = true;
        }
        else if (e.Key == Key.Enter)
        {
            vm.ExecuteSelected();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            vm.Close();
            e.Handled = true;
        }
    }

    private void ResultsList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is CommandPaletteViewModel vm && ResultsList.SelectedItem is CommandPaletteEntry entry)
            vm.ExecuteEntry(entry);
    }

    private void ResultsList_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is CommandPaletteViewModel vm && ResultsList.SelectedItem is CommandPaletteEntry entry)
            vm.ExecuteEntry(entry);
    }
}
