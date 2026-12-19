using System.Windows.Controls;

namespace LuaToolsGui.Views;

/// <summary>
/// Reusable FastFetch, Fetch button, manifest sources, install status, and DLC unlock panel
/// bound to a <see cref="ViewModels.DownloadViewModel"/>. Shared by Catalogue (Steam tab) and GameDetailView.
/// </summary>
public partial class LuaFetchPanel : UserControl
{
    public LuaFetchPanel() => InitializeComponent();
}
