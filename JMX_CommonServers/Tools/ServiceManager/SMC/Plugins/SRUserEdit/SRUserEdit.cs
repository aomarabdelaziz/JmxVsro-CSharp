using OpenVSRO.BSNet;
using OpenVSRO.ServerFramework;
using OpenVSRO.SMC.Core;
using OpenVSRO.SMC.Plugins.UserEdit;

namespace OpenVSRO.SMC.Plugins;

// SR_UserEdit (SMPlugins\SR_UserEdit.dll): the editors of the game data. Each page asks the
// shard manager through 0x7203 {WORD manager, WORD 0x4007, BYTE operation, BYTE editor, ...};
// the massive answer 0x8007 {BYTE status (2: {BYTE error}), BYTE operation, BYTE editor, ...}
// comes back unwrapped from 0xB203 and goes to the page of its editor. The account JID of
// "Char Name" is asked from the division manager (0x7411, answer 0xB411). A failed relay
// (0xB203 {2, body, opcode}) is skipped. The reference data of SR_GameRefData\ is loaded when
// the plugin is created.
public sealed class SRUserEdit : PluginPage
{
    private readonly CharPositionPage _charPosition;
    private readonly CharNamePage _charName;
    private readonly CharAttrPage _charAttr;
    private readonly CharPKPage _charPK;
    private readonly CharItemPage _charItem;
    private readonly CharTimedJobPage _charTimedJob;
    private readonly CharTrijobPage _charTrijob;
    private readonly TrijobNickPage _trijobNick;
    private readonly GuildPage _guild;
    private readonly GuildItemPage _guildItem;
    private readonly GuildMemberNickPage _guildMemberNick;
    private readonly TrainingCampPage _trainingCamp;
    private readonly TrainingCampMemberPage _trainingCampMember;

    public override string Name => "SR_UserEdit";

    public SRUserEdit(SmcContext context) : base(context)
    {
        AutoScroll = false;
        // The original's tab window draws the selected tab in cyan; a TabControl is used here.
        TabControl tabs = new() { Dock = DockStyle.Fill };
        Controls.Add(tabs);
        _charPosition = AddTab(tabs, "Char Pos.", new CharPositionPage(context));
        _charName = AddTab(tabs, "Char Name", new CharNamePage(context));
        _charAttr = AddTab(tabs, "Char Stat.", new CharAttrPage(context));
        _charPK = AddTab(tabs, "Char PK", new CharPKPage(context));
        _charItem = AddTab(tabs, "Char Item", new CharItemPage(context));
        _charTimedJob = AddTab(tabs, "Char TimedJob", new CharTimedJobPage(context));
        _charTrijob = AddTab(tabs, "Occupation", new CharTrijobPage(context));
        _trijobNick = AddTab(tabs, "Occupation Nick", new TrijobNickPage(context));
        _guild = AddTab(tabs, "Guild", new GuildPage(context));
        _guildItem = AddTab(tabs, "Guild Item", new GuildItemPage(context));
        _guildMemberNick = AddTab(tabs, "Guild Member Nick", new GuildMemberNickPage(context));
        _trainingCamp = AddTab(tabs, "TrainingCamp", new TrainingCampPage(context));
        _trainingCampMember = AddTab(tabs, "TrainingCampMember", new TrainingCampMemberPage(context));

        RegisterHandler(0xB203, msg => msg.SkipRemaining());
        RegisterMassiveHandler(EditMsg.EditReply, OnEditReply);
        RegisterHandler(0xB411, msg => _charName.OnAccountReply(msg));

        // Created and loaded now (the result is not looked at).
        _ = GameRefData.Instance;
    }

    private static T AddTab<T>(TabControl tabs, string name, T page) where T : Control
    {
        TabPage tab = new(name);
        page.Dock = DockStyle.Fill;
        tab.Controls.Add(page);
        tabs.TabPages.Add(tab);
        return page;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            GameRefData.Release();
            _charPosition.Destroy();
            _charName.Destroy();
            _charAttr.Destroy();
            _charPK.Destroy();
            _charItem.Destroy();
            _guild.Destroy();
            _charTimedJob.Destroy();
            _charTrijob.Destroy();
            _trijobNick.Destroy();
            _guildItem.Destroy();
            _guildMemberNick.Destroy();
            _trainingCamp.Destroy();
            _trainingCampMember.Destroy();
        }
        base.Dispose(disposing);
    }

    private static string EditErrorText(byte byError) => byError switch
    {
        2 => "unknown",
        3 => "invalid operation",
        4 => "cannot find target",
        5 => "invalid req msg",
        6 => "cannot find character",
        7 => "db query failed",
        8 => "invalid session id",
        9 => "invalid overlap id",
        12 => "invalid storage type",
        14 => "User in Game",
        15 => "Servers are in standby state!",
        _ => "Unknown..",
    };

    private void OnEditReply(MassiveMsg msg)
    {
        byte byStatus = msg.ReadByte();
        if (byStatus == 2)
        {
            byte byError = msg.ReadByte();
            Fatal($"query error : ^2{EditErrorText(byError)}");
            _charPosition.ResetControls();
            _charName.ResetControls();
            _charAttr.ResetControls();
            _charPK.ResetControls();
            _charItem.ResetControls();
            _guild.ResetControls();
            _charTrijob.ResetControls();
            _trijobNick.ResetControls();
            _guildItem.ResetControls();
            _charTimedJob.ResetControls();
            _guildMemberNick.ResetControls();
            _trainingCamp.ResetControls();
            _trainingCampMember.ResetControls();
            return;
        }
        byte byOperation = msg.ReadByte();
        byte byEditor = msg.ReadByte();
        bool bUpdate = byOperation != 0;
        switch (byEditor)
        {
            case 0:
                if (bUpdate) _charPosition.OnUpdateReply(msg); else _charPosition.OnQueryReply(msg);
                break;
            case 1:
                if (bUpdate) _charName.OnRenameReply(msg); else _charName.OnCharacterList(msg);
                break;
            case 2:
                _charAttr.OnDeleteReply(msg);
                break;
            case 3:
                if (bUpdate) _charAttr.OnUpdateReply(msg); else _charAttr.OnQueryReply(msg);
                break;
            case 4:
                if (bUpdate) _guild.OnUpdateReply(msg); else _guild.OnQueryReply(msg);
                break;
            case 6:
                if (bUpdate) _charPK.OnUpdateReply(msg); else _charPK.OnQueryReply(msg);
                break;
            case 7:
                if (bUpdate) _charTrijob.OnUpdateReply(msg); else _charTrijob.OnQueryReply(msg);
                break;
            case 9 or 10 or 19:
                if (bUpdate) _charItem.OnUpdateReply(msg); else _charItem.OnQueryReply(msg);
                break;
            case 11:
                if (bUpdate) _guildItem.OnUpdateReply(msg); else _guildItem.OnQueryReply(msg);
                break;
            case 12:
                if (!bUpdate)
                    _charTimedJob.OnQueryReply(msg);
                break;
            case 13:
                if (bUpdate) _guildMemberNick.OnUpdateReply(msg); else _guildMemberNick.OnQueryReply(msg);
                break;
            case 14:
                if (bUpdate) _trijobNick.OnUpdateReply(msg); else _trijobNick.OnQueryReply(msg);
                break;
            case 15:
                if (bUpdate) _trainingCamp.OnUpdateReply(msg); else _trainingCamp.OnQueryReply(msg);
                break;
            case 16:
                if (byOperation == 1)
                    _trainingCamp.OnDeleteReply(msg);
                break;
            case 17:
                if (bUpdate) _trainingCampMember.OnUpdateReply(msg); else _trainingCampMember.OnQueryReply(msg);
                break;
            case 18:
                if (byOperation == 1)
                    _trainingCampMember.OnDeleteReply(msg);
                break;
        }
    }
}
