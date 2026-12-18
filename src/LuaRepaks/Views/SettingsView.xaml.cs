using System.Windows.Controls;
using LuaToolsGui.Services;
using LuaToolsGui.ViewModels;

namespace LuaToolsGui.Views;

public partial class SettingsView : UserControl, IActivatablePage
{
    private readonly SettingsViewModel _vm;

    public SettingsView(SettingsViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
        _vm = viewModel;
        _vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(SettingsViewModel.ActiveSection))
            {
                SettingsScrollViewer.ScrollToVerticalOffset(0);
                MotionHelper.AnimateSubTabEnter(SettingsContentPanel);
            }
        };
    }

    public void OnActivated() => _vm.OnViewLoaded();
}
