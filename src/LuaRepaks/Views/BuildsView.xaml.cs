using System.Windows.Controls;
using LuaToolsGui.Services;
using LuaToolsGui.ViewModels;

namespace LuaToolsGui.Views;

public partial class BuildsView : UserControl, IActivatablePage
{
    private readonly BuildsViewModel _viewModel;

    public BuildsView(BuildsViewModel viewModel)
    {
        InitializeComponent();
        DataContext = _viewModel = viewModel;
        // On a page change, jump the list back to the top (the new page starts fresh).
        _viewModel.ScrollToTop = Sidebar.ScrollListToTop;
    }

    public void OnActivated() => _ = _viewModel.LoadAsync(force: false);
}
