using System.Windows.Controls;
using LuaToolsGui.Services;
using LuaToolsGui.ViewModels;

namespace LuaToolsGui.Views;

public partial class GameDetailView : UserControl, IActivatablePage
{
    private readonly GameDetailViewModel _viewModel;

    public GameDetailView(GameDetailViewModel viewModel)
    {
        InitializeComponent();
        DataContext = _viewModel = viewModel;
        viewModel.GameOpened += () =>
        {
            if (Dispatcher.CheckAccess())
                PageScroll.ScrollToTop();
            else
                Dispatcher.InvokeAsync(() => PageScroll.ScrollToTop());
        };
    }

    public void OnActivated() => _viewModel.RefreshLuaState();
}
