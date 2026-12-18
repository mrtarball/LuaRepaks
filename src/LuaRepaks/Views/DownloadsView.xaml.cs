using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using LuaToolsGui.Services.Torrents;
using LuaToolsGui.ViewModels;

namespace LuaToolsGui.Views;

public partial class DownloadsView : UserControl
{
    public DownloadsView(DownloadsViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }

    private void OnDragOver(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop) &&
            e.Data.GetData(DataFormats.FileDrop) is string[] files &&
            files.Any(f => f.EndsWith(".torrent", StringComparison.OrdinalIgnoreCase)))
        {
            e.Effects = DragDropEffects.Copy;
        }
        else if (TryExtractDroppedTorrentText(e.Data, out _))
        {
            e.Effects = DragDropEffects.Copy;
        }
        else
        {
            e.Effects = DragDropEffects.None;
        }
        e.Handled = true;
    }

    private async void OnDrop(object sender, DragEventArgs e)
    {
        if (DataContext is not DownloadsViewModel vm) return;

        if (e.Data.GetDataPresent(DataFormats.FileDrop) &&
            e.Data.GetData(DataFormats.FileDrop) is string[] files)
        {
            await vm.HandleDroppedFilesAsync(files);
        }
        else if (TryExtractDroppedTorrentText(e.Data, out string text))
        {
            await vm.HandleDroppedTextAsync(text);
        }
    }

    private void OnAddTorrentInputKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && DataContext is DownloadsViewModel vm && vm.AddTorrentCommand.CanExecute(null))
        {
            vm.AddTorrentCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void OnSpeedCapInputKeyDown(object sender, KeyEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: TorrentDownloadItem item }) return;
        if (e.Key == Key.Enter && DataContext is DownloadsViewModel vm && vm.ApplyTorrentSpeedCapCommand.CanExecute(item))
        {
            vm.ApplyTorrentSpeedCapCommand.Execute(item);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            item.IsSpeedCapOpen = false;
            e.Handled = true;
        }
    }

    private static bool TryExtractDroppedTorrentText(IDataObject data, out string text)
    {
        text = "";
        string? raw = null;
        if (data.GetDataPresent(DataFormats.UnicodeText))
            raw = data.GetData(DataFormats.UnicodeText) as string;
        else if (data.GetDataPresent(DataFormats.Text))
            raw = data.GetData(DataFormats.Text) as string;

        if (string.IsNullOrWhiteSpace(raw)) return false;
        string trimmed = raw.Trim();
        if (trimmed.StartsWith("magnet:?", StringComparison.OrdinalIgnoreCase) ||
            ((trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
              trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) &&
             trimmed.Contains(".torrent", StringComparison.OrdinalIgnoreCase)))
        {
            text = trimmed;
            return true;
        }
        return false;
    }
}
