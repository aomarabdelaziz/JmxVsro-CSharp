using System.Media;
using OpenVSRO.ServerFramework;
using OpenVSRO.SMC.Core;
using OpenVSRO.SMC.UI;

namespace OpenVSRO.SMC.Plugins;

// The alarm window of ServerControl (dialog 117): the bodies that raised an alarm, a progress
// bar and the current time. While an alarm is on it plays the alarm sound in a loop and beeps
// with a rising pitch every second. Hidden while no alarm is on; closing it stops the alarm.
public sealed class AlarmForm : Form
{
    private readonly SmcArchitecture _arch;
    private readonly ListView _list;
    private readonly ProgressBar _progress;
    private readonly Label _time;
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 1000 };
    private readonly HashSet<ushort> _alarmBodies = [];
    private SoundPlayer? _sound;
    private int _nProgress;
    private int _nBeepFrequency;

    public bool AlarmOn { get; private set; }
    // "Stop and No More Alarm" was pressed (the view's "Reactivate Alarm" clears it).
    public bool NoMoreAlarm { get; set; }

    public AlarmForm(SmcArchitecture arch)
    {
        _arch = arch;
        Dlu d = Dlu.Default;
        Text = "Alarm";
        Font = Dlu.DefaultFont;
        ShowInTaskbar = false;
        TopMost = true;
        ClientSize = d.Size(572, 175);
        StartPosition = FormStartPosition.CenterScreen;
        Button stop = d.Button(this, "Stop", 515, 154, 50, 14, (_, _) => StopAlarm());
        stop.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
        d.Label(this, "Current Time", 12, 130, 44, 8).Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
        _time = d.Label(this, string.Empty, 58, 128, 198, 13);
        _time.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
        _progress = d.Place(this, new ProgressBar { Maximum = 100 }, 7, 145, 558, 6);
        _progress.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
        _list = PluginUtil.Anchor(d.List(this, 7, 7, 558, 117, ("ID", 80), ("Shard", 150), ("Module", 150), ("Description", 150), ("Time", 250)));
        _list.GridLines = false;
        _list.OwnerDraw = true;
        _list.DrawColumnHeader += (_, e) => e.DrawDefault = true;
        _list.DrawSubItem += (_, e) =>
        {
            Color back = e.Item!.Selected ? Color.FromArgb(255, 255, 200) : Color.White;
            using (SolidBrush brush = new(back))
                e.Graphics.FillRectangle(brush, e.Bounds);
            Color text = e.ColumnIndex is 1 or 2 or 3 ? Color.Red : Color.Black;
            TextRenderer.DrawText(e.Graphics, e.SubItem?.Text, _list.Font, e.Bounds.Location, text, TextFormatFlags.NoPrefix);
        };
        Button noMore = d.Button(this, "Stop and No More Alarm", 423, 154, 91, 14, (_, _) =>
        {
            StopAlarm();
            NoMoreAlarm = true;
        });
        noMore.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
        _timer.Tick += (_, _) => OnTimer();
        FormClosing += (_, e) =>
        {
            if (e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                StopAlarm();
            }
        };
    }

    // bOn raises the alarm for the body (listed once until the alarm stops), !bOn stops it.
    // Nothing once "Stop and No More Alarm" was pressed.
    public void Alarm(ushort wBodyId, bool bOn, string desc)
    {
        if (NoMoreAlarm)
            return;
        string module = string.Empty;
        if (wBodyId != 0)
        {
            ServerBody? body = _arch.FindServerBody(wBodyId);
            if (body == null)
            {
                SmcLog.Write(SmcLog.Fatal, $"cannot alarm : invalid server body {wBodyId}");
                return;
            }
            module = body.Module?.Name ?? string.Empty;
        }
        if (AlarmOn)
        {
            if (bOn)
            {
                if (wBodyId > 0)
                    InsertAlarmItem(wBodyId, module, desc);
                return;
            }
        }
        else if (bOn)
        {
            StartAlarm();
            InsertAlarmItem(wBodyId, module, desc);
            AlarmOn = true;
            return;
        }
        if (AlarmOn && !bOn)
            StopAlarm();
        AlarmOn = bOn;
    }

    private void StartAlarm()
    {
        _timer.Start();
        Stream? wave = typeof(AlarmForm).Assembly.GetManifestResourceStream("122.wav");
        if (wave != null)
        {
            _sound = new SoundPlayer(wave);
            _sound.PlayLooping();
        }
        _nProgress = 0;
        _progress.Value = 0;
        _time.Text = DateTime.Now.ToString("G");
        _nBeepFrequency = 1000;
        _list.Items.Clear();
        Show();
    }

    public void StopAlarm()
    {
        _list.Items.Clear();
        _alarmBodies.Clear();
        _timer.Stop();
        _sound?.Stop();
        _sound?.Dispose();
        _sound = null;
        Hide();
        AlarmOn = false;
    }

    private void InsertAlarmItem(ushort wBodyId, string module, string desc)
    {
        if (!_alarmBodies.Add(wBodyId))
            return;
        ServerBody? body = _arch.FindServerBody(wBodyId);
        Lists.AddRow(_list, body, wBodyId, body?.Shard?.Name ?? "###", module, desc, DateTime.Now.ToString("G"));
    }

    private void OnTimer()
    {
        if (++_nProgress > 100)
            _nProgress = 0;
        _progress.Value = _nProgress;
        _time.Text = DateTime.Now.ToString("G");
        int nFrequency = Math.Clamp(_nBeepFrequency, 37, 32767);
        _nBeepFrequency += 25;
        // Beep blocks for its duration: off the UI thread.
        Task.Run(() => Console.Beep(nFrequency, 300));
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _timer.Dispose();
            _sound?.Dispose();
        }
        base.Dispose(disposing);
    }
}

// The "Change Shard Data" dialog: the new name (16 bytes at most) or the new user limit.
public sealed class ChangeShardDataForm : Form
{
    private readonly TextBox _name;
    private readonly TextBox _maxUser;

    public string NewName => _name.Text;
    public ushort NewMaxUser => (ushort)ServerConfig.Atol(_maxUser.Text);

    public ChangeShardDataForm(CertShard shard, bool bName)
    {
        Dlu d = Dlu.Default;
        Text = "Change Shard Data";
        Font = Dlu.DefaultFont;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = d.Size(383, 69);
        Button ok = d.Button(this, "OK", 275, 48, 50, 14, (_, _) => OnOK());
        Button cancel = d.Button(this, "Cancel", 326, 48, 50, 14);
        cancel.DialogResult = DialogResult.Cancel;
        d.Label(this, "Name", 7, 12, 19, 8);
        d.Label(this, "MaxUser", 7, 29, 32, 8);
        _name = d.Edit(this, 192, 11, 184, 12);
        _maxUser = d.Edit(this, 192, 28, 184, 12);
        d.Label(this, shard.Name, 45, 11, 127, 12).BorderStyle = BorderStyle.Fixed3D;
        d.Label(this, shard.MaxUser.ToString(), 45, 28, 127, 12).BorderStyle = BorderStyle.Fixed3D;
        d.Label(this, "==>", 176, 13, 13, 8);
        d.Label(this, "==>", 176, 30, 13, 8);
        _name.Text = shard.Name;
        _maxUser.Text = shard.MaxUser.ToString();
        _name.Enabled = bName;
        _maxUser.Enabled = !bName;
        AcceptButton = ok;
        CancelButton = cancel;
        Shown += (_, _) =>
        {
            TextBox focus = bName ? _name : _maxUser;
            focus.SelectAll();
            focus.Focus();
        };
    }

    private void OnOK()
    {
        if (OpenVSRO.BSNet.Ansi.Encoding.GetByteCount(_name.Text) > 16)
        {
            MessageBox.Show(this, "max shard name is 16 byte", "error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }
        if (NewMaxUser == 0)
        {
            MessageBox.Show(this, "max user number must greater than 0", "errpr", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }
        DialogResult = DialogResult.OK;
    }
}
