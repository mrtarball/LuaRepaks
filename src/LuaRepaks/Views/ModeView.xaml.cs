using System.Windows.Controls;
using LuaToolsGui.Services;
using LuaToolsGui.ViewModels;

namespace LuaToolsGui.Views;

public partial class ModeView : UserControl, IActivatablePage
{
    private readonly ModeViewModel _viewModel;

    public ModeView(ModeViewModel viewModel)
    {
        InitializeComponent();
        DataContext = _viewModel = viewModel;
    }

    public void OnActivated() => _ = _viewModel.LoadAsync(forceRefresh: false);
}
