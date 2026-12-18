using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using OpenVSRO.ServerFramework;
using OpenVSRO.ServerGui;
using OpenVSRO.SroUi.Wpf;
using OpenVSRO.SroUi.Wpf.Controls;

namespace OpenVSRO.DownloadServer.Gui;

/// <summary>
/// The "Downloads" page of the module window (<c>--gui</c>): the clients and the user limit, the
/// patch relay, the file cache, and the patch files the GlobalManager handed over.
/// </summary>
internal sealed class DownloadsPage(DownloadServerApp app) : IModulePage
{
    private const string EmptyFilesText = "No patch files: the GlobalManager sends them after the cord is up";

    private readonly StackPanel _summary = new();
    private readonly TableView _files = new(
        [("ID", 70), ("Version", 80), ("Module", 70), ("Name", 0), ("Path", 220), ("Size", 100), ("Valid", 60)],
        emptyText: EmptyFilesText);

    private Grid? _view;
    private IReadOnlyList<ModuleVersionFile>? _shownFiles;

    public string Title => "Downloads";
    public string Tip => "Clients, patch files and file cache";
    public FrameworkElement View => _view ??= BuildView();

    public void Refresh()
    {
        _ = View;
        DownloadServerStatus status = app.GetStatus();
        ShowSummary(status);
        ShowFiles(status.PatchFiles);
    }

    private Grid BuildView()
    {
        Grid view = Ui.Grid("360,*");

        SroBorder summary = Ui.Card("Download server", new ScrollViewer { Content = _summary }, out _);
        summary.Margin = new Thickness(16, 16, 8, 16);
        view.Children.Add(summary);

        SroBorder files = Ui.Card("Patch files", _files, out _);
        files.Margin = new Thickness(8, 16, 16, 16);
        Grid.SetColumn(files, 1);
        view.Children.Add(files);

        return view;
    }

    private void ShowSummary(DownloadServerStatus s)
    {
        List<(string, UIElement)> rows =
        [
            ("User limit", Ui.T(s.UserLimit is uint limit ? Number(limit) : "unlimited")),
            ("Clients", Ui.T(Number(s.ClientCount))),
            ("Sessions", Ui.T(Number(s.SessionCount))),
            ("Last relay", Ui.T(s.LastRelay is { } relay
                ? $"{relay.FileCount} file(s) · {relay.StartedAt:HH:mm:ss}"
                : "—")),
            ("Fetch queue", Ui.T($"{s.FetchWaiting} waiting · {s.FetchPending} pending")),
            ("Folder", Ui.T(s.DownloadFolder)),
            ("Open files", Ui.T($"{s.OpenFiles} ({s.ReceivingFiles} receiving)")),
            ("File cache", Ui.T($"{Ui.Bytes((long)s.FileCacheUsed)} of {Ui.Bytes((long)s.FileCacheLimit)}")),
        ];
        _summary.Children.Clear();
        _summary.Children.Add(Ui.Kv(rows, 110));
    }

    // The table is rebuilt only when a new list of patch files arrived.
    private void ShowFiles(IReadOnlyList<ModuleVersionFile> files)
    {
        if (ReferenceEquals(files, _shownFiles))
            return;
        _shownFiles = files;

        _files.SetRows([.. files.OrderBy(f => f.Id).Select(f => new string?[]
        {
            Number(f.Id),
            Number(f.Version),
            Number(f.ModuleId),
            f.Name,
            f.FilePath.Length > 0 ? f.FilePath : ".",
            Ui.Bytes(f.FileSize),
            f.Valid == 1 ? "yes" : "no",
        })]);
    }

    private static string Number<T>(T value) where T : IFormattable =>
        value.ToString(null, CultureInfo.InvariantCulture);
}
