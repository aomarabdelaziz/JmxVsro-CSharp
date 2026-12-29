using JmxVsro.GameServer.Events;

namespace JmxVsro.GameServer.Objects.Npc;

/// <summary>
/// GOBJ_TALK_MENU_ITEM (12 bytes): a talk menu item of an NPC that the quest scripts register
/// (RegisterTalkMenuItem): the item's text name, the NPC event registration its choice raises
/// (0x70D4) and its enabled flag.
/// </summary>
public sealed class TalkMenuItem(string name, QuestEventRegistration? handler, bool bEnabled)
{
    /// <summary>adw[0]: the text name of the item.</summary>
    public string Name { get; } = name;
    /// <summary>adw[1]: the NPC event registration the choice raises (RaiseEventSingle).</summary>
    public QuestEventRegistration? Handler { get; } = handler;
    /// <summary>adw[2]: shown (ShowTalkMenu sets it).</summary>
    public bool Enabled { get; set; } = bEnabled;
}

public sealed partial class NpcNpcObject
{
    private readonly SortedSet<byte> _interactionsPerTalker = [];
    private readonly List<TalkMenuItem> _talkMenu = [];

    /// <summary>
    /// +0x1C78 m_setInteractionPerGObj: the interactions of the NPC for the player that selected
    /// it last (copied from the NPC's set at each selection; the storage operations check it).
    /// </summary>
    public IReadOnlyCollection<byte> InteractionsPerTalker => _interactionsPerTalker;

    /// <summary>The interaction is offered to the player that selected the NPC last.</summary>
    public bool HasTalkerInteraction(byte byKind) => _interactionsPerTalker.Contains(byKind);

    /// <summary>+0x1D20 m_dwTalkMenuTitle (slot 160): the title of the NPC's talk menu; null without one.</summary>
    public string? TalkMenuTitle { get; private set; }

    /// <summary>+0x1D24 m_vecTalkMenu (slot 161): the talk menu items the quest scripts registered.</summary>
    public IReadOnlyList<TalkMenuItem> TalkMenu => _talkMenu;

    /// <summary>CGObjNPCNPC::IsFirstTalkMenuEnable (slot 162): a talk menu title and items.</summary>
    public bool IsFirstTalkMenuEnable => TalkMenuTitle != null && _talkMenu.Count != 0;

    /// <summary>CGObjNPCNPC::SetTalkMenuTitle (slot 160): the title; none asserts (false).</summary>
    public bool SetTalkMenuTitle(string? title)
    {
        if (string.IsNullOrEmpty(title))
        {
            Util.Diagnostics.AssertFail("CGObjNPCNPC::SetTalkMenuTitle: no title");
            return false;
        }
        TalkMenuTitle = title;
        return true;
    }

    /// <summary>CGObjNPCNPC::RegisterTalkMenuItem (slot 161): a talk menu item (a missing name asserts). True.</summary>
    public bool RegisterTalkMenuItem(string name, QuestEventRegistration? handler, bool bEnabled)
    {
        if (string.IsNullOrEmpty(name))
            Util.Diagnostics.AssertFail("CGObjNPCNPC::RegisterTalkMenuItem: no name");
        _talkMenu.Add(new TalkMenuItem(name, handler, bEnabled));
        return true;
    }

    /// <summary>
    /// CGObjChar::WriteAvailableInteractions (slot 227, GObjChar.cpp:1481) of a town NPC selected by
    /// <paramref name="player"/>: the NPC's interactions become the talker's set, the talk is
    /// prepared (PrepareTalk, the player's talk flag, OnTalkStart); then the vital info of mode 1,
    /// the count and kinds of the talker's set, the pulley structure's WORD (interaction 0x1F) and
    /// the Kisaeng flag BYTE; the battle arena manager adds its WORD.
    /// </summary>
    /// <remarks>
    /// With a talk menu (<see cref="IsFirstTalkMenuEnable"/>) its items become the player's
    /// (CGObjPC::ShowTalkMenu); then the NPC raises event 11 {player} before OnTalkStart.
    /// </remarks>
    public override void WriteAvailableInteractions(Game game, PlayerCharacter player, Msg msg)
    {
        _interactionsPerTalker.Clear();
        foreach (byte byKind in Interactions)
            _interactionsPerTalker.Add(byKind);
        PrepareTalk(game, player);
        player.Talking = true;
        if (IsFirstTalkMenuEnable)
            player.ShowTalkMenu(_talkMenu);
        RaiseEvent2(11, 0, player);
        OnTalkStart(player);
        WriteVitalInfo(1, msg);
        msg.WriteByte(unchecked((byte)_interactionsPerTalker.Count));
        foreach (byte byKind in _interactionsPerTalker)
            msg.WriteByte(byKind);
        if (GetPulleyStructState(game, out ushort wState))
            msg.WriteUInt16(wState);
        msg.WriteByte(game.Worlds.FlagWorlds.GetKisaengFlag(game, this, player));
        if (Ref?.CodeName128.Contains("NPC_BATTLE_ARENA_MANAGER", StringComparison.Ordinal) == true)
            msg.WriteUInt16(game.Worlds.BattleArenas.GetNPCFlags(game, player, this));
    }

    /// <summary>
    /// CGObjNPC::Sub4C95C0 (sub_4C95C0): for interaction 0x1F (a pulley) the state WORD of the
    /// fortress structure of the NPC's event zone (the zone named by the reference's
    /// OrgObjCodeName128, +0x48; its fortress by the zone's world name, its structure by the spot
    /// ID). False without one; a missing zone is logged ("Siege Fortress Pulley CodeName is not
    /// registered!!. ...") and asserted.
    /// </summary>
    private bool GetPulleyStructState(Game game, out ushort wState)
    {
        wState = 0;
        if (!_interactionsPerTalker.Contains(0x1F))
            return false;
        if (Ref is not { } refObj)
            return false;
        ServerCommon.Reference.ReferenceData refData = game.Services.RefData;
        string zoneName = refObj.OrgObjCodeName128;
        if (refData.FindEventZoneByName(zoneName) is not { } zone)
        {
            Util.Diagnostics.Log(0x1000000,
                $"Siege Fortress Pulley CodeName is not registered!!. _RefObjCommon[CodeName = {refObj.CodeName128}, ObjCodeName = {zoneName}] exist, but _RefEventZone.ZoneName[{zoneName}] is not exist!");
            Util.Diagnostics.AssertFail("CGObjNPC::Sub4C95C0: zone " + zoneName);
            return false;
        }
        uint dwFortressID = GameServer.World.Siege.SiegeFortressManager.FindFortressIDOfWorld(refData, zone.ParamTexts[1] ?? string.Empty);
        if (game.Siege.FindFortress(dwFortressID)?.FindStruct(zone.ID) is not { } siegeStruct)
            return false;
        wState = siegeStruct.State;
        return true;
    }

    /// <summary>
    /// CGObjNPC::PrepareTalk (sub_4C93D0): an NPC with interaction 0x17 (kind 0), 0x19 (1), 0x1A (2)
    /// or 0x1B (4) in a siege world keeps the talker's interactions only when the player's guild
    /// passes the fortress checks (kind 0: the owner guild (Sub6353F0), else Sub635440; the others:
    /// the owner guild and the hired NPC of the kind, Sub6353C0); otherwise the set is emptied.
    /// </summary>
    private void PrepareTalk(Game game, PlayerCharacter player)
    {
        int nKind = 0;
        if (!_interactionsPerTalker.Contains(0x17))
        {
            if (_interactionsPerTalker.Contains(0x19))
                nKind = 1;
            else if (_interactionsPerTalker.Contains(0x1A))
                nKind = 2;
            else if (_interactionsPerTalker.Contains(0x1B))
                nKind = 4;
            else
                return;
        }
        if (!game.IsSiegeWorld(WorldID))
            return;
        uint dwFortressID = game.Siege.FortressIDOfWorld(player.WorldID);
        bool bKeep;
        if (nKind == 0)
        {
            if (game.Siege.Sub6353F0(dwFortressID, player.GuildID))
                return;
            bKeep = game.Siege.Sub635440(dwFortressID, player.GuildID);
        }
        else
        {
            bKeep = game.Siege.Sub6353F0(dwFortressID, player.GuildID) && game.Siege.Sub6353C0(dwFortressID, nKind);
        }
        if (!bKeep)
            _interactionsPerTalker.Clear();
    }

    /// <summary>
    /// CGObjNPCNPC::OnTalkStart (slot 400): with a first talk menu, interaction 2 leaves the
    /// talker's set when the player has no talk menu.
    /// </summary>
    private void OnTalkStart(PlayerCharacter player)
    {
        if (!IsFirstTalkMenuEnable)
            return;
        if (!player.IsFirstTalkMenuEnable)
            _interactionsPerTalker.Remove(NpcInteraction.Talk);
    }
}
