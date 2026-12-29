using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Trade;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Guilds;

namespace JmxVsro.GameServer.Social.Guilds;

/// <summary>
/// trs_sm_guildjob (Transaction.cpp:2817): a guild job to the shard manager, 0x78F7 {query type,
/// owner game ID, ...}, answered by 0xB8F7 {job ID, result, ...}. The requester and the target are
/// JIDs. The fields of the original's +34 / +38 / +3C are <see cref="Value1"/> .. <see cref="Value3"/>
/// (the base's Param1 is init-only and answers the questions 0x3080).
/// </summary>
public sealed class GuildJob : WaitResponse
{
    /// <summary>trs_sm_guildjob::ctor (0x46DF10): owned by the game ID, answer 0xB8F7, 30 s.</summary>
    public GuildJob(Game game, uint dwOwnerID) : base(game, dwOwnerID, GuildOpcodes.JobAnswer)
    {
        Timeout = 30.0f;
    }

    /// <summary>+30 m_dwTarget (the base's is init-only; set by the job kinds 2, 3 and 37).</summary>
    public uint JobTarget { get; set; }
    /// <summary>+34 m_dwParam1.</summary>
    public uint Value1 { get; set; }
    /// <summary>+38 m_dwParam2.</summary>
    public uint Value2 { get; set; }
    /// <summary>+3C m_dwParam3.</summary>
    public uint Value3 { get; set; }
    /// <summary>+54 m_strName: the guild name of query type 0.</summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>+70 m_strText: the text of query type 37 (and the strings of types 10 / 33, the original's pointers).</summary>
    public string Text { get; set; } = string.Empty;
    /// <summary>The second string of query type 10 (the original's +38 pointer).</summary>
    public string Text2 { get; set; } = string.Empty;
    /// <summary>+8C m_abData: the 0x100-byte block of query types 38 / 40.</summary>
    public byte[] Data { get; } = new byte[0x100];
    /// <summary>The pairs of query type 20 (the original's +34 vector pointer).</summary>
    public IReadOnlyList<(uint CharID, uint Permission)> Pairs { get; set; } = [];
    /// <summary>+18C m_WarData: the war data of query type 50.</summary>
    public GuildJobData WarData { get; set; }

    /// <summary>The requester (+2C) of the job; the base's init-only property.</summary>
    public uint JobRequester { get; set; }

    /// <summary>trs_sm_guildjob::OnTimeout: CGuildManager::OnTrsFailed with 0x4C10.</summary>
    public override void OnTimeout() => Game.Guilds.OnTrsFailed(this, GuildError.TimedOut);

    /// <summary>trs_sm_guildjob::OnFailure: CGuildManager::OnTrsFailed with the error.</summary>
    public override void OnFailure(ushort wError) => Game.Guilds.OnTrsFailed(this, wError);

    /// <summary>
    /// trs_sm_guildjob::OnSuccess: type 0 reads the new guild ID (+38), type 43 a DWORD (+34);
    /// then CGuildManager::OnJobResult.
    /// </summary>
    public override void OnSuccess(Msg msg)
    {
        if (QueryType == 0)
            Value2 = msg.ReadUInt32();
        else if (QueryType == 43)
            Value1 = msg.ReadUInt32();
        Game.Guilds.OnJobResult(this);
    }

    /// <summary>
    /// trs_sm_guildjob::Request: 0x78F7 {type, owner, the fields of the type} to the shard
    /// manager; 1 (an unknown type asserts and sends the head).
    /// </summary>
    public override int Request()
    {
        Msg msg = NewShardRequest(GuildOpcodes.JobRequest);
        switch (QueryType)
        {
            case 0:
                if (Name.Length == 0 || Value1 == 0)
                    Diagnostics.AssertFail("trs_sm_guildjob::Request: no name or CharID");
                msg.WriteUInt32(JobRequester);
                msg.WriteString(Name);
                msg.WriteUInt32(Value1);
                break;
            case 1:
            case 16:
            case 19:
            case 30:
                msg.WriteUInt32(SubjectID).WriteUInt32(Value1);
                break;
            case 2:
                msg.WriteUInt32(SubjectID).WriteUInt32(JobTarget);
                break;
            case 3:
            case 36:
            case 43:
            case 46:
                msg.WriteUInt32(SubjectID).WriteUInt32(Value1).WriteByte((byte)Value2);
                break;
            case 9:
            case 21:
            case 39:
            case 41:
                msg.WriteUInt32(SubjectID);
                break;
            case 10:
                msg.WriteUInt32(SubjectID);
                msg.WriteString(Text);
                msg.WriteString(Text2);
                Text = string.Empty;
                Text2 = string.Empty;
                break;
            case 11:
            case 17:
            case 42:
                msg.WriteUInt32(SubjectID).WriteUInt32(Value1).WriteUInt32(Value2);
                break;
            case 20:
                msg.WriteUInt32(SubjectID);
                if (Pairs.Count > 0xFF)
                    Diagnostics.AssertFail("trs_sm_guildjob::Request: pairs");
                msg.WriteByte((byte)Pairs.Count);
                foreach ((uint dwCharID, uint dwPermission) in Pairs)
                    msg.WriteUInt32(dwCharID).WriteUInt32(dwPermission);
                break;
            case 33:
                msg.WriteUInt32(SubjectID);
                msg.WriteString(Text);
                break;
            case 37:
                msg.WriteUInt32(SubjectID).WriteUInt32(JobTarget);
                msg.WriteString(Text);
                break;
            case 38:
            case 40:
                msg.WriteUInt32(SubjectID);
                msg.WriteBytes(Data);
                break;
            case 44:
                msg.WriteUInt32(SubjectID).WriteUInt32(Value2);
                break;
            case 50:
                msg.WriteUInt32(Value1).WriteUInt32(Value2);
                WarData.Write(msg);
                break;
            default:
                Diagnostics.AssertFail("trs_sm_guildjob::Request: query type " + QueryType);
                break;
        }
        Game.ShardManagerSender(msg);
        return 1;
    }

    // FindLockablePC: the player of the JID while he is still a player with it.
    private PlayerCharacter? FindLockablePC(uint dwJID) =>
        Game.FindPlayerByJID(dwJID) is { } pc && pc.JID == dwJID ? pc : null;

    /// <summary>
    /// trs_sm_guildjob::Lock: the async query lock of the requester (types 0, 1, 3, 9 .. 11, 16,
    /// 17, 19 .. 21, 30, 33, 36, 42 .. 44, 46) or the target (2); none for 37 .. 41 and 50.
    /// </summary>
    public override void Lock()
    {
        switch (QueryType)
        {
            case 0: case 1: case 3: case 9: case 10: case 11: case 16: case 17: case 19: case 20:
            case 21: case 30: case 33: case 36: case 42: case 43: case 44: case 46:
                Game.FindPlayerByJID(JobRequester)?.SetAsyncQueryPending(1);
                break;
            case 2:
                Game.FindPlayerByJID(JobTarget)?.SetAsyncQueryPending(1);
                break;
            case 37: case 38: case 39: case 40: case 41: case 50:
                break;
            default:
                Diagnostics.AssertFail("trs_sm_guildjob::Lock: query type " + QueryType);
                break;
        }
    }

    /// <summary>
    /// trs_sm_guildjob::Unlock: types 0, 1, 3, 9 the counted unlock of the requester (a player
    /// without a pending query logs "trs_sm_guildjob::Unlock() - QueryType: %d, RefCount: %d,
    /// Registered: %d", 0x2000000); 2 the target; the other locked types the requester.
    /// </summary>
    /// <remarks>
    /// Deviation: the port's player has no lock count (CGObjPC::m_nLockCount); the pending query
    /// byte stands for a positive count, and the logged RefCount is 0.
    /// </remarks>
    public override void Unlock()
    {
        switch (QueryType)
        {
            case 0: case 1: case 3: case 9:
            {
                if (FindLockablePC(JobRequester) is not { } pc)
                    break;
                if (pc.AsyncQueryPending)
                {
                    pc.SetAsyncQueryPending(0);
                    break;
                }
                int nRegistered = Game.Transactions.Find(OwnerID) != null ? 1 : 0;
                Diagnostics.Log(LogFlags.Fatal, $"trs_sm_guildjob::Unlock() - QueryType: {QueryType}, RefCount: 0, Registered: {nRegistered}");
                break;
            }
            case 2:
                FindLockablePC(JobTarget)?.SetAsyncQueryPending(0);
                break;
            case 10: case 11: case 16: case 17: case 19: case 20: case 21: case 30: case 33: case 36:
            case 42: case 43: case 44: case 46:
                FindLockablePC(JobRequester)?.SetAsyncQueryPending(0);
                break;
            case 37: case 38: case 39: case 40: case 41: case 50:
                break;
            default:
                Diagnostics.AssertFail("trs_sm_guildjob::Unlock: query type " + QueryType);
                break;
        }
    }
}
