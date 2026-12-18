using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using OpenVSRO.BSNet;
using OpenVSRO.ServerFramework;
using OpenVSRO.ServerGui;
using OpenVSRO.SroUi.Wpf;
using OpenVSRO.SroUi.Wpf.Controls;

namespace OpenVSRO.DownloadServer;

// The DownloadServer page of the window (--gui): the client limit and count, the patch relay, the
// file cache, and the patch files the GlobalManager handed over.
internal sealed class DownloadsPage(DownloadServerApp app) : IModulePage
{
    private readonly Grid _view = Ui.Grid("360,*");
    private readonly StackPanel _summary = new();
    private readonly TableView _files = new([("ID", 70), ("Version", 80), ("Module", 70), ("Name", 0), ("Path", 220), ("Size", 100), ("Valid", 60)],
        emptyText: "No patch files: the GlobalManager sends them after the cord is up");
    private bool _built;
    private int _lastFileCount = -1;

    public string Title => "Downloads";
    public string Tip => "Clients, patch files and file cache";

    public FrameworkElement View
    {
        get
        {
            if (!_built)
            {
                _built = true;
                SroBorder summary = Ui.Card("Download server", new ScrollViewer { Content = _summary }, out _);
                summary.Margin = new Thickness(16, 16, 8, 16);
                _view.Children.Add(summary);
                SroBorder files = Ui.Card("Patch files", _files, out _);
                files.Margin = new Thickness(8, 16, 16, 16);
                Grid.SetColumn(files, 1);
                _view.Children.Add(files);
            }
            return _view;
        }
    }

    public void Refresh()
    {
        _ = View;
        NetEngineStatistics s = NetEngine.Current?.GetStatistics() ?? default;
        bool limited = DownloadServerApp.UserLimit != uint.MaxValue;
        DownloadServerMainProcess? main = app.MainProcess;
        List<(string, UIElement)> kv =
        [
            ("User limit", Ui.T(limited ? DownloadServerApp.UserLimit.ToString(CultureInfo.InvariantCulture) : "unlimited")),
            ("Clients", Ui.T(limited ? (main?.ClientCount ?? 0).ToString(CultureInfo.InvariantCulture) : "counted with a USER_LIMIT only")),
            ("Sessions", Ui.T(s.SessionUsed.ToString(CultureInfo.InvariantCulture))),
            ("Last relay", Ui.T(main != null ? $"{main.PatchFileCount} file(s)" : "—")),
            ("Fetch queue", Ui.T($"{FileTransMgr.RecvQueue.Count} waiting · {FileTransMgr.PendingList.Count} pending")),
            ("Folder", Ui.T(FileTransMgr.TransferDir.Length > 0 ? FileTransMgr.TransferDir : app.FileTransDir)),
            ("Open files", Ui.T($"{s.OpenFiles} ({s.FileUsers} receiving)")),
            ("File cache", Ui.T($"{Ui.Bytes((long)s.FileCacheUsed)} of {Ui.Bytes((long)s.FileCacheLimit)}")),
        ];
        _summary.Children.Clear();
        _summary.Children.Add(Ui.Kv(kv, 110));

        ModuleVersionFile[] files = [.. ModuleVersion.Files ?? []];
        if (files.Length == _lastFileCount)
            return;
        _lastFileCount = files.Length;
        _files.SetRows([.. files.OrderBy(f => f.Id).Select(f => new string?[]
        {
            f.Id.ToString(CultureInfo.InvariantCulture), f.Version.ToString(CultureInfo.InvariantCulture),
            f.ModuleId.ToString(CultureInfo.InvariantCulture), f.Name, f.FilePath.Length > 0 ? f.FilePath : ".",
            Ui.Bytes(f.FileSize), f.Valid == 1 ? "yes" : "no",
        })]);
    }
}
