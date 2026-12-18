using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using OpenVSRO.SroUi.Wpf;
using OpenVSRO.SroUi.Wpf.Controls;

namespace OpenVSRO.Certification.Portal.Controls;

// The server log (Certification.Log) in the shared log view.
internal sealed class LogPanel : Grid
{
    private readonly LogView _view = new([
        ("All types", (int)LogLevel.Trace), ("Debug and above", (int)LogLevel.Debug), ("Info and above", (int)LogLevel.Info),
        ("Warnings and above", (int)LogLevel.Warn), ("Errors only", (int)LogLevel.Error),
    ], highlightFrom: (int)LogLevel.Warn);
    private bool _filled;

    public LogPanel()
    {
        Children.Add(_view);
        Loaded += (_, _) =>
        {
            if (!_filled)
            {
                _filled = true;
                foreach (LogEntry e in Log.Snapshot())
                    _view.Add(Item(e));
            }
            Log.Written += OnWritten;
        };
        Unloaded += (_, _) => Log.Written -= OnWritten;
    }

    private void OnWritten(LogEntry e) => _view.Add(Item(e));

    private static LogItem Item(LogEntry e) =>
        new(e.Time, e.Logger, (int)e.Level, e.Level.ToString().ToLowerInvariant(), e.Message, LevelBrush(e.Level));

    public static Brush LevelBrush(LogLevel l) => l switch
    {
        LogLevel.Trace => Palette.Brush("#5f5a4c"),
        LogLevel.Debug => Palette.Brush("#a39a85"),
        LogLevel.Info => Palette.Brush("#8fb4ff"),
        LogLevel.Warn => Palette.Brush("#e0b04f"),
        LogLevel.Error => Palette.Brush("#e06464"),
        _ => Palette.Brush("#ff5050"),
    };
}
