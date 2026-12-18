using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using OpenVSRO.Certification.Net;
using OpenVSRO.Certification.Portal.Controls;
using OpenVSRO.Certification.Portal.Shell;

using OpenVSRO.SroUi.Wpf;
using OpenVSRO.SroUi.Wpf.Controls;

namespace OpenVSRO.Certification.Portal.Modules;

// The module connections of the certification server, and the bodies and cords with their states.
internal sealed class SessionsModule : IPortalModule
{
    private readonly PortalContext _ctx;
    private readonly Grid _view = Ui.Grid("*,*", "*,*");
    private readonly TableView _sessions = new([
        ("#", 50), ("Module", 150), ("Body", 70), ("Remote", 170), ("Handshake", 115), ("Connected", 150), ("In", 70), ("Out", 70),
        ("Last packet", 0),
    ], emptyText: "No module is connected");
    private readonly TableView _bodies = new([
        ("Body", 60), ("Module", 150), ("Machine", 130), ("Port", 70), ("Certifier", 100), ("State", 0),
    ], emptyText: "No certification tables loaded");
    private readonly TableView _cords = new([
        ("Cord", 60), ("Child", 150), ("Parent", 150), ("Bind", 80), ("State", 0),
    ], emptyText: "No certification tables loaded");
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private TextBlock _sessionsTitle = new();
    // Raw states of the shown body rows (row arrays compare by reference).
    private readonly Dictionary<string?[], uint> _bodyStates = [];

    public SessionsModule(PortalContext ctx)
    {
        _ctx = ctx;
        SroBorder sessions = Ui.Card("Connected to this server", _sessions, out _sessionsTitle);
        _sessionsTitle.Tip("TCP connections to the certification server itself. Only the modules certified by it connect here "
                           + "(the GlobalManager, and MachineManagers whose certifier is this server); the others connect to "
                           + "their own certifier. Server bodies below lists them all.");
        _bodies.CellBrush = (row, col) => col == 5 && _bodyStates.TryGetValue(row, out uint st) ? StateText.BodyBrush(st) : null;
        _cords.CellBrush = (row, col) => col == 4 ? StateText.CordBrush(row[4] == BodyState.CordName(BodyState.CordEstablished) ? BodyState.CordEstablished : 0) : null;
        Grid.SetColumnSpan(sessions, 2);
        sessions.Margin = new Thickness(16, 16, 16, 8);
        _view.Children.Add(sessions);

        SroBorder bodies = Ui.Card("Server bodies", _bodies, out _);
        bodies.Margin = new Thickness(16, 8, 8, 16);
        Grid.SetRow(bodies, 1);
        _view.Children.Add(bodies);

        SroBorder cords = Ui.Card("Server cords", _cords, out _);
        cords.Margin = new Thickness(8, 8, 16, 16);
        Grid.SetRow(cords, 1);
        Grid.SetColumn(cords, 1);
        _view.Children.Add(cords);

        _ctx.SessionsChanged += Refresh;
        _ctx.TopologyChanged += Refresh;
        _ctx.ServerChanged += Refresh;
        _timer.Tick += (_, _) => RefreshSessions();
    }

    public string Title => "Sessions";
    public string Tip => "Module connections, bodies and cords";
    public FrameworkElement View => _view;

    public void Activated()
    {
        Refresh();
        _timer.Start();
    }

    public void Deactivated() => _timer.Stop();

    public bool OnKey(KeyEventArgs e) => false;

    private void Refresh()
    {
        RefreshSessions();
        List<string?[]> bodies = [];
        _bodyStates.Clear();
        List<string?[]> cords = [];
        lock (_ctx.Host.TopologyLock)
        {
            if (_ctx.Host.Topology is { } t)
            {
                string Name(ushort id) => t.Body(id) is { } b ? $"{id}-{t.ModuleName(b.ModuleId)}" : id.ToString(CultureInfo.InvariantCulture);
                foreach (ServerBody b in t.Bodies.OrderBy(b => b.Id))
                {
                    string?[] row =
                    [
                        b.Id.ToString(CultureInfo.InvariantCulture), t.ModuleName(b.ModuleId), t.Machine(b.MachineId)?.Name ?? "?",
                        b.BindPort.ToString(CultureInfo.InvariantCulture), b.CertifierId.ToString(CultureInfo.InvariantCulture),
                        b.Id == t.CertBody?.Id ? "This server · Blue" : StateText.BodyLong(b.State),
                    ];
                    _bodyStates[row] = b.State;
                    bodies.Add(row);
                }
                foreach (ServerCord c in t.Cords.OrderBy(c => c.Id))
                {
                    cords.Add([
                        c.Id.ToString(CultureInfo.InvariantCulture), Name(c.ChildId), Name(c.ParentId),
                        c.BindType != 0 ? "private" : "public", BodyState.CordName(c.State),
                    ]);
                }
            }
        }
        _bodies.SetRows(bodies);
        _cords.SetRows(cords);
    }

    private void RefreshSessions()
    {
        List<SessionInfo> list = _ctx.Host.Sessions();
        Ui.SetText(_sessionsTitle, $"CONNECTED TO THIS SERVER · {list.Count}");
        _sessions.SetRows([.. list.Select(s => new string?[]
        {
            s.Id.ToString(CultureInfo.InvariantCulture), s.Module ?? "—", s.BodyId?.ToString(CultureInfo.InvariantCulture) ?? "—",
            s.Remote.ToString(), s.Handshaked ? "done" : "waiting", s.Connected.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
            s.PacketsIn.ToString(CultureInfo.InvariantCulture), s.PacketsOut.ToString(CultureInfo.InvariantCulture),
            Ago(s.LastPacket),
        })]);
    }

    private static string Ago(DateTime t)
    {
        TimeSpan d = DateTime.Now - t;
        return d.TotalSeconds < 60 ? $"{(int)d.TotalSeconds} s ago" : d.TotalMinutes < 60 ? $"{(int)d.TotalMinutes} min ago" : $"{(int)d.TotalHours} h ago";
    }
}
