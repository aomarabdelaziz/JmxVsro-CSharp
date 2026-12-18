using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using OpenVSRO.Certification.Data;
using OpenVSRO.Certification.Portal.Controls;
using OpenVSRO.Certification.Portal.Shell;

using OpenVSRO.SroUi.Wpf;
using OpenVSRO.SroUi.Wpf.Controls;

namespace OpenVSRO.Certification.Portal.Modules;

// The tables of SRO_CERTIFICATION as they are in the database (read-only): every column, not only
// the ones the server reads.
internal sealed class DatabaseModule : IPortalModule
{
    private static readonly string[] s_tables =
        ["Module", "Content", "Division", "Farm", "FarmContent", "Shard", "ServerMachine", "ServerBody", "ServerCord"];

    private readonly PortalContext _ctx;
    private readonly Grid _view = Ui.Grid("210,*");
    private readonly Dictionary<string, Button> _tableButtons = [];
    private readonly Grid _tableHost = new();
    private readonly TextBlock _source = Ui.T("", "small", "muted");
    private readonly TextBlock _title;
    private string _selected = "ServerBody";
    private bool _loading;

    public DatabaseModule(PortalContext ctx)
    {
        _ctx = ctx;
        StackPanel side = new();
        foreach (string t in s_tables)
        {
            string name = t;
            Button b = Ui.Btn(t, "side", () => _ = Show(name));
            _tableButtons[t] = b;
            side.Children.Add(b);
        }
        side.Children.Add(new Border { Height = 10 });
        side.Children.Add(Ui.Btn("Refresh", "sro", () => _ = Show(_selected)).With(b => b.HorizontalAlignment = HorizontalAlignment.Stretch));
        side.Children.Add(new Border { Height = 6 });
        side.Children.Add(Ui.Btn("Test connection", "sro", () => _ = Test()).With(b => b.HorizontalAlignment = HorizontalAlignment.Stretch));
        side.Children.Add(new Border { Height = 12 });
        side.Children.Add(Ui.P("Read-only. The server changes only Shard.Name and Shard.MaxUser, when the SMC asks through the GlobalManager.", "hint"));

        SroBorder tables = Ui.Card("Tables", new ScrollViewer { Content = side }, out _);
        tables.Margin = new Thickness(16, 16, 8, 16);
        _view.Children.Add(tables);

        DockPanel right = new();
        right.Children.Add(_source.Docked(Dock.Top).With(s => s.Margin = new Thickness(0, 0, 0, 8)));
        right.Children.Add(_tableHost);
        SroBorder content = Ui.Card("ServerBody", right, out _title);
        content.Margin = new Thickness(8, 16, 16, 16);
        Grid.SetColumn(content, 1);
        _view.Children.Add(content);

        _ctx.ConfigChanged += () => _tableHost.Children.Clear();
    }

    public string Title => "Database";
    public string Tip => "SRO_CERTIFICATION tables";
    public FrameworkElement View => _view;

    public void Activated()
    {
        if (_tableHost.Children.Count == 0)
            _ = Show(_selected);
    }

    public void Deactivated()
    {
    }

    public bool OnKey(KeyEventArgs e) => false;

    private SqlDatabase Database() =>
        new(_ctx.Config.CertificationConnectionString, _ctx.Config.CertificationOdbcDriver);

    private async Task Show(string table)
    {
        if (_loading)
            return;
        _loading = true;
        _selected = table;
        foreach ((string t, Button b) in _tableButtons)
            Ui.SetOn(b, t == table);
        Ui.SetText(_title, Ui.Upper(table));
        if (_ctx.Demo)
        {
            _tableHost.Children.Clear();
            _tableHost.Children.Add(Ui.P("The demo has no database: the Sessions page shows its bodies and cords.", "muted"));
            _source.Text = "demo";
            _loading = false;
            return;
        }
        using SqlDatabase db = Database();
        _source.Text = $"{db.Name} @ {db.Server} · {db.Driver} · loading…";
        try
        {
            // The name comes from the fixed list above.
            ResultSet rs = await Task.Run(() => CertificationDb.ReadTable(db, $"SELECT * FROM [{table}]"));
            (string, double)[] cols = [.. rs.Columns.Select((c, i) => (c, Width(rs, i)))];
            TableView view = new(cols, scrollHorizontally: true, emptyText: "The table is empty");
            view.SetRows(rs.Rows);
            _tableHost.Children.Clear();
            _tableHost.Children.Add(view);
            _source.Text = $"{db.Name} @ {db.Server} · {db.Driver} · {rs.Rows.Count} row(s) · {DateTime.Now:HH:mm:ss}";
        }
        catch (OdbcException e)
        {
            _tableHost.Children.Clear();
            _tableHost.Children.Add(Ui.P(e.Message, "bad").With(t => t.Margin = new Thickness(4, 12, 4, 12)));
            _source.Text = $"{db.Name} @ {db.Server} · {db.Driver} · failed";
        }
        finally
        {
            _loading = false;
        }
    }

    // A column wide enough for its longest value (within limits).
    private static double Width(ResultSet rs, int col)
    {
        int len = rs.Columns[col].Length + 2;
        foreach (string?[] r in rs.Rows.Take(500))
            len = Math.Max(len, (r[col] ?? "NULL").Length);
        return Math.Clamp(len * 7.6 + 24, 60, 420);
    }

    private async Task Test()
    {
        using SqlDatabase db = Database();
        try
        {
            string v = await Task.Run(db.Test);
            _ctx.Toast($"{db.Name}: connected · {v}");
        }
        catch (OdbcException e)
        {
            await _ctx.Dialogs.Info("Connection test", $"{db.Name} on {db.Server}: failed.\n\nDriver: {db.Driver}\n{e.Message}");
        }
    }
}
