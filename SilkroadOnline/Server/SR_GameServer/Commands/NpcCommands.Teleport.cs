using JmxVsro.GameServer.Objects;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Commands;

public static partial class NpcCommands
{
    /// <summary>MSG_DESIGNATE_ACK.</summary>
    public const ushort MsgDesignateAck = 0xB059;
    /// <summary>TARGET_FILTER_DESIGNATE: the type filter of the designate request (48).</summary>
    public const uint DesignateTypeFilter = 48;
    /// <summary>TELEPORT_FLAG_DESIGNATE: the teleport flag of a gate that can be designated.</summary>
    public const byte TeleportFlagDesignate = 7;

    /// <summary>
    /// CGObjPC::OnDesignateReq (0x7059, GObjPC_MsgHandler.cpp:4044): the object of the ID within
    /// range (filter 48; else the rest is skipped and the result answered) must be a teleport gate
    /// (TypeID 4-1) whose reference has the designate flag 7 (else 3); its RefObjID becomes the
    /// player's AppointedTeleport (set only when it changes) and {1} is answered.
    /// </summary>
    /// <remarks>
    /// No teleport gate (TypeID 4) is spawned before the world structures (Phase 7), so every
    /// request answers the FindTarget error until then.
    /// </remarks>
    private static void OnDesignateRequest(Game game, PlayerCharacter player, Msg msg)
    {
        uint dwTargetID = msg.ReadUInt32();
        ushort wResult = player.FindTarget(game, dwTargetID, DesignateTypeFilter, out CharacterObject? target);
        if (wResult != FindTargetResult.Ok || target == null)
        {
            msg.SkipRemaining();
            player.SendError(MsgDesignateAck, wResult);
            return;
        }
        RefObjCommon? refObj = target.Ref;
        if (!RefTypeID.Is(target.TypeID, 0, 4, 1) || refObj == null || !refObj.TeleportFlags.Contains(TeleportFlagDesignate))
        {
            msg.SkipRemaining();
            player.SendError(MsgDesignateAck, 3);
            return;
        }
        int nRefObjID = refObj.ID;
        if (nRefObjID != player.Record.AppointedTeleport)
            player.Record.AppointedTeleport = nRefObjID;
        if (player.AllocClientMsg(MsgDesignateAck) is { } ack)
        {
            ack.WriteByte(1);
            player.SendClientMsg(ack);
        }
    }
}
