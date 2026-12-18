using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using LuaToolsGui.Models;
using LuaToolsGui.Services;
using LuaToolsGui.ViewModels;

namespace LuaToolsGui.Views;

public partial class CatalogueView : UserControl, IActivatablePage
{
    private readonly CatalogueViewModel _viewModel;

    public CatalogueView(CatalogueViewModel viewModel)
    {
        InitializeComponent();
        DataContext = _viewModel = viewModel;
        viewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(CatalogueViewModel.IsDetailOpen) && viewModel.IsDetailOpen)
                MotionHelper.AnimateDrawerOpen(DetailOverlay, DetailDrawerPanel);
            else if (e.PropertyName == nameof(CatalogueViewModel.SourceMode))
                MotionHelper.AnimateSubTabEnter(CatalogueMainColumn);
        };
    }

    public void OnActivated() => _ = _viewModel.EnsureLoadedAsync();

    private void SearchBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && DataContext is CatalogueViewModel vm)
            vm.SearchCommand.Execute(null);
    }

    private void RepackRow_Click(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is FitGirlRepack repack && DataContext is CatalogueViewModel vm)
            vm.OpenDetailCommand.Execute(repack);
    }

    private void DetailScrim_Click(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is CatalogueViewModel vm)
            vm.CloseDetailCommand.Execute(null);
    }

    private void HorizontalStrip_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (sender is not ScrollViewer sv) return;
        sv.ScrollToHorizontalOffset(sv.HorizontalOffset - e.Delta);
        e.Handled = true;
    }
}
