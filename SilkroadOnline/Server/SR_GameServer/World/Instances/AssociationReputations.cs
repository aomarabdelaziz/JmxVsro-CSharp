using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.World.Instances;

/// <summary>
/// ASSOCIATION_REPUTATION (GameWorldExtern.h, 0x14 bytes): the reputation of one association, nine
/// BYTEs (+00), three unused (+09), the DWORDs +0C and +10.
/// </summary>
public struct AssociationReputation
{
    /// <summary>+00 ab[9].</summary>
    public byte B0, B1, B2, B3, B4, B5, B6, B7, B8;
    /// <summary>+0C.</summary>
    public uint Dw0C;
    /// <summary>+10.</summary>
    public uint Dw10;

    /// <summary>
    /// The read of one block of 0xBCDC (GameMsg_BCDC_AssociationReputation, sub_419520): the nine
    /// BYTEs, then the two DWORDs.
    /// </summary>
    public static AssociationReputation Read(Msg msg)
    {
        AssociationReputation rep;
        rep.B0 = msg.ReadByte();
        rep.B1 = msg.ReadByte();
        rep.B2 = msg.ReadByte();
        rep.B3 = msg.ReadByte();
        rep.B4 = msg.ReadByte();
        rep.B5 = msg.ReadByte();
        rep.B6 = msg.ReadByte();
        rep.B7 = msg.ReadByte();
        rep.B8 = msg.ReadByte();
        rep.Dw0C = msg.ReadUInt32();
        rep.Dw10 = msg.ReadUInt32();
        return rep;
    }

    /// <summary>WriteReputation (GObjPC_MsgHandler.cpp, part 43): the nine BYTEs, then +0C and +10.</summary>
    public readonly void Write(Msg msg)
    {
        msg.WriteByte(B0).WriteByte(B1).WriteByte(B2).WriteByte(B3).WriteByte(B4)
           .WriteByte(B5).WriteByte(B6).WriteByte(B7).WriteByte(B8);
        msg.WriteUInt32(Dw0C).WriteUInt32(Dw10);
    }
}

/// <summary>
/// The reputation half of CAssociationReputationMgr (g_GuildWarManager 0xCE2E78,
/// AssociationReputationMgr.cpp): the reputations of the two associations, which the shard manager
/// answers (0xBCDC) to the request 0x7CDC the game sends every 10 s (CGame::OnTimer_GuildWar).
/// </summary>
/// <remarks>
/// Deviation: an object of <see cref="GameWorldManager"/> (no singleton), next to its temple user
/// lists (<see cref="TempleUsers"/>, the other half of the original manager). Both reputations
/// start zeroed (the constructor inlined in sub_5B94A0).
/// </remarks>
public sealed class AssociationReputations
{
    /// <summary>The request of the reputations to the shard manager (sub_5B9810).</summary>
    public const ushort MsgRequestState = 0x7CDC;
    /// <summary>The shard manager's answer (GameMsg_BCDC_AssociationReputation).</summary>
    public const ushort MsgState = 0xBCDC;

    private AssociationReputation _first;   // +04 m_aReputation[0]
    private AssociationReputation _second;  // +18 m_aReputation[1]

    /// <summary>
    /// CAssociationReputationMgr::GetReputation (sub_5B9750): the reputation of the association
    /// <paramref name="byIndex"/> (0, 1); false for another index (the output stays as it was).
    /// </summary>
    public bool GetReputation(byte byIndex, ref AssociationReputation rep)
    {
        if (byIndex == 0)
        {
            rep = _first;
            return true;
        }
        if (byIndex == 1)
        {
            rep = _second;
            return true;
        }
        return false;
    }

    /// <summary>CAssociationReputationMgr::SetReputation (sub_5B97B0): the reverse copy; the index is compared as a BYTE.</summary>
    public bool SetReputation(in AssociationReputation rep, int nIndex)
    {
        if (unchecked((byte)nIndex) == 0)
        {
            _first = rep;
            return true;
        }
        if (unchecked((byte)nIndex) == 1)
        {
            _second = rep;
            return true;
        }
        return false;
    }

    /// <summary>
    /// CAssociationReputationMgr::RequestState (sub_5B9810; BroadcastState sub_5B9840, from
    /// CGame::OnTimer_GuildWar 0x41AF40): the empty request 0x7CDC to the shard manager.
    /// </summary>
    public bool RequestState(Game game) => game.ShardManagerSender(new Msg(MsgRequestState));

    /// <summary>
    /// GameMsg_BCDC_AssociationReputation (sub_419520): {BYTE 0: two reputation blocks}; 1 logs
    /// "Association Reputation Check is Failed " (Notify), any other type is ignored.
    /// </summary>
    public void OnShardMsg(Msg msg)
    {
        byte byType = msg.ReadByte();
        if (byType != 0)
        {
            if (byType == 1)
                Diagnostics.Log(LogFlags.Notify, "Association Reputation Check is Failed ");
            return;
        }
        AssociationReputation first = AssociationReputation.Read(msg);
        AssociationReputation second = AssociationReputation.Read(msg);
        if (!SetReputation(first, 0))
            Diagnostics.AssertFail("CAssociationReputationMgr::SetReputation 0");
        if (!SetReputation(second, 1))
            Diagnostics.AssertFail("CAssociationReputationMgr::SetReputation 1");
    }
}
