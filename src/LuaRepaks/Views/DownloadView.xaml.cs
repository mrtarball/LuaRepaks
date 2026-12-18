using System.Windows.Controls;
using System.Windows.Input;
using LuaToolsGui.ViewModels;

namespace LuaToolsGui.Views;

public partial class DownloadView : UserControl
{
    public DownloadView()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            if (DataContext is DownloadViewModel vm)
            {
                _ = vm.LoadFeaturedAsync();
                vm.SyncFastFetch();
            }
        };
    }

    public DownloadView(DownloadViewModel viewModel) : this()
    {
        DataContext = viewModel;
        _ = viewModel.LoadFeaturedAsync();
    }

    private void FeaturedStrip_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (sender is not ScrollViewer sv) return;
        sv.ScrollToHorizontalOffset(sv.HorizontalOffset - e.Delta);
        e.Handled = true;
    }
}
