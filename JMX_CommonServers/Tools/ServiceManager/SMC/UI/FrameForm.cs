using OpenVSRO.BSNet;
using OpenVSRO.ServerFramework;
using OpenVSRO.SMC.Core;

namespace OpenVSRO.SMC.UI;

// The console's main window "SMC" (CFrameWindow, 1024 x 768): the plugin tabs over the log
// list, split 0.8 / 0.2. It starts the connection to the division manager, takes the task's
// messages and loads the plugins (menu Application > LoadPlugins).
public sealed class FrameForm : Form, ISmcFrame
{
    private readonly SmcContext _context;
    private readonly TabControl _tabs;
    private readonly LogView _log;
    private readonly ToolStripMenuItem _loadPlugins;
    private readonly List<ISmcPlugin> _plugins = [];

    public FrameForm(SmcContext context)
    {
        _context = context;
        Text = "SMC";
        Font = Dlu.DefaultFont;
        Size = new Size(1024, 768);
        StartPosition = FormStartPosition.CenterScreen;

        MenuStrip menu = new();
        ToolStripMenuItem application = new("&Application");
        _loadPlugins = new ToolStripMenuItem("LoadPlugins", null, (_, _) => OnLoadPlugins());
        application.DropDownItems.Add(_loadPlugins);
        application.DropDownItems.Add(new ToolStripSeparator());
        application.DropDownItems.Add(new ToolStripMenuItem("E&xit", null, (_, _) => Close()));
        menu.Items.Add(application);
        menu.Items.Add(new ToolStripMenuItem("&View"));
        menu.Items.Add(new ToolStripMenuItem("&Help"));
        MainMenuStrip = menu;

        _tabs = new TabControl { Dock = DockStyle.Fill };
        _log = new LogView(context.Setting) { Dock = DockStyle.Fill };
        SplitContainer split = new()
        {
            Dock = DockStyle.Fill,
            Orientation = Orientation.Horizontal,
        };
        split.Panel1.Controls.Add(_tabs);
        split.Panel2.Controls.Add(_log);
        Controls.Add(split);
        Controls.Add(menu);
        Load += (_, _) => split.SplitterDistance = (int)(split.Height * 0.8f);
        SizeChanged += (_, _) =>
        {
            if (split.Height > 0)
                split.SplitterDistance = Math.Max(split.Panel1MinSize, (int)(split.Height * 0.8f));
        };
    }

    // The receiver of the log lines (any thread).
    public void PostLog(uint dwFlags, string text)
    {
        if (!IsHandleCreated || IsDisposed)
            return;
        BeginInvoke(() => _log.AddLog(dwFlags, text));
    }

    // Starts the connection; false (with a message box) when it fails.
    public bool StartNet()
    {
        byte byError = _context.Net.Start(_context.Setting, this);
        if (byError == 0)
            return true;
        MessageBox.Show($"cannot start smnet : {byError}", "fatal error", MessageBoxButtons.OK, MessageBoxIcon.Error);
        return false;
    }

    // ---------------------------------------------------------------------------------------
    // ISmcFrame (called from the task's thread)

    public void Post(Action action)
    {
        if (IsHandleCreated && !IsDisposed)
            BeginInvoke(action);
    }

    public void PostDispatch(Msg? msg, MassiveMsg? massive) => Post(() => OnDispatch(msg, massive));

    public void PostConnected(bool bWrongPeer) =>
        Post(() => SmcLog.Write(SmcLog.Notify, "successfully connected to division manager"));

    public void PostDisconnected() => Post(() =>
    {
        MessageBox.Show("disconnected from division manager\nshut down SMC now !!", "SMC",
                        MessageBoxButtons.OK, MessageBoxIcon.Error);
        Close();
    });

    public void PostClose() => Post(Close);

    // ---------------------------------------------------------------------------------------
    // Plugins

    // Once, after the login answer.
    private void OnLoadPlugins()
    {
        if (!_context.Setting.LoggedIn)
            return;
        _loadPlugins.Enabled = false;
        SmcLog.Write(SmcLog.Notify, "LoadPlugins...");
        LoadPlugins();
        SmcLog.Write(SmcLog.Notify, "Plugin was Loaded.");
    }

    // Every built-in plugin the user's security group allows ("SMC_Plugin_<file name>"), in
    // the order of their file names (the original's FindFirstFile order).
    public void LoadPlugins()
    {
        foreach (SmcPlugins.Entry entry in SmcPlugins.Entries.OrderBy(e => e.FileName, StringComparer.OrdinalIgnoreCase))
        {
            string securityDesc = $"SMC_Plugin_{entry.FileName}";
            if (!_context.Arch.HasPermission(securityDesc))
            {
                SmcLog.Write(SmcLog.Warning, $"permission denied, plugin: {entry.FileName}.dll, SecurityDesc: {securityDesc}");
                continue;
            }
            ISmcPlugin plugin;
            try
            {
                plugin = entry.Create(_context);
            }
            catch (Exception e)
            {
                SmcLog.Write(SmcLog.Fatal, $"plugin failed : {entry.FileName} : {e.Message}");
                continue;
            }
            SmcLog.Write(SmcLog.Notify, $"plugin loaded : ^4{entry.FileName}.dll");
            _plugins.Add(plugin);
            TabPage page = new(plugin.Name);
            plugin.View.Dock = DockStyle.Fill;
            page.Controls.Add(plugin.View);
            _tabs.TabPages.Add(page);
        }
    }

    // A message: the plugins until one uses it (every plugin gets 0xB203), the user counts
    // 0xB204 go to the architecture. A massive message: the states 0x2005 and the new security
    // data 0x3306 go to the architecture, then the plugins until one uses it.
    private void OnDispatch(Msg? msg, MassiveMsg? massive)
    {
        if (msg != null)
        {
            bool bHandled = false;
            // Every plugin reads a 0xB203 from its start (the original shared one read position).
            int nReadPos = msg.ReadPos;
            foreach (ISmcPlugin plugin in _plugins)
            {
                if (msg.Opcode == 0xB203)
                    msg.ReadPos = nReadPos;
                if (SafeOnMsg(plugin, msg, null) && msg.Opcode != 0xB203)
                {
                    bHandled = true;
                    break;
                }
            }
            if (msg.Opcode == 0xB203)
                msg.SkipRemaining();
            if (msg.Opcode == 0xB204)
            {
                _context.Arch.OnUserCount(msg);
            }
            else if (!bHandled)
            {
                msg.SkipRemaining();
                SmcLog.Write(SmcLog.Warning, $"unhandled msg : ^20x{msg.Opcode:x}");
                return;
            }
            if (msg.UnreadSize != 0)
            {
                msg.SkipRemaining();
                SmcLog.Write(SmcLog.Warning, $"msg is not completely used : ^20x{msg.Opcode:x}");
            }
            return;
        }
        if (massive == null)
            return;
        if (massive.Opcode == 0x2005)
            _context.Arch.OnServerStatus(massive);
        if (massive.Opcode == 0x3306)
        {
            if (massive.ReadByte() == 1)
            {
                _context.Arch.ClearSecurityData();
                _context.Arch.ReadSecurityData(massive);
            }
            else
            {
                SmcLog.Write(SmcLog.Fatal, "fresh security data failed ..!!");
            }
        }
        foreach (ISmcPlugin plugin in _plugins)
        {
            if (SafeOnMsg(plugin, null, massive))
                break;
        }
        massive.ReleaseMsgs();
    }

    // A plugin that fails on a message logs it (the original's message loop would have died).
    private static bool SafeOnMsg(ISmcPlugin plugin, Msg? msg, MassiveMsg? massive)
    {
        try
        {
            return plugin.OnMsg(msg, massive);
        }
        catch (Exception e)
        {
            ushort wOpcode = msg?.Opcode ?? massive?.Opcode ?? 0;
            SmcLog.Write(SmcLog.Fatal, $"plugin {plugin.Name} failed on 0x{wOpcode:x} : {e.Message}");
            msg?.SkipRemaining();
            return true;
        }
    }
}
