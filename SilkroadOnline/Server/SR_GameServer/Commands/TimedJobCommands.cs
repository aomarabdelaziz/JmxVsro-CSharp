using JmxVsro.BSNet;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.TimedJobs;

namespace JmxVsro.GameServer.Commands;

/// <summary>
/// The requests of a player's timed jobs and mercenaries (GObjPC_MsgHandler.cpp:
/// OnServiceUseReq 0x715F, OnServiceUse2Req 0x7160, OnReleaseMercenariesReq 0x725A,
/// OnServiceEntryReq 0x74BF).
/// </summary>
public static class TimedJobCommands
{
    /// <summary>MSG_SERVICE_USE_REQ / MSG_SERVICE_USE_ACK.</summary>
    public const ushort ServiceUseReq = 0x715F, ServiceUseAck = 0xB15F;
    /// <summary>MSG_SERVICE_USE2_REQ / MSG_SERVICE_USE2_ACK.</summary>
    public const ushort ServiceUse2Req = 0x7160, ServiceUse2Ack = 0xB160;
    /// <summary>MSG_RELEASE_MERCENARIES_REQ / MSG_RELEASE_MERCENARIES_ACK.</summary>
    public const ushort ReleaseMercenariesReq = 0x725A, ReleaseMercenariesAck = 0xB25A;
    /// <summary>The service entry request of the premium keeper (0x74BF, no answer of its own).</summary>
    public const ushort ServiceEntryReq = 0x74BF;
    /// <summary>The error of a used item limit without a count left (0x18C6).</summary>
    public const ushort ErrorNoCountLeft = 0x18C6;

    /// <summary>Registers the handlers of this file in the player's table.</summary>
    public static void Register(PlayerCommandTable table)
    {
        table.RegisterPlayer(ServiceUseReq, OnServiceUseRequest);
        table.RegisterPlayer(ServiceUse2Req, OnServiceUse2Request);
        table.RegisterPlayer(ReleaseMercenariesReq, OnReleaseMercenariesRequest);
        table.RegisterPlayer(ServiceEntryReq, OnServiceEntryRequest);
    }

    /// <summary>
    /// CGObjPC::OnServiceUseReq (0x511640; 0x715F): {DWORD arg1, DWORD arg2}. The composite item job
    /// of the used item limit ('UIL1') with the ID arg2 handles the message when it has a count left
    /// (0x18C6 without one); a use of 1 counts once and answers {1, arg1, arg2}. Anything else is
    /// the error (2 without a job or work).
    /// </summary>
    public static void OnServiceUseRequest(Game game, PlayerCharacter player, Msg msg)
    {
        ushort wResult = 2;
        uint dwArg1 = msg.ReadUInt32();
        uint dwArg2 = msg.ReadUInt32();
        if (player.TimedJobMgr.FindCompositeItemJob(CompositeItemKeeper.WorkUsedItemLimit, unchecked((int)dwArg2))
                is CompositeItemKeeper { Work: UsedObjectLimit work })
        {
            if (unchecked((byte)work.GetRemainCount()) != 0)
            {
                wResult = work.Use(game, msg);
                if (wResult == 1)
                {
                    work.UseOnce();
                    Msg? ack = player.AllocClientMsg(ServiceUseAck);
                    if (ack == null)
                        return;
                    ack.WriteByte(1).WriteUInt32(dwArg1).WriteUInt32(dwArg2);
                    player.SendClientMsg(ack);
                    return;
                }
            }
            else
            {
                wResult = ErrorNoCountLeft;
            }
        }
        player.SendError(ServiceUseAck, wResult);
    }

    /// <summary>
    /// CGObjPC::OnServiceUse2Req (0x511730; 0x7160): {DWORD arg1, DWORD arg2}. The composite item job
    /// of the buff item ('BFI1') with the ID arg2 sends its avatar notice
    /// (<see cref="CompositeItemWork.UseAvatarNotice"/>); 1 answers {result byte, arg1, arg2},
    /// anything else is the error (2 without a job or work).
    /// </summary>
    public static void OnServiceUse2Request(Game game, PlayerCharacter player, Msg msg)
    {
        ushort wResult = 2;
        uint dwArg1 = msg.ReadUInt32();
        uint dwArg2 = msg.ReadUInt32();
        if (player.TimedJobMgr.FindCompositeItemJob(CompositeItemKeeper.WorkBuffItem, unchecked((int)dwArg2))
                is not CompositeItemKeeper { Work: { } work })
        {
            player.SendError(ServiceUse2Ack, wResult);
            return;
        }
        wResult = work.UseAvatarNotice(game);
        if (wResult != 1)
        {
            player.SendError(ServiceUse2Ack, wResult);
            return;
        }
        Msg? ack = player.AllocClientMsg(ServiceUse2Ack);
        if (ack == null)
            return;
        ack.WriteByte(unchecked((byte)wResult)).WriteUInt32(dwArg1).WriteUInt32(dwArg2);
        player.SendClientMsg(ack);
    }

    /// <summary>
    /// CGObjPC::OnReleaseMercenariesReq (0x517D20; 0x725A): the living mercenaries are released
    /// (<see cref="Objects.Cos.CosManager.ReleaseMercenaries"/>); a result other than 1 is refused
    /// with 0xB25A.
    /// </summary>
    public static void OnReleaseMercenariesRequest(Game game, PlayerCharacter player, Msg msg)
    {
        ushort wResult = player.CosMgr.ReleaseMercenaries(game);
        if (wResult != 1)
            ExchangeCommands.SendRefused(player, msg, ReleaseMercenariesAck, wResult);
    }

    /// <summary>
    /// CGObjPC::OnServiceEntryReq (0x51A840; 0x74BF): {BYTE kind, BYTE value}; the timed job of the
    /// category kind takes the value as a premium keeper (CTJ_PremiumKeeper::OnServiceEntryReq).
    /// </summary>
    /// <remarks>
    /// The original casts the job of any category to the premium keeper; the port passes the value
    /// only to a <see cref="PremiumKeeper"/> and drops it for a job of another class.
    /// </remarks>
    public static void OnServiceEntryRequest(Game game, PlayerCharacter player, Msg msg)
    {
        byte byKind = msg.ReadByte();
        byte byValue = msg.ReadByte();
        if (player.TimedJobMgr.FindByCategory(byKind) is PremiumKeeper keeper)
            keeper.OnServiceEntryReq(game, byValue);
    }
}
