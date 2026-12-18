using System.Collections.ObjectModel;
using System.Text;
using System.Windows;

namespace LuaToolsGui.Services;

public enum LogSeverity { Info, Success, Warn, Error }

public sealed record DiagnosticLogEntry(DateTime Timestamp, LogSeverity Level, string Category, string Message)
{
    public string TimeLabel => Timestamp.ToString("HH:mm:ss");
    public string LevelTag => Level.ToString().ToUpperInvariant();
    public string LevelColor => Level switch
    {
        LogSeverity.Success => "#22C55E",
        LogSeverity.Warn => "#F59E0B",
        LogSeverity.Error => "#EF4444",
        _ => "#38BDF8",
    };
    public string FormattedLine => $"[{Timestamp:yyyy-MM-dd HH:mm:ss}] [{LevelTag}] [{Category}] {Message}";
}

/// <summary>
/// Thread-safe ring-buffered diagnostics &amp; network event log surfaced live in Settings -> Network &amp; Diagnostics.
/// </summary>
public class DiagnosticsLogService
{
    private const int MaxEntries = 500;
    private readonly object _gate = new();
    private readonly List<DiagnosticLogEntry> _buffer = [];

    public ObservableCollection<DiagnosticLogEntry> Entries { get; } = [];

    public void Info(string category, string message) => Add(LogSeverity.Info, category, message);
    public void Success(string category, string message) => Add(LogSeverity.Success, category, message);
    public void Warn(string category, string message) => Add(LogSeverity.Warn, category, message);
    public void Error(string category, string message) => Add(LogSeverity.Error, category, message);

    public void Add(LogSeverity level, string category, string message)
    {
        var entry = new DiagnosticLogEntry(DateTime.Now, level, category, message);
        lock (_gate)
        {
            _buffer.Insert(0, entry);
            if (_buffer.Count > MaxEntries) _buffer.RemoveAt(_buffer.Count - 1);
        }

        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null) return;
        dispatcher.InvokeAsync(() =>
        {
            Entries.Insert(0, entry);
            while (Entries.Count > MaxEntries) Entries.RemoveAt(Entries.Count - 1);
        });
    }

    public void Clear()
    {
        lock (_gate) _buffer.Clear();
        Application.Current?.Dispatcher?.InvokeAsync(() => Entries.Clear());
    }

    public string ExportAllText()
    {
        List<DiagnosticLogEntry> snapshot;
        lock (_gate) snapshot = _buffer.ToList();
        var sb = new StringBuilder();
        foreach (var e in snapshot.AsEnumerable().Reverse())
            sb.AppendLine(e.FormattedLine);
        return sb.ToString();
    }
}
