using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using OpenVSRO.BSNet;
using OpenVSRO.ServerFramework;
using OpenVSRO.SroUi.Wpf;
using OpenVSRO.SroUi.Wpf.Controls;

namespace OpenVSRO.ServerGui;

// Architecture: the bodies and cords of the certification answer, with their states as this module
// knows them.
internal sealed class ArchitecturePage : IModulePage
{
    private readonly Grid _view = Ui.Grid("*,*");
    private readonly TableView _bodies = new([("Body", 60), ("Module", 150), ("Machine", 120), ("Port", 70), ("Certifier", 90), ("State", 0)],
        emptyText: "Not certified yet");
    private readonly TableView _cords = new([("Cord", 60), ("From", 150), ("To", 150), ("Bind", 70), ("State", 0)],
        emptyText: "Not certified yet");
    private readonly Dictionary<string?[], int> _bodyStates = [];
    private readonly Dictionary<string?[], uint> _cordStates = [];
    private string? _lastKey;

    public ArchitecturePage()
    {
        SroBorder bodies = Ui.Card("Server bodies", _bodies, out _);
        bodies.Margin = new Thickness(16, 16, 8, 16);
        _view.Children.Add(bodies);
        SroBorder cords = Ui.Card("Server cords", _cords, out _);
        cords.Margin = new Thickness(8, 16, 16, 16);
        Grid.SetColumn(cords, 1);
        _view.Children.Add(cords);
        _bodies.CellBrush = (row, col) => col == 5 && _bodyStates.TryGetValue(row, out int s) ? BodyStates.Brush(s) : null;
        _cords.CellBrush = (row, col) => col == 4 && _cordStates.TryGetValue(row, out uint s) ? BodyStates.CordBrush(s) : null;
    }

    public string Title => "Architecture";
    public string Tip => "Bodies and cords of the certification";
    public FrameworkElement View => _view;

    public void Refresh()
    {
        ServerBody[] bodies = [.. ServerArch.Bodies ?? []];
        ServerCord[] cords = [.. ServerArch.Cords ?? []];
        ushort self = ServerArch.SelfBody?.Id ?? 0;
        string Name(ushort id) => ServerArch.FindBody(id) is { } b ? $"{id}-{b.Module?.Name ?? "?"}" : id.ToString(CultureInfo.InvariantCulture);
        _bodyStates.Clear();
        List<string?[]> bodyRows = [];
        foreach (ServerBody b in bodies.OrderBy(b => b.Id))
        {
            string?[] row =
            [
                b.Id == self ? $"{b.Id} (this)" : b.Id.ToString(CultureInfo.InvariantCulture), b.Module?.Name ?? "?",
                b.Machine?.Name ?? "?", b.Port.ToString(CultureInfo.InvariantCulture), b.ParentId.ToString(CultureInfo.InvariantCulture),
                BodyStates.Long(b.State),
            ];
            _bodyStates[row] = b.State;
            bodyRows.Add(row);
        }
        _cordStates.Clear();
        List<string?[]> cordRows = [];
        foreach (ServerCord c in cords.OrderBy(c => c.Id))
        {
            string?[] row =
            [
                c.Id.ToString(CultureInfo.InvariantCulture), Name(c.FromId), Name(c.ToId), c.Private != 0 ? "private" : "public",
                BodyStates.Cord(c.Status),
            ];
            _cordStates[row] = c.Status;
            cordRows.Add(row);
        }
        string key = string.Join("\n", bodyRows.Concat(cordRows).Select(r => string.Join("|", r)));
        if (key == _lastKey)
            return;
        _lastKey = key;
        _bodies.SetRows(bodyRows);
        _cords.SetRows(cordRows);
    }
}
