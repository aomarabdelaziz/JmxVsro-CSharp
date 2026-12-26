namespace JmxVsro.GameServer.Objects.Npc;

public sealed partial class NpcNpcObject
{
    private readonly SortedSet<byte> _interactionsPerTalker = [];

    /// <summary>
    /// +0x1C78 m_setInteractionPerGObj: the interactions of the NPC for the player that selected
    /// it last (copied from the NPC's set at each selection; the storage operations check it).
    /// </summary>
    public IReadOnlyCollection<byte> InteractionsPerTalker => _interactionsPerTalker;

    /// <summary>The interaction is offered to the player that selected the NPC last.</summary>
    public bool HasTalkerInteraction(byte byKind) => _interactionsPerTalker.Contains(byKind);

    /// <summary>
    /// CGObjNPCNPC::IsFirstTalkMenuEnable: a talk menu title and items (the quest scripts' menus,
    /// Phase 8: never set yet).
    /// </summary>
    public bool IsFirstTalkMenuEnable => false;

    /// <summary>
    /// CGObjChar::WriteAvailableInteractions (slot 227, GObjChar.cpp:1481) of a town NPC selected by
    /// <paramref name="player"/>: the NPC's interactions become the talker's set, the talk is
    /// prepared (PrepareTalk, the player's talk flag, OnTalkStart); then the vital info of mode 1,
    /// the count and kinds of the talker's set, the pulley structure's WORD (interaction 0x1F) and
    /// the Kisaeng flag BYTE; the battle arena manager adds its WORD.
    /// </summary>
    /// <remarks>
    /// Not ported yet: the talk menu of the NPC (ShowTalkMenu, the quest scripts of Phase 8), its
    /// event 11 (the event handlers, Phase 8); the siege fortress parts (PrepareTalk's guild checks
    /// in a siege world, the pulley's structure state; Phase 7: no fortress, so no WORD); the
    /// Kisaeng flag of the flag event and the battle arena manager's flags (Phase 7: 0).
    /// </remarks>
    public override void WriteAvailableInteractions(Game game, PlayerCharacter player, Msg msg)
    {
        _interactionsPerTalker.Clear();
        foreach (byte byKind in Interactions)
            _interactionsPerTalker.Add(byKind);
        PrepareTalk(game);
        player.Talking = true;
        PlayerCharacter.NoteNpcPart("the NPC's talk menus and selection event 11 (quest scripts, Phase 8)");
        OnTalkStart(player);
        WriteVitalInfo(1, msg);
        msg.WriteByte(unchecked((byte)_interactionsPerTalker.Count));
        foreach (byte byKind in _interactionsPerTalker)
            msg.WriteByte(byKind);
        if (game.Services.HasMain && game.Services.Main.ShardInfo.FlagEvent != 0 && Ref?.CodeName128.Contains("NPC_CH_EVENT_KISAENG1", StringComparison.Ordinal) == true)
            PlayerCharacter.NoteNpcPart("the Kisaeng flag of the flag event (CFlagWorldManager::GetKisaengFlag, Phase 7)");
        msg.WriteByte(0);
        if (Ref?.CodeName128.Contains("NPC_BATTLE_ARENA_MANAGER", StringComparison.Ordinal) == true)
        {
            PlayerCharacter.NoteNpcPart("the battle arena manager's NPC flags (Phase 7)");
            msg.WriteUInt16(0);
        }
    }

    /// <summary>
    /// CGObjNPC::PrepareTalk (sub_4C93D0): an NPC with interaction 0x17, 0x19, 0x1A or 0x1B in a siege
    /// world keeps the talker's interactions only when the player's guild passes the fortress
    /// checks (Phase 7: noted; the set is kept).
    /// </summary>
    private void PrepareTalk(Game game)
    {
        if (!_interactionsPerTalker.Contains(0x17) && !_interactionsPerTalker.Contains(0x19)
            && !_interactionsPerTalker.Contains(0x1A) && !_interactionsPerTalker.Contains(0x1B))
            return;
        if (!game.IsSiegeWorld(WorldID))
            return;
        PlayerCharacter.NoteNpcPart("the fortress checks of a siege NPC's talk (CGObjNPC::PrepareTalk, Phase 7)");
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
