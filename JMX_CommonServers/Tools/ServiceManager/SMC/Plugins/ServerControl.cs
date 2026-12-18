using OpenVSRO.BSNet;
using OpenVSRO.ServerFramework;
using OpenVSRO.SMC.Core;
using OpenVSRO.SMC.UI;

namespace OpenVSRO.SMC.Plugins;

// The "ServerControl" plugin (CServerControlWindow): the architecture view, the pings of the
// bodies (0x7005) and machines (0x7009) every 5 s and the answers of the server commands.
public sealed class ServerControl : PluginPage
{
    public const ushort MsgFacultyReq = 0x7005;
    public const ushort MsgLaunchReq = 0x7006;
    public const ushort MsgShutdownReq = 0x7007;
    public const ushort MsgServiceReq = 0x7008;
    public const ushort MsgMachineStatusReq = 0x7009;
    public const ushort MsgChangeShardDataReq = 0x7010;
    public const ushort MsgSetShardServiceReq = 0x7011;
    public const ushort MsgQueryShardServiceReq = 0x7012;
    public const ushort MsgRefreshArticleReq = 0x7202;
    public const ushort MsgRefreshFranchiseIPReq = 0x7205;
    public const ushort MsgShutdownSaveReq = 0x7308;
    public const ushort MsgSuspectedUserReq = 0x4014;

    private const byte ResultOk = 1;
    private const byte ResultFail = 2;

    private static readonly string[] s_launchErrors =
        ["invalid module id", "invalid path : create process failed", "relaymsg failed", "invalid server id"];
    private static readonly string[] s_shutdownErrors =
        ["invalid module id", "cannot find process", "relaymsg failed", "invalid server id"];
    private static readonly string[] s_serviceErrors = ["relaymsg failed", "invalid server", "abnormal condition"];
    private static readonly string[] s_serviceOperations = ["START_SERVICE", "STOP_SERVICE"];

    private readonly ArchitectureView _view;
    private readonly System.Windows.Forms.Timer _pingTimer = new() { Interval = 5000 };

    public override string Name => "ServerControl";

    public ServerControl(SmcContext context) : base(context)
    {
        AutoScroll = false;
        _view = new ArchitectureView(Arch, Net, Setting) { Dock = DockStyle.Fill };
        Controls.Add(_view);

        RegisterHandler(0xB005, OnFacultyAck);
        RegisterHandler(0x2005, (_, massive) => OnServerStatus());
        RegisterHandler(0xB006, msg => OnProcessAck(msg, "launch", s_launchErrors));
        RegisterHandler(0xB007, msg => OnProcessAck(msg, "shutdown", s_shutdownErrors));
        RegisterHandler(0xB308, msg => OnProcessAck(msg, "shutdown", s_shutdownErrors));
        RegisterHandler(0xB008, OnServiceAck);
        RegisterHandler(0xB009, OnMachineStatusAck);
        RegisterHandler(0xB202, OnRefreshArticleAck);
        RegisterHandler(0xB205, OnRefreshFranchiseIPAck);
        RegisterHandler(0xB010, OnChangeShardDataAck);
        RegisterHandler(0xB012, OnQueryShardServiceAck);
        RegisterHandler(0xB011, OnSetShardServiceAck);
        RegisterHandler(0x8014, OnSuspectedUserAck);

        _pingTimer.Tick += (_, _) => OnPingTimer();
        _pingTimer.Start();
        Net.SendMsg(new Msg(MsgQueryShardServiceReq));
    }

    private static string ErrorText(string[] table, byte byError) =>
        byError >= 1 && byError <= table.Length ? table[byError - 1] : string.Empty;

    // Pings every running body but the division's own servers (a body that is not running has
    // no ping pending) and asks the running MachineManagers for their machine's figures.
    private void OnPingTimer()
    {
        CertModule? globalManager = Arch.FindModuleByName("GlobalManager");
        CertModule? certification = Arch.FindModuleByName("Certification");
        CertModule? machineManager = Arch.FindModuleByName("MachineManager");
        foreach (ServerBody body in Arch.ServerBodies)
        {
            if (body.Module == globalManager || body.Module == certification || body.Module == machineManager)
                continue;
            SmServerFaculty? faculty = Arch.GetServerFaculty(body.Id);
            if (faculty == null)
                continue;
            if (body.State is ArchitectureView.StateOperating or ArchitectureView.StateStandby)
            {
                ++faculty.Pending;
                Msg msg = new(MsgFacultyReq);
                msg.WriteUInt16(body.Id);
                Net.SendMsg(msg);
            }
            else
            {
                faculty.Pending = 0;
            }
        }
        foreach (CertMachine machine in Arch.Machines)
        {
            ServerBody? manager = Arch.FindServerBody(machine.MachineManagerId);
            if (manager == null)
                continue;
            if (manager.State is ArchitectureView.StateOperating or ArchitectureView.StateStandby)
            {
                Msg msg = new(MsgMachineStatusReq);
                msg.WriteUInt16(manager.Id);
                Net.SendMsg(msg);
            }
        }
        _view.Invalidate();
    }

    // {BYTE result, WORD body, DWORD ms when result 1}.
    private void OnFacultyAck(Msg msg)
    {
        byte byResult = msg.ReadByte();
        ushort wBodyId = msg.ReadUInt16();
        if (byResult == ResultOk)
            _view.OnFacultyAck(wBodyId, msg.ReadUInt32());
    }

    // A body changed state (the console has updated the architecture already).
    private void OnServerStatus()
    {
        _view.LaunchPendingGameServers();
        _view.Invalidate();
    }

    private string BodyText(ushort wBodyId)
    {
        ServerBody? body = Arch.FindServerBody(wBodyId);
        return body != null ? $"^3{wBodyId}:^4{body.Module?.Name}" : $"^3{wBodyId}";
    }

    // Launch / shutdown answers: {BYTE 1, WORD body} or {BYTE 2, BYTE error, WORD body}.
    private void OnProcessAck(Msg msg, string what, string[] errors)
    {
        byte byResult = msg.ReadByte();
        if (byResult == ResultOk)
        {
            ushort wBodyId = msg.ReadUInt16();
            Notify($"{what} server success : {BodyText(wBodyId)}");
        }
        else
        {
            byte byError = msg.ReadByte();
            ushort wBodyId = msg.ReadUInt16();
            Fatal($"{what} server failed : {BodyText(wBodyId)} - ^2{ErrorText(errors, byError)}");
        }
    }

    // {BYTE result, BYTE error, BYTE operation, WORD body}.
    private void OnServiceAck(Msg msg)
    {
        byte byResult = msg.ReadByte();
        byte byError = msg.ReadByte();
        byte byOperation = msg.ReadByte();
        ushort wBodyId = msg.ReadUInt16();
        string operation = ErrorText(s_serviceOperations, byOperation);
        if (byResult == ResultOk)
            Notify($"operate [{operation}] success : {BodyText(wBodyId)}");
        else
            Fatal($"operate [{operation}] failed : {BodyText(wBodyId)} - ^2{ErrorText(s_serviceErrors, byError)}");
    }

    // {BYTE 1, WORD MachineManager, DWORD figures[8]} or {BYTE 2, BYTE error, WORD MachineManager}.
    private void OnMachineStatusAck(Msg msg)
    {
        byte byResult = msg.ReadByte();
        if (byResult == ResultFail)
        {
            byte byError = msg.ReadByte();
            ServerBody? failed = Arch.FindServerBody(msg.ReadUInt16());
            if (failed == null)
                return;
            string machine = failed.Machine?.Name ?? string.Empty;
            switch (byError)
            {
                case 1:
                    Fatal($"cannot query machine status : ^4{machine} - ^2invalid machine manager");
                    break;
                case 2:
                    Fatal($"cannot query machine status : ^4{machine} - ^2relaymsg");
                    break;
                case 3:
                    Fatal($"cannot query machine status : ^4{machine} - ^machine manager internal error");
                    break;
            }
            return;
        }
        ServerBody? body = Arch.FindServerBody(msg.ReadUInt16());
        SmMachineStatus? status = body?.Machine != null ? Arch.GetMachineStatus(body.Machine.Id) : null;
        if (status == null)
        {
            msg.SkipRemaining();
            return;
        }
        for (int i = 0; i < 8; ++i)
            status.Values[i] = msg.ReadUInt32();
        _view.Invalidate();
    }

    // {WORD GatewayServer, BYTE result}.
    private void OnRefreshArticleAck(Msg msg)
    {
        ushort wBodyId = msg.ReadUInt16();
        byte byResult = msg.ReadByte();
        ServerBody? body = Arch.FindServerBody(wBodyId);
        if (body == null)
            return;
        if (byResult == ResultOk)
            Notify($"article refreshed : ^3{wBodyId}:^4{body.Module?.Name}");
        else
            Fatal($"article refresh failed!!!! : ^3{wBodyId}:^4{body.Module?.Name}");
    }

    // {BYTE result, DWORD count when 1}.
    private void OnRefreshFranchiseIPAck(Msg msg)
    {
        if (msg.ReadByte() != ResultOk)
        {
            Fatal("franchise ip data refreshed failed!!");
            return;
        }
        Notify($"franchise ip data refreshed success: ^4{msg.ReadUInt32()}^0");
    }

    // {BYTE 2} or {BYTE result, WORD shard, BYTE 0, string name} / {..., BYTE 1, WORD max user}.
    private void OnChangeShardDataAck(Msg msg)
    {
        if (msg.ReadByte() == ResultFail)
        {
            Fatal("change shard data failed !!!!");
            return;
        }
        ushort wShardId = msg.ReadUInt16();
        byte byChange = msg.ReadByte();
        CertShard? shard = Arch.FindShard(wShardId);
        if (shard == null)
        {
            msg.SkipRemaining();
            Fatal("change shard data changed .. but invalid shard id (");
            return;
        }
        if (byChange != 0)
        {
            ushort wMaxUser = msg.ReadUInt16();
            Notify($"shard [^2{shard.Name}^0] max user changed : ^4{shard.MaxUser}^0 -> ^2{wMaxUser}");
            shard.MaxUser = wMaxUser;
        }
        else
        {
            string name = msg.ReadString();
            Notify($"shard [^2{shard.Name}^0] name changed : ^4{shard.Name}^0 -> ^2{name}");
            shard.Name = name;
            _view.RefreshShardTitles();
        }
    }

    // {BYTE 2} or {BYTE result, (BYTE 1, WORD shard, BYTE type)..., BYTE 0}.
    private void OnQueryShardServiceAck(Msg msg)
    {
        if (msg.ReadByte() == ResultFail)
        {
            Fatal("query shard service type failed...");
            return;
        }
        while (msg.ReadByte() != 0)
        {
            ushort wShardId = msg.ReadUInt16();
            byte byType = msg.ReadByte();
            Arch.SetShardServiceType(wShardId, byType);
        }
        _view.Invalidate();
    }

    // {BYTE 2} or {BYTE result, WORD shard, BYTE type}.
    private void OnSetShardServiceAck(Msg msg)
    {
        if (msg.ReadByte() == ResultFail)
        {
            Fatal("change shard service type failed...");
            return;
        }
        ushort wShardId = msg.ReadUInt16();
        byte byType = msg.ReadByte();
        Notify($"change shard service type success : {Arch.FindShard(wShardId)?.Name ?? string.Empty}");
        Arch.SetShardServiceType(wShardId, byType);
        _view.Invalidate();
    }

    // 0x8014 of the shard manager: {DWORD result, WORD shard, DWORD command, DWORD count, DWORD JID...}.
    private void OnSuspectedUserAck(Msg msg)
    {
        uint dwResult = msg.ReadUInt32();
        ushort wShardId = msg.ReadUInt16();
        uint dwCommand = msg.ReadUInt32();
        uint dwCount = msg.ReadUInt32();
        CertShard? shard = Arch.FindShard(wShardId);
        if (shard == null)
        {
            msg.SkipRemaining();
            Fatal($"Not found [ {wShardId} ]Shard!!");
            return;
        }
        if (dwResult == ResultFail)
        {
            msg.SkipRemaining();
            Fatal($"Failed to Investigate suspect user!! [ {wShardId} ]{shard.Name} Command[ {dwCommand} ]");
            return;
        }
        string command = dwCommand switch
        {
            ArchitectureView.SuspectedRegister => "Register",
            ArchitectureView.SuspectedUnregister => "Unregister",
            ArchitectureView.SuspectedShow => "Show Registered",
            _ => string.Empty,
        };
        System.Text.StringBuilder list = new();
        for (uint i = 0; i < dwCount && msg.UnreadSize >= 4; ++i)
            list.Append(unchecked((int)msg.ReadUInt32())).Append(", ");
        Fatal($"[ {wShardId} ]{shard.Name} ==> {command} suspect user count[ {dwCount} ] : {list}");
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _pingTimer.Dispose();
        base.Dispose(disposing);
    }
}

// The kinds of figure of the architecture view.
public enum FigureKind
{
    Division = 0,   // "Common[<division>]": the division's bodies outside the shards
    Shard = 1,      // "Shard[<name>]": the bodies of a shard
    Machine = 2,    // "ServerMachine [n] - [n+6]": up to 7 machines
}

// One figure of the view.
public sealed class ArchFigure
{
    public Rectangle Rc;                    // in view coordinates
    public FigureKind Kind;
    public CertDivision? Division;
    public CertShard? Shard;
    public bool Expanded;
    public readonly Size[] Sizes = new Size[2];    // collapsed / expanded
    public bool AlarmEnabled = true;
    public Color Fill;
    public Color Shadow;
    public Color Border = Color.Black;
    public Color Selected = Color.Blue;
    public readonly List<ServerBody> Bodies = [];
    public readonly List<CertMachine> MachineList = [];
    public Point Home;
    public bool Visible = true;
    // 1: launched with "All - AutoStart Process" (or with ApplyAutoStartService); the view
    // starts the service once every body runs; 2: done.
    public int AutoStart;
    public string Title = string.Empty;     // with colour codes
    public string FigureName = string.Empty;
}

// The view of the server architecture (CArchitectureView): a figure for the division, one per
// shard and one per 7 machines, which can be dragged, expanded (their bodies with state,
// response time and cords) and hidden; the view scrolls by dragging the background. The
// figure menus launch and shut down processes and start and stop the service.
public sealed class ArchitectureView : Control
{
    public const int StateOffline = 0;
    public const int StateStandby = 4;
    public const int StateOperating = 5;
    public const int StateClosed = 8;
    public const uint SuspectedRegister = 0;
    public const uint SuspectedUnregister = 1;
    public const uint SuspectedShow = 2;

    private const int RowHeight = 70;
    private const int MachinesPerFigure = 7;
    private const int MaxPendingPings = 5;
    private const uint LockLaunch = 10000;
    private const uint LockShutdown = 10000;
    private const uint LockShutdownSave = 60000;
    private const uint LockService = 1000;
    private const int WaitAgentShutdown = 4000;
    private const int WaitGameServerSave = 60000;
    private const int LayoutVersion = 2;
    private const string GameServer = "SR_GameServer";
    private const string ExceptedShardFile = "ExceptedMonitoringShard.txt";
    private const string SuspectedUserFile = "SuspectedUserJID.txt";
    // 0x7203 adds a manager ID and opcode before the command / count pair.
    private const int MaxSuspectedJIDs = (4096 - Msg.HeaderSize - 2 * 2 - 2 * 4) / 4;

    private readonly SmcArchitecture _arch;
    private readonly SmcNet _net;
    private readonly SmcSetting _setting;
    private readonly AlarmForm _alarm;
    private readonly List<ArchFigure> _figures = [];
    private readonly List<ArchFigure> _drawOrder = [];
    private readonly Dictionary<ushort, (long Start, uint Timeout)> _locks = [];
    private readonly SortedDictionary<ushort, ArchFigure> _pendingLaunch = [];
    private readonly HashSet<string> _exceptedShards = new(StringComparer.Ordinal);
    private readonly Icon?[] _stateIcons = new Icon?[8];
    private readonly Icon?[] _allRunningIcons = new Icon?[2];
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 500 };
    private readonly bool _bDetailStatistics;
    private readonly Font _bigFont = new(Dlu.DefaultFont.FontFamily, 18f, FontStyle.Regular, GraphicsUnit.Point);

    private ArchFigure? _selected;
    private bool _bDragging;
    private bool _bScrolling;
    private Point _last;
    private Point _scroll;
    private bool _bBlink;
    private long _blinkTick;
    private bool _bWaiting;     // in a shutdown wait: no right-click menus

    public ArchitectureView(SmcArchitecture arch, SmcNet net, SmcSetting setting)
    {
        _arch = arch;
        _net = net;
        _setting = setting;
        DoubleBuffered = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw, true);
        Font = Dlu.DefaultFont;
        _bDetailStatistics = arch.HasPermission("Detail_Statistics");
        _alarm = new AlarmForm(arch);

        int[] stateIconIds = [103, 107, 109, 104, 110, 108, 106, 105];
        for (int i = 0; i < stateIconIds.Length; ++i)
            _stateIcons[i] = LoadIcon(stateIconIds[i]);
        _allRunningIcons[0] = LoadIcon(114);
        _allRunningIcons[1] = LoadIcon(115);

        BuildFigures();
        LoadLayout();
        LoadExceptedShards();
        _timer.Tick += (_, _) => OnTimer();
        _timer.Start();
    }

    private static Icon? LoadIcon(int nId)
    {
        Stream? stream = typeof(ArchitectureView).Assembly.GetManifestResourceStream($"{nId}.ico");
        return stream != null ? new Icon(stream) : null;
    }

    private string LayoutPath => Path.Combine(_setting.CurrentDir.Length != 0 ? _setting.CurrentDir : ".", "SMC_ServerControl.cfg");

    private void BuildFigures()
    {
        CertDivision? division = _arch.Divisions.FirstOrDefault();
        if (division != null)
        {
            _figures.Add(new ArchFigure
            {
                Kind = FigureKind.Division,
                Rc = new Rectangle(10, 10, 180, 60),
                Home = new Point(10, 10),
                Fill = Color.FromArgb(200, 200, 200),
                Shadow = Color.FromArgb(120, 120, 120),
                Title = $"^3Common[^0{division.Name}^3]",
                FigureName = $"Common[{division.Name}]",
                Division = division,
                Sizes = { [0] = new Size(180, 80) },
            });
        }
        int x = 200;
        foreach (CertShard shard in _arch.Shards)
        {
            ArchFigure figure = new()
            {
                Kind = FigureKind.Shard,
                Rc = new Rectangle(x, 10, 180, 80),
                Home = new Point(x, 10),
                Shard = shard,
                Fill = Color.FromArgb(200, 200, 255),
                Shadow = Color.FromArgb(120, 120, 140),
            };
            figure.Sizes[0] = new Size(180, 80);
            _figures.Add(figure);
            x += 190;
        }
        RefreshShardTitles();
        ArchFigure? machines = null;
        int nMachine = 0;
        foreach (CertMachine machine in _arch.Machines)
        {
            if (machines == null || nMachine % MachinesPerFigure == 0)
            {
                machines = new ArchFigure
                {
                    Kind = FigureKind.Machine,
                    Rc = new Rectangle(x, 10, 230, 80),
                    Home = new Point(x, 10),
                    Fill = Color.FromArgb(255, 255, 200),
                    Shadow = Color.FromArgb(120, 120, 140),
                    Title = $"^3ServerMachine [^0{nMachine}^3] - [^0{nMachine + 6}^3]",
                    FigureName = $"ServerMachine [{nMachine}] - [{nMachine + 6}]",
                };
                machines.Sizes[0] = new Size(230, 80);
                _figures.Add(machines);
                x += 240;
            }
            machines.MachineList.Add(machine);
            ++nMachine;
        }
        CertModule? machineManager = _arch.FindModuleByName("MachineManager");
        CertModule? certification = _arch.FindModuleByName("Certification");
        foreach (ArchFigure figure in _figures)
        {
            foreach (ServerBody body in _arch.ServerBodies)
            {
                if (figure.Kind == FigureKind.Machine || body.Module == machineManager || body.Module == certification)
                    continue;
                if (figure.Kind == FigureKind.Division ? figure.Division == body.Division && body.Shard == null
                                                       : figure.Shard == body.Shard)
                    figure.Bodies.Add(body);
            }
            int nRows = figure.Kind == FigureKind.Machine ? figure.MachineList.Count : figure.Bodies.Count;
            figure.Sizes[1] = new Size(figure.Sizes[0].Width, RowHeight * nRows + figure.Sizes[0].Height);
            _drawOrder.Add(figure);
            if (figure.Kind != FigureKind.Machine)
            {
                List<ServerBody> sorted = [.. figure.Bodies.OrderBy(b => b.ModuleId)];
                figure.Bodies.Clear();
                figure.Bodies.AddRange(sorted);
            }
        }
    }

    public void RefreshShardTitles()
    {
        foreach (ArchFigure figure in _figures.Where(f => f.Kind == FigureKind.Shard))
        {
            figure.Title = $"^3Shard[^0{figure.Shard!.Id}^3][^0{figure.Shard.Name}^3]";
            figure.FigureName = $"Shard[{figure.Shard.Name}]";
        }
        Invalidate();
    }

    // ---- drawing ----

    private Icon? StateIcon(int nState) => nState >= 0 && nState < _stateIcons.Length ? _stateIcons[nState] : _stateIcons[0];

    private static void DrawIcon(Graphics g, Icon? icon, int x, int y, int nSize)
    {
        if (icon != null)
            g.DrawIcon(icon, new Rectangle(x, y, nSize, nSize));
    }

    private void DrawText(Graphics g, int x, int y, string text) => ColorText.Draw(g, Font, text, new Point(x, y));

    // Text on a coloured band (the original's opaque text).
    private void OpaqueText(Graphics g, int x, int y, string text, Color back, Color fore) =>
        TextRenderer.DrawText(g, text, Font, new Point(x, y), fore, back, TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);

    private static System.Drawing.Drawing2D.GraphicsPath RoundRect(Rectangle rc, int nRadius)
    {
        System.Drawing.Drawing2D.GraphicsPath path = new();
        int d = nRadius * 2;
        if (d <= 0 || rc.Width < d || rc.Height < d)
        {
            path.AddRectangle(rc);
            return path;
        }
        path.AddArc(rc.Left, rc.Top, d, d, 180, 90);
        path.AddArc(rc.Right - d, rc.Top, d, d, 270, 90);
        path.AddArc(rc.Right - d, rc.Bottom - d, d, d, 0, 90);
        path.AddArc(rc.Left, rc.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    private static void FillOutline(Graphics g, Rectangle rc, int nRadius, Color fill, Color border, float fPen)
    {
        using System.Drawing.Drawing2D.GraphicsPath path = RoundRect(rc, nRadius);
        using SolidBrush brush = new(fill);
        using Pen pen = new(border, fPen);
        g.FillPath(brush, path);
        g.DrawPath(pen, path);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(SystemColors.Control);
        foreach (ArchFigure figure in _drawOrder)
        {
            if (!figure.Visible)
                continue;
            DrawFigureFrame(g, figure);
            switch (figure.Kind)
            {
                case FigureKind.Division:
                    DrawDivisionFigure(g, figure);
                    break;
                case FigureKind.Shard:
                    DrawShardFigure(g, figure);
                    break;
                default:
                    DrawMachineFigure(g, figure);
                    break;
            }
        }
        if (Environment.TickCount64 - _blinkTick > 500)
        {
            _bBlink = !_bBlink;
            _blinkTick = Environment.TickCount64;
        }
        if (_alarm.NoMoreAlarm && _bBlink)
        {
            using (SolidBrush band = new(Color.FromArgb(200, 200, 200)))
                g.FillRectangle(band, 0, 0, ClientSize.Width, 40);
            TextRenderer.DrawText(g, "alarm deactivated !!", _bigFont, Point.Empty, Color.Red, TextFormatFlags.NoPrefix);
        }
    }

    // Shadow, frame (thick in the selection colour when selected) and the expand button
    // (yellow when expanded).
    private void DrawFigureFrame(Graphics g, ArchFigure figure)
    {
        Rectangle rc = figure.Rc;
        rc.Offset(-_scroll.X, -_scroll.Y);
        Rectangle shadow = rc;
        shadow.Offset(6, 6);
        FillOutline(g, shadow, 4, figure.Shadow, figure.Shadow, 1);
        if (figure == _selected)
            FillOutline(g, rc, 4, figure.Fill, figure.Selected, 3);
        else
            FillOutline(g, rc, 4, figure.Fill, figure.Border, 1);
        Rectangle button = new(rc.Right - 16, rc.Top + 6, 16, 16);
        using SolidBrush brush = new(figure.Expanded ? Color.Yellow : Color.Gray);
        g.FillRectangle(brush, button);
        g.DrawRectangle(Pens.Black, button);
    }

    // One body row: state icon, ID and module, and for a running body its response time and
    // cords; a locked body gets a frame and a cross that fade out.
    private void DrawBody(Graphics g, ServerBody body, int x, int y, int nWidth)
    {
        int nProgress = GetControlLockProgress(body.Id);
        Color lockColor = Blend(SystemColors.Control, nProgress);
        bool bLocked = IsControlLocked(body.Id);
        if (bLocked)
            FillOutline(g, new Rectangle(x + 3, y - 2, 36, 36), 4, lockColor, lockColor, 3);
        int xIcon = x + 5;
        DrawIcon(g, StateIcon(body.State), xIcon, y, 32);
        DrawText(g, x + 40, y, $"{body.Id:00}:^{(body.State != StateOperating ? 0 : 4)}{body.Module?.Name}");
        if (body.State is StateOperating or StateStandby)
        {
            SmServerFaculty? faculty = _arch.GetServerFaculty(body.Id);
            if (faculty != null)
            {
                DrawText(g, x + 40, y + 12, $"Faculty [{faculty.Pending}] : {faculty.ResponseTime} ms");
                if (faculty.Pending > MaxPendingPings)
                    DrawIcon(g, _stateIcons[6], xIcon, y, 32);
            }
            _arch.CountServerCords(body.Id, out uint nCords, out uint nUp, out uint nDown);
            DrawText(g, x + 40, y + 24, $"Cord(^4{nCords:00}^0) : ^4{nUp:00}^0 - ^2{nDown:00}^0");
        }
        if (bLocked)
        {
            using Pen cross = new(lockColor, 3);
            g.DrawLine(cross, x + 15, y + 11, x + 25, y + 21);
            g.DrawLine(cross, x + 25, y + 11, x + 15, y + 21);
        }
        using Pen dot = new(Color.Gray) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dot };
        g.DrawLine(dot, xIcon, y - 4, x + nWidth - 5, y - 4);
    }

    // nPercent of the colour, the rest white.
    private static Color Blend(Color color, int nPercent)
    {
        nPercent = Math.Clamp(nPercent, 0, 100);
        int Mix(int c) => (c * nPercent + 255 * (100 - nPercent)) / 100;
        return Color.FromArgb(Mix(color.R), Mix(color.G), Mix(color.B));
    }

    private void DrawBodies(Graphics g, ArchFigure figure, int x, int y)
    {
        if (!figure.Expanded)
            return;
        int yRow = y + figure.Sizes[0].Height;
        foreach (ServerBody body in figure.Bodies)
        {
            DrawBody(g, body, x, yRow, figure.Rc.Width);
            yRow += RowHeight;
        }
    }

    private void DrawDivisionFigure(Graphics g, ArchFigure figure)
    {
        SmDivisionStatus? status = _arch.GetDivisionStatus(figure.Division!.Id);
        int x = figure.Rc.Left - _scroll.X;
        int y = figure.Rc.Top - _scroll.Y;
        DrawText(g, x + 24, y + 8, figure.Title);
        DrawIcon(g, _allRunningIcons[status?.AllRunning == true ? 1 : 0], x + 5, y + 5, 16);
        if (_bDetailStatistics && status != null)
        {
            DrawText(g, x + 5, y + 24, $"Content User : ^4{status.UserCount:0000}");
            DrawText(g, x + 5, y + 36, $"Daily Visited User : ^4{status.DailyVisitors:0000}");
            DrawText(g, x + 5, y + 48, $"Total Visited User : ^4{status.TotalVisitors:0000}");
        }
        DrawBodies(g, figure, x, y);
    }

    private void DrawShardFigure(Graphics g, ArchFigure figure)
    {
        CertShard shard = figure.Shard!;
        SmShardStatus? status = _arch.GetShardStatus(shard.Id);
        int x = figure.Rc.Left - _scroll.X;
        int y = figure.Rc.Top - _scroll.Y;
        DrawText(g, x + 24, y + 8, figure.Title);
        DrawIcon(g, _allRunningIcons[status?.AllRunning == true ? 1 : 0], x + 5, y + 5, 16);
        string type = _arch.GetShardServiceType(shard.Id) switch
        {
            SmcArchitecture.ShardServiceOperating => "^4Operating",
            SmcArchitecture.ShardServiceExamine => "^2Examine",
            SmcArchitecture.ShardServiceHidden => "^5Hidden",
            _ => "Unknown",
        };
        DrawText(g, x + 5, y + 24, $"Service Type : {type}");
        if (_bDetailStatistics && status != null)
        {
            DrawText(g, x + 5, y + 36, $"Shard User : ^4{status.UserCount:0000} ^0/ {shard.MaxUser:0000}");
            DrawText(g, x + 5, y + 48, $"Active Character : ^4{status.Dw4:0000}");
            DrawText(g, x + 5, y + 60, $"Agent Passive Client : ^4{status.Dw8:0000}");
        }
        DrawBodies(g, figure, x, y);
    }

    private void DrawMachineFigure(Graphics g, ArchFigure figure)
    {
        int x = figure.Rc.Left - _scroll.X;
        int y = figure.Rc.Top - _scroll.Y;
        DrawText(g, x + 24, y + 8, figure.Title);
        DrawText(g, x + 5, y + 24, $"count: {figure.MachineList.Count}");
        DrawIcon(g, _allRunningIcons[1], x + 5, y + 5, 16);
        if (!figure.Expanded)
            return;
        int yRow = y + figure.Sizes[0].Height;
        using Pen dot = new(Color.FromArgb(128, 128, 170)) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dot };
        foreach (CertMachine machine in figure.MachineList)
        {
            ServerBody? manager = _arch.FindServerBody(machine.MachineManagerId);
            int yText = yRow + 12;
            if (manager != null)
            {
                DrawIcon(g, StateIcon(manager.State), x + 5, yRow, 32);
                DrawText(g, x + 40, yRow, $"{machine.Id:00}:^4{machine.Name}");
                if (manager.State != 0)
                {
                    uint[] v = _arch.GetMachineStatus(machine.Id)?.Values ?? new uint[8];
                    DrawText(g, x + 40, yText, $"cpu(^2%^0) : ^4{v[0]}^0 - {v[1]} - {v[2]} - {v[3]}");
                    DrawText(g, x + 40, yRow + 24,
                         $"mem(^2mb^0) : ^4{v[4] / 0x100000:000}^0 - {v[5] / 0x100000:000} - {v[6] / 0x100000:000} - {v[7] / 0x100000:000}");
                }
                else
                {
                    OpaqueText(g, x + 40, yText, "MachineMgr offline", Color.FromArgb(128, 128, 0), Color.White);
                }
            }
            else
            {
                DrawIcon(g, _stateIcons[0], x + 5, yRow, 32);
                DrawText(g, x + 40, yRow, "^2Illegal machine");
                OpaqueText(g, x + 40, yText, $" -> {machine.Name}", Color.Red, Color.White);
            }
            g.DrawLine(dot, x + 5, yRow - 4, figure.Rc.Right - _scroll.X - 5, yRow - 4);
            yRow += RowHeight;
        }
    }

    // ---- mouse ----

    // The topmost visible figure (in creation order, from the last) at the point.
    private ArchFigure? HitTest(Point pt)
    {
        pt.Offset(_scroll);
        for (int i = _figures.Count - 1; i >= 0; --i)
        {
            if (_figures[i].Visible && _figures[i].Rc.Contains(pt))
                return _figures[i];
        }
        return null;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Left)
            OnLeftDown(e.Location);
        else if (e.Button == MouseButtons.Right && !_bWaiting)
            OnRightDown(e.Location);
    }

    private void OnLeftDown(Point pt)
    {
        ArchFigure? figure = HitTest(pt);
        _selected = figure;
        _last = pt;
        if (figure != null)
        {
            _drawOrder.Remove(figure);
            _drawOrder.Add(figure);
            if (!HitTestExpandButton(figure, pt))
            {
                Capture = true;
                _bDragging = true;
            }
            Invalidate();
            return;
        }
        _bScrolling = true;
        Capture = true;
        Cursor = Cursors.Hand;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if ((e.Button & MouseButtons.Left) == 0)
            return;
        int dx = e.X - _last.X;
        int dy = e.Y - _last.Y;
        if (_selected != null && _bDragging)
            _selected.Rc.Offset(dx, dy);
        else if (_bScrolling)
            _scroll.Offset(-dx, -dy);
        else
            return;
        Invalidate();
        _last = e.Location;
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left)
            return;
        Cursor = Cursors.Arrow;
        _selected = null;
        _bDragging = false;
        _bScrolling = false;
        Capture = false;
        Invalidate();
    }

    private bool HitTestExpandButton(ArchFigure figure, Point pt)
    {
        int nLeft = figure.Rc.Left - _scroll.X;
        int nTop = figure.Rc.Top - _scroll.Y;
        int nWidth = figure.Rc.Width;
        if (pt.X < nWidth + nLeft - 16 || pt.X >= nLeft + nWidth || pt.Y < nTop + 6 || pt.Y >= nTop + 22)
            return false;
        figure.Expanded = !figure.Expanded;
        figure.Rc.Size = figure.Sizes[figure.Expanded ? 1 : 0];
        Invalidate();
        return true;
    }

    public void OnFacultyAck(ushort wBodyId, uint dwResponseTime)
    {
        SmServerFaculty? faculty = _arch.GetServerFaculty(wBodyId);
        if (faculty == null)
        {
            SmcLog.Write(SmcLog.Fatal, $"unknown server faculty info: ^4{wBodyId}");
            return;
        }
        faculty.ResponseTime = dwResponseTime;
        if (faculty.Pending > 0)
            --faculty.Pending;
        Invalidate();
    }

    // ---- menus ----

    private static ToolStripMenuItem Item(ToolStripItemCollection items, string text, Action action, bool bChecked = false)
    {
        ToolStripMenuItem item = new(text) { Checked = bChecked };
        item.Click += (_, _) => action();
        items.Add(item);
        return item;
    }

    private static void Separator(ToolStripItemCollection items) => items.Add(new ToolStripSeparator());

    private void ShowMenu(ContextMenuStrip menu, Action? closed = null)
    {
        menu.Closed += (_, _) =>
        {
            closed?.Invoke();
            Invalidate();
        };
        // Disposed once closed and its command ran.
        menu.Closed += (_, _) => BeginInvoke(menu.Dispose);
        menu.Show(Cursor.Position);
    }

    private void OnRightDown(Point pt)
    {
        ArchFigure? figure = HitTest(pt);
        ContextMenuStrip menu = new();
        ToolStripItemCollection items = menu.Items;
        if (figure != null)
        {
            _selected = figure;
            Invalidate();
            switch (figure.Kind)
            {
                case FigureKind.Division:
                    BuildDivisionMenu(items, figure);
                    break;
                case FigureKind.Shard:
                    BuildShardMenu(items, figure);
                    break;
                default:
                    Item(items, "Hide Figure", () => Hide(figure));
                    break;
            }
            ShowMenu(menu, () => _selected = null);
            return;
        }
        Item(items, "ResetScroll", () => _scroll = Point.Empty);
        Separator(items);
        Item(items, "RearrangeFigure", RearrangeFigures);
        Separator(items);
        if (_alarm.NoMoreAlarm)
            Item(items, "Reactivate Alarm", () => _alarm.NoMoreAlarm = false);
        else
            Item(items, "Deactivate Alarm", () => _alarm.NoMoreAlarm = true);
        if (_arch.HasPermission("Service_Start_Stop"))
        {
            Separator(items);
            Item(items, "Start All Service", StartAllService);
        }
        if (_arch.HasPermission("Change Shard ServiceType"))
        {
            Separator(items);
            Item(items, "Change Shard Service -> Operating", () =>
            {
                if (Ask("are you sure?"))
                    SetAllShardServiceType(SmcArchitecture.ShardServiceOperating);
            });
            Item(items, "Change Shard Service -> Examine", () =>
            {
                if (Ask("are you sure?"))
                    SetAllShardServiceType(SmcArchitecture.ShardServiceExamine);
            });
        }
        if (_arch.HasPermission("ServerProcess_All"))
        {
            Separator(items);
            Item(items, "Launch All Server", LaunchAllServers);
            Item(items, "Shutdown All Server", ShutdownAllServers);
        }
        Separator(items);
        Item(items, "Register Suspected User", () => SuspectedUser(0, SuspectedRegister));
        Item(items, "Unregister Suspected User", () => SuspectedUser(0, SuspectedUnregister));
        bool bSeparator = false;
        foreach (ArchFigure hidden in _figures.Where(f => !f.Visible))
        {
            if (!bSeparator)
            {
                Separator(items);
                bSeparator = true;
            }
            Item(items, $"Show : {hidden.FigureName}", () => hidden.Visible = true);
        }
        ShowMenu(menu);
    }

    private void Hide(ArchFigure figure)
    {
        figure.Visible = false;
        Invalidate();
    }

    private bool Ask(string text) =>
        MessageBox.Show(this, text, "warnning", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;

    private bool Permitted(string desc)
    {
        if (_arch.HasPermission(desc))
            return true;
        SmcLog.Write(SmcLog.Warning, "permission denied");
        return false;
    }

    private static string BodyItemText(ServerBody body) => $"[{body.Id}]{body.Module?.Name}";

    private void BuildDivisionMenu(ToolStripItemCollection items, ArchFigure figure)
    {
        Item(items, "Hide Figure", () => Hide(figure));
        Separator(items);
        ToolStripMenuItem launch = new($"Launch Processes [{figure.Bodies.Count}]");
        ToolStripMenuItem shutdown = new($"Shutdown Processes [{figure.Bodies.Count}]");
        items.Add(launch);
        items.Add(shutdown);
        Item(launch.DropDownItems, "All", () =>
        {
            if (!Permitted("ServerProcess_Launch_Shutdown") || !Ask("Launch Server Process\n\nare you sure?"))
                return;
            foreach (ServerBody body in figure.Bodies)
                LaunchServer(body);
        });
        Separator(launch.DropDownItems);
        Item(shutdown.DropDownItems, "All", () =>
        {
            if (!Permitted("ServerProcess_Launch_Shutdown") || !Ask("Shutdown Server Process\n\nare you sure?"))
                return;
            foreach (ServerBody body in figure.Bodies)
                ShutdownServer(body, false);
        });
        Separator(shutdown.DropDownItems);
        foreach (ServerBody body in figure.Bodies)
        {
            // Not the division's GlobalManager (the console's peer).
            if (body.Id == body.Division?.GlobalManagerId)
                continue;
            ushort wBodyId = body.Id;
            Item(launch.DropDownItems, BodyItemText(body), () => LaunchOneBody(wBodyId, null));
            Item(shutdown.DropDownItems, BodyItemText(body), () => ShutdownOneBody(wBodyId, false));
        }
        Separator(items);
        Item(items, "Start Service", () => OperateService(figure, true, false));
        Item(items, "Stop Service", () => OperateService(figure, false, false));
        Separator(items);
        if (_arch.HasPermission("Refresh Franchise IP"))
            Item(items, "Refresh Franchise IP Data (PC bang)", () => _net.SendMsg(new Msg(ServerControl.MsgRefreshFranchiseIPReq)));
        Item(items, "Refresh Article", () => _net.SendMsg(new Msg(ServerControl.MsgRefreshArticleReq)));
    }

    private void BuildShardMenu(ToolStripItemCollection items, ArchFigure figure)
    {
        CertShard shard = figure.Shard!;
        Item(items, "Hide Figure", () => Hide(figure));
        Separator(items);
        ToolStripMenuItem launch = new($"Launch Processes [{figure.Bodies.Count}]");
        items.Add(launch);
        Item(launch.DropDownItems, "All", () => LaunchShard(figure));
        if (_setting.ApplyAutoStartService)
        {
            Item(launch.DropDownItems, "All - AutoStart Process", () =>
            {
                LaunchShard(figure);
                figure.AutoStart = 1;
            });
        }
        Separator(launch.DropDownItems);
        ToolStripMenuItem shutdown = new($"Shutdown Processes [{figure.Bodies.Count}]");
        items.Add(shutdown);
        Item(shutdown.DropDownItems, "All", () => ShutdownShard(figure));
        Separator(shutdown.DropDownItems);
        foreach (ServerBody body in figure.Bodies)
        {
            ushort wBodyId = body.Id;
            Item(shutdown.DropDownItems, BodyItemText(body), () => ShutdownOneBody(wBodyId, true));
            Item(launch.DropDownItems, BodyItemText(body), () => LaunchOneBody(wBodyId, figure));
        }
        Separator(items);
        Item(items, "Start Service", () => OperateService(figure, true, false));
        Item(items, "Stop Service", () => OperateService(figure, false, false));
        Separator(items);
        if (figure.AlarmEnabled)
            Item(items, "Disable Alarm", () => figure.AlarmEnabled = false);
        else
            Item(items, "Enable Alarm", () => figure.AlarmEnabled = true);
        if (_arch.HasPermission("Change Shard Data"))
        {
            Separator(items);
            Item(items, "Change Name", () => ChangeShardData(shard, true));
            Item(items, "Change MaxUser", () => ChangeShardData(shard, false));
        }
        if (_arch.HasPermission("Change Shard ServiceType"))
        {
            Separator(items);
            byte byType = _arch.GetShardServiceType(shard.Id);
            Item(items, "Change Service Type -> Operating", () => SetShardServiceType(shard, SmcArchitecture.ShardServiceOperating),
                 byType == SmcArchitecture.ShardServiceOperating);
            Item(items, "Change Service Type -> Examine", () => SetShardServiceType(shard, SmcArchitecture.ShardServiceExamine),
                 byType == SmcArchitecture.ShardServiceExamine);
            Item(items, "Change Service Type -> Hidden", () => SetShardServiceType(shard, SmcArchitecture.ShardServiceHidden),
                 byType == SmcArchitecture.ShardServiceHidden);
        }
        Separator(items);
        Item(items, "Show Suspected User", () => SuspectedUser(shard.ManagerId, SuspectedShow));
    }

    // One body of a figure menu. shardFigure: a launch from a shard figure (sets its auto start).
    private void LaunchOneBody(ushort wBodyId, ArchFigure? shardFigure)
    {
        if (!Permitted("ServerProcess_Launch_Shutdown"))
            return;
        ServerBody? body = _arch.FindServerBody(wBodyId);
        if (body == null)
        {
            SmcLog.Write(SmcLog.Warning, "invalid server id");
            return;
        }
        if (!Ask("Launch Server Process\n\nare you sure?"))
            return;
        if (shardFigure != null)
            shardFigure.AutoStart = 1;
        LaunchServer(body);
    }

    // bSaveGameServer: a game server of a shard saves its users first.
    private void ShutdownOneBody(ushort wBodyId, bool bSaveGameServer)
    {
        if (!Permitted("ServerProcess_Launch_Shutdown"))
            return;
        ServerBody? body = _arch.FindServerBody(wBodyId);
        if (body == null)
        {
            SmcLog.Write(SmcLog.Warning, "invalid server id");
            return;
        }
        if (!Ask("Shutdown Server Process\n\nare you sure?"))
            return;
        if (bSaveGameServer && IsSameNameNoCase(body.Module?.Name, GameServer))
        {
            long start = Environment.TickCount64;
            ShutdownServer(body, true);
            PumpMessagesUntil(start, WaitGameServerSave);
            UnlockControl(body.Id);
        }
        ShutdownServer(body, false);
    }

    private void ChangeShardData(CertShard shard, bool bName)
    {
        using ChangeShardDataForm dialog = new(shard, bName);
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;
        Msg msg = new(ServerControl.MsgChangeShardDataReq);
        msg.WriteUInt16(shard.Id);
        msg.WriteByte(bName ? (byte)0 : (byte)1);
        if (bName)
            msg.WriteString(dialog.NewName);
        else
            msg.WriteUInt16(dialog.NewMaxUser);
        _net.SendMsg(msg);
    }

    private void SetShardServiceType(CertShard shard, byte byType)
    {
        if (!Ask("are you sure?"))
            return;
        Msg msg = new(ServerControl.MsgSetShardServiceReq);
        msg.WriteUInt16(shard.Id);
        msg.WriteByte(byType);
        _net.SendMsg(msg);
    }

    // ---- commands ----

    private static bool IsSameNameNoCase(string? name1, string name2) =>
        string.Equals(name1, name2, StringComparison.OrdinalIgnoreCase);

    private static bool IsGameServerModule(string? module) => string.Equals(module, GameServer, StringComparison.Ordinal);

    // Dispatches the messages (no right-click menus) until nElapse ms after start.
    private void PumpMessagesUntil(long start, int nElapse)
    {
        _bWaiting = true;
        try
        {
            while (Environment.TickCount64 - start < nElapse)
            {
                Application.DoEvents();
                Thread.Sleep(10);
            }
        }
        finally
        {
            _bWaiting = false;
        }
    }

    // The agent servers first, then the others but the game servers; the game servers save
    // their users, a minute later they are shut down.
    private void ShutdownShard(ArchFigure figure)
    {
        if (!Permitted("ServerProcess_Launch_Shutdown") || !Ask("Shutdown Server Process\n\nare you sure?"))
            return;
        CertModule? agentServer = _arch.FindModuleByName("AgentServer");
        int nCount = 0;
        for (int nPass = 0; nPass < 2; ++nPass)
        {
            foreach (ServerBody body in figure.Bodies)
            {
                if (body.State is StateOffline or StateClosed)
                    continue;
                if ((nPass == 0) != (body.Module == agentServer))
                    continue;
                if (!IsSameNameNoCase(body.Module?.Name, GameServer))
                    ShutdownServer(body, false);
                ++nCount;
            }
            if (nCount > 0 && nPass == 0)
            {
                SmcLog.Write(SmcLog.Notify, "wait ^44^0 seconds for shard servers save user data safely.. ");
                PumpMessagesUntil(Environment.TickCount64, WaitAgentShutdown);
            }
        }
        long start = Environment.TickCount64;
        List<ServerBody> gameServers = [.. figure.Bodies.Where(b => IsSameNameNoCase(b.Module?.Name, GameServer))];
        foreach (ServerBody body in gameServers)
            ShutdownServer(body, true);
        if (gameServers.Count == 0)
            return;
        PumpMessagesUntil(start, WaitGameServerSave);
        foreach (ServerBody body in gameServers)
        {
            UnlockControl(body.Id);
            ShutdownServer(body, false);
        }
    }

    // Launches every body of the shard; the game servers only once the shard manager is up (or
    // with it: they are launched when it reaches standby).
    private void LaunchShard(ArchFigure figure)
    {
        CertShard? shard = figure.Shard;
        if (shard == null)
            return;
        if (!Permitted("ServerProcess_Launch_Shutdown") || !Ask("Launch Server Process\n\nare you sure?"))
            return;
        foreach (ServerBody body in figure.Bodies)
        {
            ServerBody? manager = _arch.FindServerBody(shard.ManagerId);
            if (manager == null)
                return;
            LaunchWithManager(body, manager, figure);
        }
    }

    private void LaunchWithManager(ServerBody body, ServerBody manager, ArchFigure figure)
    {
        if ((manager.State >= StateStandby || !IsGameServerModule(body.Module?.Name)) &&
            LaunchServer(body) && body.Id == manager.Id)
            _pendingLaunch.TryAdd(body.Id, figure);
    }

    private void OnTimer()
    {
        long now = Environment.TickCount64;
        foreach (ushort wBodyId in _locks.Where(l => now - l.Value.Start > l.Value.Timeout).Select(l => l.Key).ToList())
            _locks.Remove(wBodyId);
        Invalidate();
        // The original starts the service of an auto-start figure while painting.
        if (_setting.ApplyAutoStartService)
        {
            foreach (ArchFigure figure in _figures.Where(f => f.Visible && f.AutoStart == 1))
                AutoStartService(figure);
        }
        CertModule? certification = _arch.FindModuleByName("Certification");
        CertModule? globalManager = _arch.FindModuleByName("GlobalManager");
        CertModule? machineManager = _arch.FindModuleByName("MachineManager");
        foreach (ArchFigure figure in _figures)
        {
            if (!figure.AlarmEnabled)
                continue;
            foreach (ServerBody body in figure.Bodies)
            {
                if (body.Module == certification || body.Module == globalManager || body.Module == machineManager)
                    continue;
                if (body.Shard != null &&
                    (_arch.GetShardServiceType(body.Shard.Id) == SmcArchitecture.ShardServiceHidden ||
                     IsExceptedShard(body.Shard.Name)))
                    continue;
                if (body.State is StateStandby or StateOperating)
                {
                    if (_arch.GetServerFaculty(body.Id)?.Pending > MaxPendingPings)
                        _alarm.Alarm(body.Id, true, "does not response");
                }
                else if (body.State == StateOffline)
                {
                    _alarm.Alarm(body.Id, true, "process is blind");
                }
            }
        }
    }

    private bool IsControlLocked(ushort wBodyId) => _locks.ContainsKey(wBodyId);

    // Percentage of the lock time that has passed, 0 when not locked.
    private int GetControlLockProgress(ushort wBodyId) =>
        _locks.TryGetValue(wBodyId, out (long Start, uint Timeout) l)
            ? (int)Math.Min(100, 100 * (Environment.TickCount64 - l.Start) / l.Timeout)
            : 0;

    private void UnlockControl(ushort wBodyId) => _locks.Remove(wBodyId);

    private void LockControl(ushort wBodyId, uint dwTimeout) => _locks[wBodyId] = (Environment.TickCount64, dwTimeout);

    // Every figure back at its home position, shown; no scroll.
    private void RearrangeFigures()
    {
        foreach (ArchFigure figure in _figures)
        {
            figure.Rc.Location = figure.Home;
            figure.Visible = true;
        }
        _scroll = Point.Empty;
        Invalidate();
    }

    // <console folder>\SMC_ServerControl.cfg: version 2, the figure count, per figure
    // {expanded, rectangle, visible, alarm enabled} and the scroll position (int32 each).
    private void SaveLayout()
    {
        try
        {
            using BinaryWriter writer = new(File.Create(LayoutPath));
            writer.Write(LayoutVersion);
            writer.Write(_figures.Count);
            foreach (ArchFigure figure in _figures)
            {
                writer.Write(figure.Expanded ? 1 : 0);
                writer.Write(figure.Rc.Left);
                writer.Write(figure.Rc.Top);
                writer.Write(figure.Rc.Right);
                writer.Write(figure.Rc.Bottom);
                writer.Write(figure.Visible ? 1 : 0);
                writer.Write(figure.AlarmEnabled ? 1 : 0);
            }
            writer.Write(_scroll.X);
            writer.Write(_scroll.Y);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    // The saved layout when it has the version and the figure count of now.
    private void LoadLayout()
    {
        try
        {
            if (!File.Exists(LayoutPath))
                return;
            using BinaryReader reader = new(File.OpenRead(LayoutPath));
            if (reader.ReadInt32() != LayoutVersion || reader.ReadInt32() != _figures.Count)
            {
                SmcLog.Write(SmcLog.Warning, "ServerControl.cfg is old");
                return;
            }
            foreach (ArchFigure figure in _figures)
            {
                figure.Expanded = reader.ReadInt32() != 0;
                int nLeft = reader.ReadInt32();
                int nTop = reader.ReadInt32();
                int nRight = reader.ReadInt32();
                int nBottom = reader.ReadInt32();
                figure.Rc = Rectangle.FromLTRB(nLeft, nTop, nRight, nBottom);
                figure.Visible = reader.ReadInt32() != 0;
                figure.AlarmEnabled = reader.ReadInt32() != 0;
            }
            _scroll = new Point(reader.ReadInt32(), reader.ReadInt32());
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    // 0x7006 for an offline body whose certification server is up and whose MachineManager
    // runs. True when sent.
    private bool LaunchServer(ServerBody body)
    {
        string name = $"^3{body.Id}:^4{body.Module?.Name}";
        if (body.State is not (StateOffline or StateClosed))
        {
            SmcLog.Write(SmcLog.Warning, $"server is not offline : {name}");
            if (_setting.ApplyAutoStartService)
                SmcLog.Write(SmcLog.Warning, $"server will start soon : {name}");
            return false;
        }
        if (!CheckControllable(body, name))
            return false;
        LockControl(body.Id, LockLaunch);
        Msg msg = new(ServerControl.MsgLaunchReq);
        msg.WriteUInt16(body.Id);
        _net.SendMsg(msg);
        return true;
    }

    // The certifier is online, the machine has a running MachineManager and the body is not
    // locked; the failures are logged with the texts of the launch (also for the shutdown).
    private bool CheckControllable(ServerBody body, string name)
    {
        ServerBody? certifier = _arch.FindServerBody(body.ParentId);
        if (certifier == null || certifier.State is StateOffline or StateClosed)
        {
            SmcLog.Write(SmcLog.Fatal, $"launch server failed : {name} ^2certifier is not online");
            return false;
        }
        ServerBody? manager = body.Machine != null ? _arch.FindServerBody(body.Machine.MachineManagerId) : null;
        if (manager == null)
        {
            SmcLog.Write(SmcLog.Fatal, $"launch server failed : {name} ^0- ^2server installed in illegal machine");
            return false;
        }
        if (manager.State != StateOperating)
        {
            SmcLog.Write(SmcLog.Fatal, $"launch server failed : {name} ^0- ^2machine manager is offline");
            return false;
        }
        if (IsControlLocked(body.Id))
        {
            SmcLog.Write(SmcLog.Fatal, $"launch server failed : {name} ^0- ^2control locked");
            return false;
        }
        return true;
    }

    // 0x7007, or 0x7308 (bSaveUserData: a game server saves its users first, locked for a minute).
    private void ShutdownServer(ServerBody body, bool bSaveUserData)
    {
        string name = $"^3{body.Id}:^4{body.Module?.Name}";
        if (body.State is StateOffline or StateClosed)
        {
            SmcLog.Write(SmcLog.Warning, $"server is already offline : {name}");
            return;
        }
        if (body.Module == _arch.FindModuleByName("Certification") || body.Module == _arch.FindModuleByName("GlobalManager") ||
            body.Module == _arch.FindModuleByName("MachineManager"))
        {
            SmcLog.Write(SmcLog.Warning, $"illegal server module : {name}");
            return;
        }
        if (!CheckControllable(body, name))
            return;
        LockControl(body.Id, bSaveUserData ? LockShutdownSave : LockShutdown);
        Msg msg = new(bSaveUserData ? ServerControl.MsgShutdownSaveReq : ServerControl.MsgShutdownReq);
        msg.WriteUInt16(body.Id);
        _net.SendMsg(msg);
    }

    // The division's servers (not GlobalManager and FarmManager), then the agent servers, four
    // seconds later the rest of the shards.
    private void ShutdownAllServers()
    {
        if (!Ask("shutdown all server process\n\nare you sure?"))
            return;
        CertModule? globalManager = _arch.FindModuleByName("GlobalManager");
        CertModule? farmManager = _arch.FindModuleByName("FarmManager");
        CertModule? agentServer = _arch.FindModuleByName("AgentServer");
        foreach (ArchFigure figure in _figures.Where(f => f.Kind == FigureKind.Division))
        {
            foreach (ServerBody body in figure.Bodies)
            {
                if (body.Module != globalManager && body.Module != farmManager)
                    ShutdownServer(body, false);
            }
        }
        List<ArchFigure> shards = [.. _figures.Where(f => f.Kind == FigureKind.Shard)];
        foreach (ServerBody body in shards.SelectMany(f => f.Bodies).Where(b => b.Module == agentServer))
            ShutdownServer(body, false);
        PumpMessagesUntil(Environment.TickCount64, WaitAgentShutdown);
        foreach (ServerBody body in shards.SelectMany(f => f.Bodies).Where(b => b.Module != agentServer))
            ShutdownServer(body, false);
    }

    // Every body of the division and shard figures but GlobalManager and FarmManager; a
    // shard's game servers wait for its manager as in LaunchShard.
    private void LaunchAllServers()
    {
        if (!Ask("launch all server process\n\nare you sure?"))
            return;
        CertModule? globalManager = _arch.FindModuleByName("GlobalManager");
        CertModule? farmManager = _arch.FindModuleByName("FarmManager");
        foreach (ArchFigure figure in _figures.Where(f => f.Kind != FigureKind.Machine))
        {
            foreach (ServerBody body in figure.Bodies)
            {
                if (body.Module == globalManager || body.Module == farmManager)
                    continue;
                if (body.Shard == null)
                {
                    LaunchServer(body);
                    continue;
                }
                ServerBody? manager = _arch.FindServerBody(body.Shard.ManagerId);
                if (manager == null)
                    return;
                LaunchWithManager(body, manager, figure);
            }
        }
    }

    // 0x7011 for every shard that is not hidden.
    private void SetAllShardServiceType(byte byType)
    {
        foreach (CertShard shard in _arch.Shards)
        {
            if (_arch.GetShardServiceType(shard.Id) == SmcArchitecture.ShardServiceHidden)
                continue;
            Msg msg = new(ServerControl.MsgSetShardServiceReq);
            msg.WriteUInt16(shard.Id);
            msg.WriteByte(byType);
            _net.SendMsg(msg);
        }
    }

    // 0x7008 {1 start / 2 stop, body} for the standby bodies of the figure (of the division
    // only the GatewayServers).
    private void OperateService(ArchFigure figure, bool bStart, bool bNoConfirm)
    {
        if (!Permitted("Service_Start_Stop"))
            return;
        if (!bNoConfirm && !Ask(bStart ? "Start Service\n\nare you sure?" : "Stop Service\n\nare you sure?"))
            return;
        CertModule? gatewayServer = _arch.FindModuleByName("GatewayServer");
        foreach (ServerBody body in figure.Bodies)
        {
            if (body.State != StateStandby)
                continue;
            if (figure.Kind == FigureKind.Division && body.Module != gatewayServer)
                continue;
            if (IsControlLocked(body.Id))
            {
                SmcLog.Write(SmcLog.Fatal,
                             $"{(bStart ? "start service failed" : "stop service failed")} : ^3{body.Id}:^4{body.Module?.Name} ^0- ^2control locked");
                continue;
            }
            LockControl(body.Id, LockService);
            Msg msg = new(ServerControl.MsgServiceReq);
            msg.WriteByte(bStart ? (byte)1 : (byte)2);
            msg.WriteUInt16(body.Id);
            _net.SendMsg(msg);
        }
    }

    private void StartAllService()
    {
        if (!Permitted("Service_Start_Stop") || !Ask("Start All Service\n\nare you sure?"))
            return;
        foreach (ArchFigure figure in _figures)
            OperateService(figure, true, true);
    }

    // Once every body of the figure is up, starts its service (ApplyAutoStartService).
    private void AutoStartService(ArchFigure figure)
    {
        if (figure.Bodies.Any(b => b.State is not (StateStandby or StateOperating)))
            return;
        OperateService(figure, true, true);
        figure.AutoStart = 2;
    }

    // The game servers of the shards whose manager was launched, once it reaches standby.
    public void LaunchPendingGameServers()
    {
        foreach ((ushort wManagerId, ArchFigure figure) in _pendingLaunch.ToList())
        {
            ServerBody? manager = _arch.FindServerBody(wManagerId);
            if (manager == null)
                return;
            if (manager.State != StateStandby)
                continue;
            foreach (ServerBody body in figure.Bodies)
            {
                if (IsGameServerModule(body.Module?.Name) && body.State == StateOffline)
                    LaunchServer(body);
            }
            _pendingLaunch.Remove(wManagerId);
        }
    }

    // 0x4014 {DWORD command, ...} to the shard managers: "show" to the shard's manager,
    // register / unregister with the JIDs of SuspectedUserJID.txt to every shard.
    private void SuspectedUser(ushort wShardManagerId, uint dwCommand)
    {
        if (dwCommand == SuspectedShow)
        {
            if (wShardManagerId == 0)
            {
                MessageBox.Show(this, "Unselected Shard!!", "warnning", MessageBoxButtons.OK);
                return;
            }
            ServerBody? manager = _arch.FindServerBody(wShardManagerId);
            if (manager == null)
            {
                SmcLog.Write(SmcLog.Fatal, $"[ {wShardManagerId} ]ServerBody is NULL");
                return;
            }
            if (manager.State is StateStandby or StateOperating)
            {
                Msg msg = new(ServerControl.MsgSuspectedUserReq);
                msg.WriteUInt32(dwCommand);
                _net.SendMsgToShardManager(manager.ShardId, msg);
            }
            else
            {
                SmcLog.Write(SmcLog.Fatal, $"[ {manager.ShardId} ]{manager.Shard?.Name} is not Standby and Operating");
            }
            return;
        }
        string text;
        try
        {
            text = File.ReadAllText(SuspectedUserFile);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            SmcLog.Write(SmcLog.Fatal, $"Cannot find {SuspectedUserFile} file!");
            return;
        }
        List<uint> jids = [];
        bool bValid = true;
        foreach (string token in text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            if (!uint.TryParse(token, out uint dwJID) || jids.Count >= MaxSuspectedJIDs)
            {
                bValid = false;
                break;
            }
            jids.Add(dwJID);
        }
        if (!bValid || jids.Count == 0)
        {
            SmcLog.Write(SmcLog.Fatal, $"Invalid or oversized {SuspectedUserFile} file!");
            return;
        }
        foreach (CertShard shard in _arch.Shards)
        {
            ServerBody? manager = _arch.FindServerBody(shard.ManagerId);
            if (manager == null)
            {
                SmcLog.Write(SmcLog.Fatal, $"[ {shard.ManagerId} ]ServerBody is NULL. Msg ID : {ServerControl.MsgSuspectedUserReq}");
                return;
            }
            if (manager.State is not (StateStandby or StateOperating))
                continue;
            Msg msg = new(ServerControl.MsgSuspectedUserReq);
            msg.WriteUInt32(dwCommand);
            msg.WriteUInt32((uint)jids.Count);
            foreach (uint dwJID in jids)
                msg.WriteUInt32(dwJID);
            _net.SendMsgToShardManager(manager.ShardId, msg);
        }
    }

    // The shards of ExceptedMonitoringShard.txt (never alarmed), shown in a message box.
    private void LoadExceptedShards()
    {
        byte[] bytes;
        try
        {
            bytes = File.ReadAllBytes(ExceptedShardFile);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return;
        }
        if (bytes.Length == 0)
            return;
        foreach (string line in Ansi.Encoding.GetString(bytes).Split('\n'))
        {
            string name = line.TrimEnd('\r');
            if (name.Length > 127)
                name = name[..127];
            if (name.Length != 0)
                _exceptedShards.Add(name);
        }
        string list = string.Concat(_exceptedShards.Order(StringComparer.Ordinal).Select(n => n + ", "));
        MessageBox.Show($"This Shards will not be registered to Alarm Window\r\n{list}", "Excepted Monitoring Shard List",
                        MessageBoxButtons.OK);
    }

    // The name contains one of the excepted shard names.
    private bool IsExceptedShard(string name) => _exceptedShards.Any(e => name.Contains(e, StringComparison.Ordinal));

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            SaveLayout();
            _timer.Dispose();
            _alarm.StopAlarm();
            _alarm.Dispose();
            _bigFont.Dispose();
            foreach (Icon? icon in _stateIcons.Concat(_allRunningIcons))
                icon?.Dispose();
        }
        base.Dispose(disposing);
    }
}
