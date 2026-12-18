using System.Windows.Controls;
using LuaToolsGui.Services;
using LuaToolsGui.ViewModels;

namespace LuaToolsGui.Views;

public partial class PluginView : UserControl, IActivatablePage
{
    private readonly PluginViewModel _viewModel;

    public PluginView(PluginViewModel viewModel)
    {
        InitializeComponent();
        DataContext = _viewModel = viewModel;
    }

    public void OnActivated() => _ = _viewModel.LoadAsync();
}
