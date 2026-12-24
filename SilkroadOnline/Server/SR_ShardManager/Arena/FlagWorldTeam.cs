using JmxVsro.ShardManager.Protocol;

namespace JmxVsro.ShardManager.Arena;

/// <summary>One flag world layer with its players (sFlagWorldTeam, FlagWorld.h; 20 bytes, ctor 0x669230).</summary>
public sealed class FlagWorldTeam
{
    /// <summary>+0 m_byCount.</summary>
    public byte Count { get; set; }
    /// <summary>+1 m_byGrade: the highest level bracket - 1 of the members.</summary>
    public byte Grade { get; set; }
    /// <summary>+2 m_wWorldID.</summary>
    public ushort WorldID { get; set; }
    /// <summary>+4 m_wLayerID.</summary>
    public ushort LayerID { get; set; }
    /// <summary>+8 m_listMember: the JIDs.</summary>
    public List<uint> Members { get; } = [];

    /// <summary>sFlagWorldTeam::AddMember (0x669290): the member and 0x34B1 {7, world, layer, JID}.</summary>
    public void AddMember(FlagWorldManager manager, uint dwJID)
    {
        Members.Add(dwJID);
        ++Count;
        manager.Broadcast(FlagWorldMessages.TeamMember(FlagWorldNoticeTypes.MemberAdded, WorldID, LayerID, dwJID));
    }

    /// <summary>sFlagWorldTeam::PopMember (0x669350): the last member and 0x34B1 {11, world, layer, JID}.</summary>
    public uint PopMember(FlagWorldManager manager)
    {
        // The original reads head->_Prev (upstream bcc9ebbe): the last member added, the lowest level.
        uint dwJID = Members[^1];
        Members.RemoveAt(Members.Count - 1);
        --Count;
        manager.Broadcast(FlagWorldMessages.TeamMember(FlagWorldNoticeTypes.MemberRemoved, WorldID, LayerID, dwJID));
        return dwJID;
    }
}
