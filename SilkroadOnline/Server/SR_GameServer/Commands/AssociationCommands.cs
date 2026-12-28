using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;
using JmxVsro.GameServer.World.Instances;

namespace JmxVsro.GameServer.Commands;

/// <summary>
/// The association requests of a player (PC_MSG_TABLE_INIT, GObjPC_MsgHandler.cpp part 43): the
/// association information 0x74DF and the reputations 0x74E0.
/// </summary>
public static class AssociationCommands
{
    /// <summary>The association information request (0x74DF).</summary>
    public const ushort MsgAssociationInfoRequest = 0x74DF;
    /// <summary>The association reputation request (0x74E0).</summary>
    public const ushort MsgAssociationReputationRequest = 0x74E0;
    /// <summary>MSG_ASSOCIATION_INFO_ACK.</summary>
    public const ushort MsgAssociationInfoAck = 0xB4DF;
    /// <summary>MSG_ASSOCIATION_REP_ACK.</summary>
    public const ushort MsgAssociationReputationAck = 0xB4E0;
    /// <summary>ASSOCIATION_MIN_LEVEL: the level from which the association data are shown.</summary>
    public const byte AssociationMinLevel = 0x69;

    /// <summary>Registers 0x74DF and 0x74E0 in the player table.</summary>
    public static void Register(PlayerCommandTable table)
    {
        table.RegisterPlayer(MsgAssociationInfoRequest, OnAssociationInfoRequest);
        table.RegisterPlayer(MsgAssociationReputationRequest, OnAssociationReputationRequest);
    }

    /// <summary>
    /// CGObjPC::OnAssociationInfoReq (0x74DF, sub_51AD80): {kind; kind 0: the NPC ID}: the
    /// reputations of the two associations (0xB4DF {0, the two blocks}). Kind 0 needs an
    /// association NPC of a side the player's job may visit: a thief (job 2) may not use
    /// NPC_SD_M_AREA_MERCHANT / NPC_SD_M_AREA_HUNTER, a hunter or trader (3 / 1) not
    /// NPC_SD_T_AREA_THIEF ({1, 1}). {1, error}: 3 no job, 4 below MaxLevel 105, 2 no such NPC,
    /// 0 a bad kind or a failure of the manager (both asserted).
    /// </summary>
    /// <remarks>
    /// The job and the level are checked before the kind is read, as in the original. The
    /// original's NULL check of &amp;m_Trijob (error 0) cannot fail and has no counterpart.
    /// </remarks>
    public static void OnAssociationInfoRequest(Game game, PlayerCharacter player, Msg msg)
    {
        if (player.AllocClientMsg(MsgAssociationInfoAck) is not { } ack)
            return;
        byte byJob = player.TrijobJobType;
        if (byJob == 0)
        {
            SendFailure(player, ack, 3);
            return;
        }
        if (player.GetMaxLevel() < AssociationMinLevel)
        {
            SendFailure(player, ack, 4);
            return;
        }
        byte byKind = msg.ReadByte();
        if (byKind == 0)
        {
            uint dwNpcID = msg.ReadUInt32();
            if (player.FindTarget(game, dwNpcID, 0, out CharacterObject? npc) != FindTargetResult.Ok || npc == null)
            {
                SendFailure(player, ack, 2);
                return;
            }
            string code = npc.Ref?.CodeName128 ?? string.Empty;
            if (!string.Equals(code, "NPC_SD_M_AREA_MERCHANT", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(code, "NPC_SD_M_AREA_HUNTER", StringComparison.OrdinalIgnoreCase))
            {
                if (!string.Equals(code, "NPC_SD_T_AREA_THIEF", StringComparison.OrdinalIgnoreCase))
                {
                    SendFailure(player, ack, 2);
                    return;
                }
                if (byJob is 3 or 1)
                {
                    SendFailure(player, ack, 1);
                    return;
                }
            }
            else if (byJob == 2)
            {
                SendFailure(player, ack, 1);
                return;
            }
        }
        else if (byKind != 1)
        {
            Diagnostics.AssertFail("CGObjPC::OnAssociationInfoReq: kind " + byKind);
            SendFailure(player, ack, 0);
            return;
        }
        AssociationReputation first = default, second = default;
        if (!game.Worlds.Reputations.GetReputation(0, ref first) || !game.Worlds.Reputations.GetReputation(1, ref second))
        {
            Diagnostics.AssertFail("CAssociationReputationMgr::GetReputation");
            SendFailure(player, ack, 0);
            return;
        }
        ack.WriteByte(0);
        first.Write(ack);
        second.Write(ack);
        player.SendClientMsg(ack);
    }

    /// <summary>
    /// CGObjPC::OnAssociationReputationReq (0x74E0, sub_51B240): the DWORDs +0C and +10 of both
    /// association reputations (0xB4E0); a failure of the manager asserts and sends nothing.
    /// Nothing is read.
    /// </summary>
    public static void OnAssociationReputationRequest(Game game, PlayerCharacter player, Msg msg)
    {
        AssociationReputation first = default, second = default;
        if (!game.Worlds.Reputations.GetReputation(0, ref first))
        {
            Diagnostics.AssertFail("CAssociationReputationMgr::GetReputation 0");
            return;
        }
        if (!game.Worlds.Reputations.GetReputation(1, ref second))
        {
            Diagnostics.AssertFail("CAssociationReputationMgr::GetReputation 1");
            return;
        }
        if (player.AllocClientMsg(MsgAssociationReputationAck) is not { } ack)
            return;
        ack.WriteUInt32(first.Dw0C).WriteUInt32(first.Dw10).WriteUInt32(second.Dw0C).WriteUInt32(second.Dw10);
        player.SendClientMsg(ack);
    }

    /// <summary>SendAssociationFailure (GObjPC_MsgHandler.cpp part 43): {1, error}.</summary>
    private static void SendFailure(PlayerCharacter player, Msg ack, byte byError)
    {
        ack.WriteByte(1).WriteByte(byError);
        player.SendClientMsg(ack);
    }
}
