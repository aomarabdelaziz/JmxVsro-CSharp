using OpenVSRO.ServerCommon.Guilds;
using OpenVSRO.ServerCommon.Records;

namespace OpenVSRO.ShardManager.Guilds;

// The unions (alliances) of the guilds (Guild.cpp).
public sealed partial class GuildManager
{
    /// <summary>
    /// Subtype 11, CGuildManager::OnUnionInvite (0x438f70): {request, guild, target guild, target
    /// CharID}: the target must be a guild master outside a union. A guild without union founds one
    /// (0x38F5 subtype 11); the master guild of a union adds the target to a free slot (subtype 13).
    /// </summary>
    private void OnUnionInvite(Msg msg)
    {
        uint dwSessionID = msg.SessionId;
        uint dwRequestID = msg.ReadUInt32();
        uint dwGuildID = msg.ReadUInt32();
        uint dwTargetGuildID = msg.ReadUInt32();
        uint dwTargetCharID = msg.ReadUInt32();
        ushort wResult;
        Guild? guild = FindGuildT(dwGuildID);
        Guild? target = null;
        if (guild == null)
        {
            wResult = GuildResults.GuildNotFound;
        }
        else if ((target = FindGuildT(dwTargetGuildID)) == null)
        {
            wResult = GuildResults.TargetNotFound;
        }
        else if (target.GetAllianceID() != 0)
        {
            wResult = GuildResults.AlreadyInUnion;
        }
        else if (!target.IsMemberMaster(dwTargetCharID))
        {
            wResult = GuildResults.TargetNotMaster;
        }
        else
        {
            uint dwAllianceID = guild.GetAllianceID();
            if (dwAllianceID == 0)
            {
                wResult = DBCreateUnion(guild, target, out dwAllianceID);
                if (wResult == GuildResults.Ok)
                    SendUnionCreated(dwAllianceID, guild.GetID(), target.GetID());
            }
            else
            {
                ShardAlliance? alliance = FindShardAlliance(dwAllianceID);
                if (alliance == null)
                {
                    wResult = GuildResults.UnionNotFound;
                }
                else if (alliance.GetMasterGuildID() != dwGuildID)
                {
                    wResult = GuildResults.NotMaster;
                }
                else
                {
                    byte bySlot = alliance.FindEmptySlot();
                    if (bySlot == 0)
                    {
                        wResult = GuildResults.UnionFull;
                    }
                    else
                    {
                        wResult = alliance.AddGuild(target, bySlot);
                        if (wResult == GuildResults.Ok)
                            SendUnionGuildAdded(dwAllianceID, target.GetID(), bySlot);
                    }
                }
            }
        }
        SendAckResult(dwSessionID, dwRequestID, wResult);
    }

    /// <summary>
    /// Subtype 16, CGuildManager::OnUnionLeave (0x4391d0): {request, guild, CharID}: the master
    /// takes the guild out of its union (0x38F5 subtype 18 reason 1); the answer goes before the
    /// disbanding notice of an ended union.
    /// </summary>
    private void OnUnionLeave(Msg msg)
    {
        uint dwSessionID = msg.SessionId;
        uint dwRequestID = msg.ReadUInt32();
        uint dwGuildID = msg.ReadUInt32();
        uint dwCharID = msg.ReadUInt32();
        Guild? guild = FindGuildT(dwGuildID);
        ushort wResult;
        uint dwAllianceID = 0;
        byte byLeave = 1;
        if (guild == null)
        {
            wResult = GuildResults.GuildNotFound;
        }
        else if (!guild.IsMemberMaster(dwCharID))
        {
            wResult = GuildResults.NotMaster;
        }
        else if ((dwAllianceID = guild.GetAllianceID()) == 0)
        {
            wResult = GuildResults.NotInUnion;
        }
        else
        {
            wResult = guild.LeaveUnion(ref byLeave);
            if (wResult == GuildResults.Ok)
                SendUnionGuildRemoved(dwAllianceID, dwGuildID, 1);
        }
        SendAckResult(dwSessionID, dwRequestID, wResult);
        if (wResult == GuildResults.Ok && byLeave == 3)
            SendUnionDisbanded(dwAllianceID);
    }

    /// <summary>
    /// Subtype 17, CGuildManager::OnUnionKick (0x439350): {request, guild, CharID, target guild}:
    /// the master of the union's master guild removes the target (0x38F5 subtype 18 reason 2); the
    /// answer goes before the disbanding notice of an ended union.
    /// </summary>
    private void OnUnionKick(Msg msg)
    {
        uint dwSessionID = msg.SessionId;
        uint dwRequestID = msg.ReadUInt32();
        uint dwGuildID = msg.ReadUInt32();
        uint dwCharID = msg.ReadUInt32();
        uint dwTargetGuildID = msg.ReadUInt32();
        Guild? guild = FindGuildT(dwGuildID);
        Guild? target;
        ushort wResult;
        uint dwAllianceID = 0;
        byte byLeave = 2;
        if (guild == null)
        {
            wResult = GuildResults.GuildNotFound;
        }
        else if (!guild.IsMemberMaster(dwCharID))
        {
            wResult = GuildResults.NotMaster;
        }
        else if ((target = FindGuildT(dwTargetGuildID)) == null)
        {
            wResult = GuildResults.TargetNotFound;
        }
        else
        {
            dwAllianceID = target.GetAllianceID();
            Alliance? alliance = FindAlliance(dwAllianceID);
            if (alliance == null || guild.GetAllianceID() != dwAllianceID || !alliance.HasGuild(dwTargetGuildID))
            {
                wResult = GuildResults.KickUnionNotFound;
            }
            else if (alliance.GetMasterGuildID() != dwGuildID)
            {
                wResult = GuildResults.NotMaster;
            }
            else
            {
                wResult = target.LeaveUnion(ref byLeave);
                if (wResult == GuildResults.Ok)
                    SendUnionGuildRemoved(dwAllianceID, dwTargetGuildID, 2);
            }
        }
        SendAckResult(dwSessionID, dwRequestID, wResult);
        if (wResult == GuildResults.Ok && byLeave == 3)
            SendUnionDisbanded(dwAllianceID);
    }

    /// <summary>
    /// CGuildManager::DBCreateUnion (0x43bb60): _AllianceCreate; the new alliance is loaded and
    /// added, both guilds get it in their records (not saved: the procedure did). -2 and -1 are
    /// logged ("DBJOB_UpdateGuildAlliance" / "DBJOB_InsertAlliance").
    /// </summary>
    public ushort DBCreateUnion(Guild master, Guild member, out uint dwAllianceID)
    {
        dwAllianceID = 0;
        if (!Sql.ExecProcedure(GuildSql.AllianceCreate(master.GetID(), member.GetID()), out int nResult))
            return GuildResults.Failed;
        if (nResult > 0)
        {
            dwAllianceID = (uint)nResult;
            InstanceAlliedClan? record = LoadAllianceById((uint)nResult);
            if (record == null)
            {
                Diagnostics.AssertFail("CGuildManager::DBCreateUnion: no record");
                return GuildResults.Failed;
            }
            Alliance alliance = AddAlliance(record);
            master.SetAllianceID(alliance, 0);
            member.SetAllianceID(alliance, 0);
            return GuildResults.Ok;
        }
        if (nResult == -2)
            Log.Printf(LogFlags.Warning, $"DBJOB_UpdateGuildAlliance GUILD[{(int)master.GetID()},{(int)member.GetID()}]");
        else if (nResult == -1)
            Log.Printf(LogFlags.Warning, $"DBJOB_InsertAlliance: GUILD[{(int)master.GetID()},{(int)member.GetID()}]");
        return GuildResults.Failed;
    }

    /// <summary>CGuildManager::DisbandUnion (0x43be50): <see cref="ShardAlliance.DBRemove"/>, then the alliance is removed.</summary>
    public ushort DisbandUnion(uint dwAllianceID)
    {
        ShardAlliance? alliance = FindShardAlliance(dwAllianceID);
        if (alliance == null)
            return GuildResults.NotInUnion;
        ushort wResult = alliance.DBRemove();
        if (wResult != GuildResults.Ok)
            return wResult;
        RemoveAlliance(dwAllianceID);
        return GuildResults.Ok;
    }
}
