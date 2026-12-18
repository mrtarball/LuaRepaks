using System.Windows.Controls;
using LuaToolsGui.ViewModels;

namespace LuaToolsGui.Views;

public partial class GameDetailView : UserControl
{
    public GameDetailView(GameDetailViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }
}
