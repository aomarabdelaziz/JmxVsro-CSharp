using JmxVsro.ShardManager.Protocol;

namespace JmxVsro.ShardManager.Arena;

/// <summary>
/// One arena layer with its players (sBattleArenaTeam, BattleArena.h; 28 bytes, ctor 0x66d970).
/// The original copies the team into the team vector and resets the local one; the C# adds the
/// instance and starts a new one.
/// </summary>
public sealed class BattleArenaTeam
{
    /// <summary>+0 m_byCount.</summary>
    public byte Count { get; set; }
    /// <summary>+1 m_byBracket: the level bracket of the average level.</summary>
    public byte Bracket { get; set; }
    /// <summary>+2 m_wWorldID.</summary>
    public ushort WorldID { get; set; }
    /// <summary>+4 m_wLayerID.</summary>
    public ushort LayerID { get; set; }
    /// <summary>+8 m_listMember: the JIDs.</summary>
    public List<uint> Members { get; } = [];
    /// <summary>+14 m_dwLevelSum: the levels of the members added.</summary>
    public uint LevelSum { get; set; }
    /// <summary>+18 m_byLevel: the level of the first entry.</summary>
    public byte Level { get; set; }

    /// <summary>sBattleArenaTeam::AddMember (0x66d9e0): the member and 0x34D2 {7, world, layer, JID}.</summary>
    public void AddMember(BattleArenaManager manager, uint dwJID)
    {
        Members.Add(dwJID);
        ++Count;
        manager.Broadcast(BattleArenaMessages.TeamMember(BattleArenaNoticeTypes.MemberAdded, WorldID, LayerID, dwJID));
    }

    /// <summary>sBattleArenaTeam::PopMember (0x66daa0): the last member and 0x34D2 {11, world, layer, JID}.</summary>
    public uint PopMember(BattleArenaManager manager)
    {
        // The original reads head->_Prev (upstream bcc9ebbe): the last member added, the lowest level.
        uint dwJID = Members[^1];
        Members.RemoveAt(Members.Count - 1);
        --Count;
        manager.Broadcast(BattleArenaMessages.TeamMember(BattleArenaNoticeTypes.MemberRemoved, WorldID, LayerID, dwJID));
        return dwJID;
    }

    /// <summary>GetTeamBracket: the bracket of the average level (the members must not be empty).</summary>
    public byte AverageBracket() => ArenaLevels.GetLevelBracket((byte)(LevelSum / (uint)Members.Count));
}
