using System.Windows.Controls;

namespace LuaToolsGui.Views;

/// <summary>
/// Page-level overwrite-confirm overlay (dim scrim + centered diff card) for manifest/lua replacements
/// triggered by <see cref="ViewModels.DownloadViewModel"/>.
/// </summary>
public partial class OverwriteConfirmOverlay : UserControl
{
    public OverwriteConfirmOverlay() => InitializeComponent();
}
