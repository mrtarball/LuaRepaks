using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using LuaToolsGui.Models;
using LuaToolsGui.Services.Downloads;
using MonoTorrent;

namespace LuaToolsGui.Services.Torrents;

/// <summary>
/// One file inside a torrent, with FitGirl classification, selective check state, and live progress.
/// </summary>
public partial class TorrentFileItem : ObservableObject
{
    private readonly Action<TorrentFileItem, bool>? _onSelectionChanged;
    private bool _suppressCallback;

    public TorrentFileItem(
        int index,
        string relativePath,
        long sizeBytes,
        string fullPath,
        bool isSelected = true,
        Action<TorrentFileItem, bool>? onSelectionChanged = null)
    {
        Index = index;
        RelativePath = relativePath.Replace('\\', '/');
        FileName = Path.GetFileName(RelativePath);
        string? dir = Path.GetDirectoryName(relativePath)?.Replace('\\', '/');
        FolderPath = string.IsNullOrWhiteSpace(dir) ? "" : dir;
        FullPath = fullPath;
        SizeBytes = sizeBytes;
        SizeLabel = ByteFormat.Size(sizeBytes);

        Category = FitGirlTorrentFileClassifier.Classify(RelativePath);
        CategoryLabel = FitGirlTorrentFileClassifier.GetCategoryLabel(Category);
        CategoryAccentHex = FitGirlTorrentFileClassifier.GetCategoryAccentHex(Category);
        IsOptional = Category != TorrentFileCategory.Required;
        IsEnglish = FitGirlTorrentFileClassifier.IsEnglishVoicePack(RelativePath);

        _isSelected = isSelected;
        _priority = isSelected ? Priority.Normal : Priority.DoNotDownload;
        _onSelectionChanged = onSelectionChanged;
    }

    public int Index { get; }
    public string RelativePath { get; }
    public string FileName { get; }
    public string FolderPath { get; }
    public string FullPath { get; internal set; }
    public long SizeBytes { get; }
    public string SizeLabel { get; }

    public TorrentFileCategory Category { get; }
    public string CategoryLabel { get; }
    public string CategoryAccentHex { get; }
    public bool IsOptional { get; }
    public bool IsEnglish { get; }
    public bool HasFolder => !string.IsNullOrEmpty(FolderPath);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ProgressLabel))]
    private bool _isSelected;

    partial void OnIsSelectedChanged(bool value)
    {
        Priority = value ? Priority.Normal : Priority.DoNotDownload;
        if (!_suppressCallback)
            _onSelectionChanged?.Invoke(this, value);
    }

    [ObservableProperty]
    private Priority _priority;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ProgressLabel), nameof(IsCompleted))]
    private double _percentComplete;

    [ObservableProperty]
    private long _downloadedBytes;

    [ObservableProperty]
    private bool _isVisibleInFilter = true;

    public bool IsCompleted => IsSelected && PercentComplete >= 99.99;

    public string ProgressLabel
    {
        get
        {
            if (!IsSelected) return "Skipped";
            if (PercentComplete >= 99.99) return "100%";
            if (PercentComplete <= 0) return "0%";
            return $"{PercentComplete:0.0}%";
        }
    }

    internal void SetSelectedSilent(bool selected)
    {
        if (IsSelected == selected) return;
        _suppressCallback = true;
        try
        {
            IsSelected = selected;
        }
        finally
        {
            _suppressCallback = false;
        }
    }

    internal void UpdateProgress(double percent)
    {
        double clamped = Math.Clamp(percent, 0, 100);
        PercentComplete = clamped;
        DownloadedBytes = SizeBytes > 0
            ? Math.Clamp((long)Math.Round(SizeBytes * (clamped / 100.0)), 0, SizeBytes)
            : 0;
    }
}
