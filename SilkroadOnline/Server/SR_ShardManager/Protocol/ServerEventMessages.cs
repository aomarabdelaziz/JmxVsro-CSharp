namespace OpenVSRO.ShardManager.Protocol;

/// <summary>The subtypes of a server event message 0x34F2 (SERVER_EVENT_MSG_*, ServerEventMgr.h).</summary>
public static class ServerEventMessageTypes
{
    /// <summary>{event, BYTE target[, JID, name with target 2], progress block}: a completion with its reward.</summary>
    public const byte CompletionAndReward = 1;
    /// <summary>{BYTE 1, BYTE 1, DWORD count, count x {event, progress}}: the progress of the progress events.</summary>
    public const byte SyncProgress = 2;
    /// <summary>{event, BYTE 0 | BYTE 2 + condition}: a completion without reward delay.</summary>
    public const byte Completion = 3;
    /// <summary>{event, reward}: a granted reward ended.</summary>
    public const byte RollbackReward = 4;
    /// <summary>{event, BYTE progress kind[, condition with kind 1]}: an event started.</summary>
    public const byte Register = 5;
    /// <summary>{event, BYTE b08[, target with b08 0]}: an event ended.</summary>
    public const byte End = 6;
    /// <summary>{}: the reward list begins (once, when a game server is up).</summary>
    public const byte RewardListBegin = 7;
    /// <summary>{DWORD count, count x {event, reward, remaining seconds}}: the remaining time of the rewards.</summary>
    public const byte RewardProgress = 9;
}

/// <summary>A detecting notification 0x3CF1 of a game server {DWORD target, BYTE type, DWORD JID[, DWORD count with type 2]}.</summary>
public readonly record struct ServerEventDetecting(uint Target, byte Type, uint UserJID, uint Count);

/// <summary>The readers and builders of the server event messages (ServerEventMgr.cpp).</summary>
public static class ServerEventMessages
{
    /// <summary>ServerEvent_AllocMsg: 0x34F2 {BYTE subtype}.</summary>
    public static Msg New(byte bySubType) => new Msg(ShardOpcodes.ServerEvent).WriteByte(bySubType);

    /// <summary>
    /// CServerEventMgr::OnDetectingNotify (0x67d910): the target and the type; a finished target
    /// skips the rest of the message (false). Otherwise the JID and, with type 2, the count (1
    /// for the other types).
    /// </summary>
    public static bool ReadDetecting(Msg msg, IReadOnlySet<uint> finishedTargets, out ServerEventDetecting notify)
    {
        uint dwTarget = msg.ReadUInt32();
        byte byType = msg.ReadByte();
        if (finishedTargets.Contains(dwTarget))
        {
            msg.SkipRemaining();
            notify = new ServerEventDetecting(dwTarget, byType, 0, 0);
            return false;
        }
        uint dwValue = msg.ReadUInt32();
        uint dwCount = 1;
        if (byType == 2)
            dwCount = msg.ReadUInt32();
        notify = new ServerEventDetecting(dwTarget, byType, dwValue, dwCount);
        return true;
    }

    /// <summary>
    /// The progress block of the completion messages (RefServerEvent b58 / b4D): a progress event
    /// (b58 1) with a variable condition (b4D 0) {BYTE 3, progress, condition}, with a fixed one
    /// {BYTE 1, progress}; other events {BYTE 0}.
    /// </summary>
    private static Msg WriteProgressBlock(Msg msg, byte byB58, byte byB4D, int nProgress, int nCondition)
    {
        if (byB58 != 1)
            return msg.WriteByte(0);
        if (byB4D == 0)
            return msg.WriteByte(3).WriteInt32(nProgress).WriteInt32(nCondition);
        return msg.WriteByte(1).WriteInt32(nProgress);
    }

    /// <summary>
    /// CServerEventMgr::ProcessingDelayJob_CompletionAndReward (0x67e280): {1, event, BYTE target,
    /// [JID, name with target 2], progress block}.
    /// </summary>
    public static Msg CompletionAndReward(uint dwServerEventID, byte byRewardTarget, uint dwUserJID, string? charName,
                                          byte byB58, byte byB4D, int nProgress, int nCondition)
    {
        Msg msg = New(ServerEventMessageTypes.CompletionAndReward).WriteUInt32(dwServerEventID).WriteByte(byRewardTarget);
        if (byRewardTarget == 2)
            msg.WriteUInt32(dwUserJID).WriteString(charName);
        return WriteProgressBlock(msg, byB58, byB4D, nProgress, nCondition);
    }

    /// <summary>CServerEventMgr::SyncData (0x67dc20): {2, BYTE 1, BYTE 1, DWORD count, count x {event, progress}}.</summary>
    public static Msg SyncProgress(IReadOnlyList<(int ServerEventID, int Progress)> rows)
    {
        Msg msg = New(ServerEventMessageTypes.SyncProgress).WriteByte(1).WriteByte(1).WriteUInt32((uint)rows.Count);
        for (int i = 0; i < rows.Count; ++i)
            msg.WriteInt32(rows[i].ServerEventID).WriteInt32(rows[i].Progress);
        return msg;
    }

    /// <summary>
    /// CServerEventMgr::NotifyCompletionMsg (0x67ef10): {3, event, BYTE 2 + condition} for a
    /// progress event (b58 1) with a variable condition (b4D 0), {3, event, BYTE 0} otherwise.
    /// </summary>
    public static Msg Completion(int nServerEventID, byte byB58, byte byB4D, int nCondition)
    {
        Msg msg = New(ServerEventMessageTypes.Completion).WriteInt32(nServerEventID);
        if (byB58 != 1 || byB4D != 0)
            return msg.WriteByte(0);
        return msg.WriteByte(2).WriteInt32(nCondition);
    }

    /// <summary>CServerEventMgr::ProcessingDelayJob_RollbackReward (0x67e6a0): {4, event, reward}.</summary>
    public static Msg RollbackReward(uint dwServerEventID, uint dwRewardID) =>
        New(ServerEventMessageTypes.RollbackReward).WriteUInt32(dwServerEventID).WriteUInt32(dwRewardID);

    /// <summary>CServerEventMgr::ProcessingDelayJob_WaitRegisterServerEvent (0x67e740): {5, event, BYTE b58[, condition with b58 1]}.</summary>
    public static Msg Register(int nServerEventID, byte byB58, int nCondition)
    {
        Msg msg = New(ServerEventMessageTypes.Register).WriteInt32(nServerEventID).WriteByte(byB58);
        if (byB58 == 1)
            msg.WriteInt32(nCondition);
        return msg;
    }

    /// <summary>CServerEventMgr::DeleteServerEvent (0x67f5c0): {6, event, BYTE b08[, target with b08 0]}.</summary>
    public static Msg End(uint dwServerEventID, byte byB08, uint dwTarget)
    {
        Msg msg = New(ServerEventMessageTypes.End).WriteUInt32(dwServerEventID).WriteByte(byB08);
        if (byB08 == 0)
            msg.WriteUInt32(dwTarget);
        return msg;
    }

    /// <summary>CServerEventMgr::SendRewardListOnce (0x67e130): {7}.</summary>
    public static Msg RewardListBegin() => New(ServerEventMessageTypes.RewardListBegin);

    /// <summary>CServerEventMgr::SendRewardProgressSync (0x67ded0): {9, DWORD count, count x {event, reward, remaining seconds}}.</summary>
    public static Msg RewardProgress(IReadOnlyList<(int ServerEventID, int RewardID, int Remain)> rows)
    {
        Msg msg = New(ServerEventMessageTypes.RewardProgress).WriteUInt32((uint)rows.Count);
        for (int i = 0; i < rows.Count; ++i)
            msg.WriteInt32(rows[i].ServerEventID).WriteInt32(rows[i].RewardID).WriteInt32(rows[i].Remain);
        return msg;
    }
}
