using System.Windows.Controls;
using LuaToolsGui.Services;
using LuaToolsGui.ViewModels;

namespace LuaToolsGui.Views;

public partial class HomeView : UserControl, IActivatablePage
{
    private readonly HomeViewModel _viewModel;

    public HomeView(HomeViewModel viewModel)
    {
        InitializeComponent();
        DataContext = _viewModel = viewModel;
        _viewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(HomeViewModel.HeroItem))
                MotionHelper.AnimateHeroSwap(HeroContentGrid);
            else if (e.PropertyName == nameof(HomeViewModel.ActiveCategory))
                MotionHelper.AnimateSubTabEnter(CardsHost);
        };
    }

    public void OnActivated() => _ = _viewModel.LoadAsync(force: false);
}
