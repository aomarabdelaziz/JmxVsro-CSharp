using OpenVSRO.ShardManager.Protocol;
using OpenVSRO.ShardManager.Users;
using OpenVSRO.ShardManager.Worlds;

namespace OpenVSRO.ShardManager.Transactions;

/// <summary>
/// The call user requests of the game servers (CCallUserMgr, CallUserMgr.cpp; g_pCallUserMgr):
/// 0x7030 calls the members of the caller's guild, 0x751A one user (0x702E is accepted without a
/// job). The users that accept get the caller's position (0x3833).
/// </summary>
public sealed class CallUserManager(ShardServices services)
{
    public const ushort ErrNoUser = 2;
    public const ushort ErrNotInGame = 3;
    public const ushort ErrStart = 0x402;
    public const ushort ErrPending = 0x1C3A;
    public const ushort ErrNoGuild = 0x4C0D;
    public const ushort ErrMessenger = 0x6407;

    /// <summary>
    /// CCallUserMgr::CheckUserState (0x434f20): 1 when the user may take part, 2 without user,
    /// 3 when not in game, 0x6407 without messenger (0x702E), 0x4C0D without guild (0x7030).
    /// </summary>
    public ushort CheckUserState(User? user, ushort wOpcode)
    {
        if (user == null)
            return ErrNoUser;
        if (user.StateKind != UserStates.StateInGame)
            return ErrNotInGame;
        switch (wOpcode)
        {
            case TransactionOpcodes.CallUserMessenger:
                return services.Messenger.FindMessenger(user.LoginInfo.JID) != null ? (ushort)1 : ErrMessenger;
            case TransactionOpcodes.CallUserGuild:
                return user.GuildID == 0 ? ErrNoGuild : (ushort)1;
            case TransactionOpcodes.CallUserOne:
                return 1;
            default:
                Diagnostics.AssertFail("CCallUserMgr::CheckUserState: opcode");
                return ErrNoUser;
        }
    }

    /// <summary>
    /// CCallUserMgr::OnCallUserRequest (0x434f90, from 0x7C00): 1 when the job started,
    /// otherwise the error the requester gets in 0x3C01. The request gets the job's data
    /// appended before it is sent on.
    /// </summary>
    public ushort OnCallUserRequest(uint dwJID, ushort wOpcode, Msg msg)
    {
        switch (wOpcode)
        {
            case TransactionOpcodes.CallUserMessenger:
                return 1;

            case TransactionOpcodes.CallUserGuild:
            {
                User? user = services.Users.FindUserByJID(dwJID);
                ushort wResult = CheckUserState(user, wOpcode);
                if (wResult != 1)
                    return wResult;
                CallUserJob job = new(services);
                job.Init(dwJID, wOpcode, 0, 180.0f, 0, 0);
                job.ReadCallerPosition(msg);
                msg.WriteUInt32(job.Dw50);
                services.Guilds.BroadcastToGuild(user!.GuildID, job);
                if (!services.Transactions.StartJob(job, user, msg))
                {
                    job.Release();
                    return ErrStart;
                }
                return 1;
            }

            case TransactionOpcodes.CallUserOne:
            {
                uint dwTargetJID = msg.ReadUInt32();
                User? user = services.Users.FindUserByJID(dwJID);
                User? target = services.Users.FindUserByJID(dwTargetJID);
                ushort wResult = CheckUserState(user, wOpcode);
                if (wResult != 1)
                    return wResult;
                wResult = CheckUserState(target, wOpcode);
                if (wResult != 1)
                    return wResult;
                CallUserJob job = new(services);
                job.Init(dwJID, wOpcode, dwTargetJID, 20.0f, 0, 0);
                job.ReadCallerPosition(msg);
                msg.WriteUInt32(job.WorldLayer);
                msg.WriteUInt32(job.Dw50);
                msg.WriteString(user!.LoginInfo.CharName);
                byte byLayer = 0;
                GameWorld? world = services.GameWorlds.FindWorld(job.WorldID);
                if (world?.LayerAt(job.LayerID) is { } layer)
                    byLayer = (byte)layer.Members.Count;
                msg.WriteByte(byLayer);
                job.AddParticipantJID(dwTargetJID);
                if (user.HasPendingJob(wOpcode))
                {
                    job.Release();
                    return ErrPending;
                }
                if (!services.Transactions.StartJob(job, user, msg))
                {
                    job.Release();
                    return ErrStart;
                }
                return 1;
            }

            default:
                Diagnostics.AssertFail("CCallUserMgr::OnCallUserRequest: opcode");
                return 1;
        }
    }

    /// <summary>
    /// CCallUserMgr::OnCallUserResult (0x435320): an accepting user gets 0x3833 {1 (guild) |
    /// 4, capacity result (one user), JID, world | layer, region, position, DWORD}.
    /// </summary>
    public void OnCallUserResult(uint dwAnswerJID, CallUserJob job, byte byAnswer)
    {
        User? user = services.Users.FindUserByJID(dwAnswerJID);
        if (user == null || byAnswer != 1)
            return;
        Msg msg;
        if (job.Opcode == TransactionOpcodes.CallUserGuild)
        {
            msg = new Msg(ShardOpcodes.CallUserResult).WriteByte(1);
        }
        else if (job.Opcode == TransactionOpcodes.CallUserOne)
        {
            byte byResult = 2;
            if (services.GameWorlds.FindWorld(job.WorldID) is { } world)
                byResult = world.CheckLayerCapacity(job.LayerID, user);
            msg = new Msg(ShardOpcodes.CallUserResult).WriteByte(4).WriteByte(byResult);
        }
        else
        {
            return;
        }
        msg.WriteUInt32(dwAnswerJID).WriteUInt32(job.WorldLayer).WriteUInt16(job.RegionID);
        msg.WriteSingle(job.X).WriteSingle(job.Y).WriteSingle(job.Z).WriteUInt32(job.Dw50);
        services.Main.SendToSession(user.LoginInfo.GameServerSession, msg);
    }
}
