using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Social.Parties;

/// <summary>The party rules of the player side (GObjPC_MsgHandler.cpp's party constants, Party.cpp's WorldOf).</summary>
public static class PlayerParty
{
    /// <summary>PARTY_MIN_LEVEL: the lowest level of a party master (and of a matching entry without a party).</summary>
    public const int MinLevel = 5;
    /// <summary>TARGET_FILTER_PARTY: the target filter of an invitation.</summary>
    public const uint TargetFilter = 38;
    /// <summary>QB_BLOCK_PARTY: the quest block of the parties.</summary>
    public const uint QuestBlock = 0x1000;
    /// <summary>The leave mode of a kick by the master (PARTY_LEAVE_KICKED).</summary>
    public const byte LeaveKicked = 4;
    /// <summary>The leave mode of a leave request.</summary>
    public const byte LeaveRequested = 2;

    /// <summary>The party state byte (state byte 7): 1 invited / asking, 2 in a party, 3 asking from a matching entry, 4 a matching entry without a party.</summary>
    public const byte StateNone = 0, StateAsking = 1, StateInParty = 2, StateAskingFromMatching = 3, StateMatching = 4;

    private static int s_nQuestSharesNoted, s_nInstanceKeyNoted, s_nPartyEventNoted, s_nArenaTeamNoted, s_nCampNoted, s_nWorldSlotNoted;

    /// <summary>
    /// WorldOf (Party.cpp): CGObj::GetWorldID (slot 5) as the DWORD the original compares, the
    /// world in the low WORD and the layer in the high WORD.
    /// </summary>
    public static uint WorldKey(GameObject obj) => obj.WorldID | (uint)obj.LayerID << 16;

    /// <summary>The trade / stall state that keeps a player from a party (PC_CheckTradeState): 1 / 3 trading 0x2C1F, 4 a stall 0x2C25, else busy 0x2C06.</summary>
    public static ushort TradeStateError(byte byTrade) => byTrade switch
    {
        1 or 3 => PartyError.Trade,
        4 => PartyError.Stall,
        _ => PartyError.Busy,
    };

    internal static void NoteQuestShares() =>
        NoteOnce(ref s_nQuestSharesNoted, "the quest shares of a party member (the player's quests and their share kinds, Phase 8)");
    internal static void NoteInstanceKey() =>
        NoteOnce(ref s_nInstanceKeyNoted, "the dungeon key of the instance record a party member entered last (the instance worlds, Phase 7)");
    internal static void NotePartyEvent() =>
        NoteOnce(ref s_nPartyEventNoted, "the party event 22 of the members (CGObjPC::vf419, the event handlers of Phase 8)");
    internal static void NoteArenaTeam() =>
        NoteOnce(ref s_nArenaTeamNoted, "the battle arena team check of a party invitation (0x2C28, the arenas of Phase 7)");
    internal static void NoteCamp() =>
        NoteOnce(ref s_nCampNoted, "the training camp's notice of a moved member (CTrainingCamp::OnMemberMoved, the training camps)");
    internal static void NoteWorldSlot() =>
        NoteOnce(ref s_nWorldSlotNoted, "the game world's party slot (CGameWorldMgr::Sub5F7400: the instance worlds, Phase 7)");

    private static void NoteOnce(ref int nNoted, string text)
    {
        if (Interlocked.Exchange(ref nNoted, 1) == 0)
            Diagnostics.Log(LogFlags.Notify, "Not ported yet: " + text);
    }
}
