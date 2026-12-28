using JmxVsro.GameServer.ServerEvents;
using JmxVsro.GameServer.World;

namespace JmxVsro.GameServer.Commands.Gm;

// The world and shard commands of OnGMCommandReq: 10 SetGameTime, 21 / 22 the event daemon jobs,
// 32 the siege jobs (CGObjPC::RunSiegeGMJob), 33 / 42 / 43 / 48 / 50 the shard manager messages
// (GMSend34BB), 55 a trigger of the GM's layer.
public static partial class GmCommands
{
    /// <summary>MSG_SHARD_GM_34BB: the commands 42 / 43 to the shard manager {BYTE 0 / 1}.</summary>
    public const ushort MsgShardGm34BB = 0x34BB;
    /// <summary>MSG_SHARD_GM_74B0: command 48 to the shard manager {BYTE 3, DWORD value}.</summary>
    public const ushort MsgShardGm74B0 = 0x74B0;
    /// <summary>MSG_SHARD_GM_74D0: command 50 to the shard manager {BYTE 3, kind, ...}.</summary>
    public const ushort MsgShardGm74D0 = 0x74D0;

    private static int s_nSiegeJobNoted;

    /// <summary>Command 10, SetGameTime {BYTE hour}: 0x7808 {0x7010, JID, 10, hour} to the shard manager; no answer.</summary>
    private static void OnSetGameTime(GmCommandContext ctx)
    {
        byte byHour = ctx.Request.ReadByte();
        Msg relay = ctx.NewRelay();
        relay.WriteByte(byHour);
        ctx.Game.ShardManagerSender(relay);
        ctx.Log = Fit($"SetGameTime to {byHour}");
        ctx.End = GmEnd.Release;
    }

    /// <summary>
    /// Command 21: a job of the event daemon from the request (ED_Job::Read); one the manager
    /// accepts (CEventDaemonMgr::CheckEventJobValidityWrap with the GM's world / layer) answers
    /// {1, 21} and logs its name, another {2, 21}.
    /// </summary>
    /// <remarks>As in the original, the accepted job is not kept by the manager.</remarks>
    private static void OnEventDaemonRegister(GmCommandContext ctx)
    {
        EventDaemonJob job = new();
        bool bRegistered = false;
        if (job.Read(ctx.Request))
        {
            uint dwWorldLayer = GameWorldManager.MakeKey(ctx.Player.WorldID, ctx.Player.LayerID);
            bRegistered = ctx.Game.EventDaemons.CheckEventJobValidityWrap(job, dwWorldLayer);
        }
        if (bRegistered)
        {
            ctx.Log = Fit($"EventDaemon Registered: [{job.Name}]");
            ctx.WriteResult(1, ctx.Command);
        }
        else
        {
            ctx.WriteResult(2, ctx.Command);
        }
    }

    /// <summary>Command 22 {name}: the event daemon job of the name leaves the manager; {1, 22}.</summary>
    private static void OnEventDaemonUnregister(GmCommandContext ctx)
    {
        string name = ctx.Request.ReadString();
        ctx.Game.EventDaemons.UnregisterJob(name);
        ctx.Log = Fit($"EventDaemon Unregistered: [{name}]");
        ctx.WriteResult(1, ctx.Command);
    }

    /// <summary>
    /// Command 32 {BYTE kind, the job's arguments} (CGObjPC::RunSiegeGMJob, 0x51A4F0): the jobs 10
    /// (build), 11 (upgrade), 12 (repair) and 21 (the state) of the siege fortress manager on a
    /// structure; {1, 32} when the job returns 1, else {2, 32} (any other kind).
    /// </summary>
    /// <remarks>
    /// Not ported yet: the siege structures (CGObjSiegeStruct, CSiegeFortressMgr::Sub6341B0 /
    /// Sub634350 / Sub634950 / Sub634E30) are not ported; those kinds are noted once, their
    /// arguments skipped, and answer {2, 32} (without the job's own {kind, 2, error} 0xB05E).
    /// </remarks>
    private static void OnSiegeJob(GmCommandContext ctx)
    {
        byte byKind = ctx.Request.ReadByte();
        if (byKind is 10 or 11 or 12 or 21)
        {
            Note(ref s_nSiegeJobNoted, "the siege structure jobs 10 / 11 / 12 / 21 of the GM command 32 (CSiegeFortressMgr::Sub6341B0 / Sub634350 / Sub634950 / Sub634E30)");
            ctx.Request.SkipRemaining();
        }
        ctx.WriteResult(2, ctx.Command);
    }

    /// <summary>Command 33 {BYTE}: 0x7808 {0x7010, JID, 33, BYTE} to the shard manager; {1, 33}.</summary>
    private static void OnShardByte(GmCommandContext ctx)
    {
        byte byValue = ctx.Request.ReadByte();
        Msg relay = ctx.NewRelay();
        relay.WriteByte(byValue);
        ctx.Game.ShardManagerSender(relay);
        ctx.WriteResult(1, ctx.Command);
    }

    /// <summary>GMSend34BB (sub_5209E0), the commands 42 / 43: 0x34BB {0 / 1} to the shard manager; {1, command}.</summary>
    private static void OnShard34BB(GmCommandContext ctx)
    {
        Msg shard = new(MsgShardGm34BB);
        shard.WriteByte(ctx.Command == 42 ? (byte)0 : (byte)1);
        ctx.Game.ShardManagerSender(shard);
        ctx.WriteResult(1, ctx.Command);
    }

    /// <summary>Command 48 {BYTE}: 0x74B0 {3, DWORD of the BYTE} to the shard manager; {1, 48}.</summary>
    private static void OnShard74B0(GmCommandContext ctx)
    {
        byte byValue = ctx.Request.ReadByte();
        Msg shard = new(MsgShardGm74B0);
        shard.WriteByte(3).WriteUInt32(byValue);
        ctx.Game.ShardManagerSender(shard);
        ctx.WriteResult(1, ctx.Command);
    }

    /// <summary>
    /// Command 50 {BYTE kind, BYTE mode below 4, [BYTE for the kinds 6 / 7]}: 0x74D0 {3, kind,
    /// mode} to the shard manager; the kinds 6 / 7 send {3, kind, JID, mode, BYTE} instead, kind 6
    /// adding the party ID (mode 1), the guild ID (mode 2) or the maximum level (BYTE); {1, 50}. A
    /// mode of 4 or more {2, 50}.
    /// </summary>
    private static void OnShard74D0(GmCommandContext ctx)
    {
        Msg req = ctx.Request;
        byte byKind = req.ReadByte();
        byte byMode = req.ReadByte();
        if (byMode >= 4)
        {
            req.SkipRemaining();
            ctx.WriteResult(2, ctx.Command);
            return;
        }
        Msg shard = new(MsgShardGm74D0);
        shard.WriteByte(3).WriteByte(byKind);
        if (byKind == 6 || byKind == 7)
        {
            byte byValue = req.ReadByte();
            shard.WriteUInt32(ctx.Player.JID).WriteByte(byMode).WriteByte(byValue);
            if (byKind == 6)
            {
                if (byMode == 1)
                    shard.WriteUInt32(ctx.Player.PartyID);
                else if (byMode == 2)
                    shard.WriteUInt32(ctx.Player.GuildID);
                else
                    shard.WriteByte(ctx.Player.GetMaxLevel());
            }
        }
        else
        {
            shard.WriteByte(byMode);
        }
        req.SkipRemaining();
        ctx.Game.ShardManagerSender(shard);
        ctx.WriteResult(1, ctx.Command);
    }

    /// <summary>
    /// Command 55 {name}: the trigger of the code name in the GM's world / layer runs
    /// (CGameWorldMgr::RunTriggerByCodeName, sub_5F9A20, with the GM's JID): {1 | 2, 55}.
    /// </summary>
    private static void OnRunTrigger(GmCommandContext ctx)
    {
        string name = ctx.Request.ReadString();
        uint dwWorldLayer = GameWorldManager.MakeKey(ctx.Player.WorldID, ctx.Player.LayerID);
        byte byResult = ctx.Game.Worlds.RunTriggerByCodeName(name, dwWorldLayer, ctx.Player.JID) ? (byte)1 : (byte)2;
        ctx.WriteResult(byResult, ctx.Command);
    }
}
