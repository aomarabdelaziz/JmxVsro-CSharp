using OpenVSRO.ShardManager.Protocol;

namespace OpenVSRO.ShardManager.Guilds;

// The guild and alliance crests (Guild.cpp). A new crest goes to the crest uploader with the next
// revision; its answer reaches the main process as 0x380E 5 / 6 and comes back here
// (OnCrestRevUpdate / SendCrestError).
public sealed partial class GuildManager
{
    /// <summary>
    /// Subtype 38, CGuildManager::OnGuildCrestRequest38 (0x43a330): {request, guild, crest}: the
    /// answer {1} goes first, then the crest is posted to the uploader with LastCrestRev + 1
    /// (<see cref="GuildResults.CrestError"/> when there is no record or the revision is at
    /// int.MaxValue).
    /// </summary>
    private void OnGuildCrestRequest38(Msg msg)
    {
        uint dwSessionID = msg.SessionId;
        uint dwRequestID = msg.ReadUInt32();
        uint dwGuildID = msg.ReadUInt32();
        byte[] crest = GuildMessages.ReadCrest(msg);
        Guild? guild = FindGuildT(dwGuildID);
        if (guild == null)
        {
            SendAckResult(dwSessionID, dwRequestID, GuildResults.GuildNotFound);
            return;
        }
        if (guild.Record == null || guild.Record.LastCrestRev == int.MaxValue)
        {
            SendCrestError(dwRequestID, dwSessionID);
            return;
        }
        int nCrestRev = guild.Record.LastCrestRev + 1;
        SendAckResult(dwSessionID, dwRequestID, GuildResults.Ok);
        _services.CrestUploader.PostUploadRequest(dwRequestID, dwSessionID, 1, dwGuildID, (uint)nCrestRev, crest);
    }

    /// <summary>
    /// Subtype 39, CGuildManager::OnGuildCrestUpdate (0x43a4e0): {request, guild}: the crest is
    /// removed (revision 0; 0x4C4F without one); the answer goes before 0x38F5 subtype 39.
    /// </summary>
    private void OnGuildCrestUpdate(Msg msg)
    {
        uint dwSessionID = msg.SessionId;
        uint dwRequestID = msg.ReadUInt32();
        uint dwGuildID = msg.ReadUInt32();
        Guild? guild = FindGuildT(dwGuildID);
        if (guild == null)
        {
            SendAckResult(dwSessionID, dwRequestID, GuildResults.GuildNotFound);
            return;
        }
        if (guild.Record == null || guild.Record.CurCrestRev == 0)
        {
            SendAckResult(dwSessionID, dwRequestID, GuildResults.NoCrest);
            return;
        }
        ushort wResult = guild.SetCrestRev(0);
        SendAckResult(dwSessionID, dwRequestID, wResult);
        if (wResult != GuildResults.Ok)
            return;
        SendGuildCrestResult(dwGuildID, 0);
    }

    /// <summary>Subtype 40, CGuildManager::OnUnionCrestRequest40 (0x43a630): as subtype 38 for an alliance (kind 2).</summary>
    private void OnUnionCrestRequest40(Msg msg)
    {
        uint dwSessionID = msg.SessionId;
        uint dwRequestID = msg.ReadUInt32();
        uint dwAllianceID = msg.ReadUInt32();
        byte[] crest = GuildMessages.ReadCrest(msg);
        ShardAlliance? alliance = FindShardAlliance(dwAllianceID);
        if (alliance == null)
        {
            SendAckResult(dwSessionID, dwRequestID, GuildResults.NotInUnion);
            return;
        }
        if (alliance.Record == null || alliance.GetLastCrestRev() == int.MaxValue)
        {
            SendCrestError(dwRequestID, dwSessionID);
            return;
        }
        int nCrestRev = alliance.GetLastCrestRev() + 1;
        SendAckResult(dwSessionID, dwRequestID, GuildResults.Ok);
        _services.CrestUploader.PostUploadRequest(dwRequestID, dwSessionID, 2, dwAllianceID, (uint)nCrestRev, crest);
    }

    /// <summary>Subtype 41, CGuildManager::OnUnionCrestUpdate (0x43a7e0): as subtype 39 for an alliance (0x38F5 subtype 41).</summary>
    private void OnUnionCrestUpdate(Msg msg)
    {
        uint dwSessionID = msg.SessionId;
        uint dwRequestID = msg.ReadUInt32();
        uint dwAllianceID = msg.ReadUInt32();
        ShardAlliance? alliance = FindShardAlliance(dwAllianceID);
        if (alliance == null)
        {
            SendAckResult(dwSessionID, dwRequestID, GuildResults.NotInUnion);
            return;
        }
        if (alliance.Record == null || alliance.GetCurCrestRev() == 0)
        {
            SendAckResult(dwSessionID, dwRequestID, GuildResults.NoCrest);
            return;
        }
        ushort wResult = alliance.SetCrestRev(0);
        SendAckResult(dwSessionID, dwRequestID, wResult);
        if (wResult != GuildResults.Ok)
            return;
        SendUnionCrestResult(dwAllianceID, 0);
    }

    /// <summary>CGuildManager::SendCrestError (0x43ae80): the crest uploader failed: 0xB8F7 {request, 2, 0x4C50}.</summary>
    public void SendCrestError(uint dwRequestID, uint dwSessionID) =>
        SendAckResult(dwSessionID, dwRequestID, GuildResults.CrestError);

    /// <summary>
    /// CGuildManager::OnCrestRevUpdate (0x43aef0): the crest is stored: the revision of the guild
    /// (kind 1) or alliance (else) is saved; the answer {1} goes before 0x38F5 subtype 38 / 40.
    /// An unknown guild / alliance or a failed save answers <see cref="SendCrestError"/>.
    /// </summary>
    public void OnCrestRevUpdate(byte byKind, uint dwRequestID, uint dwSessionID, uint dwID, int nCrestRev)
    {
        if (byKind == 1)
        {
            Guild? guild = FindGuildT(dwID);
            if (guild == null || guild.SetCrestRev(nCrestRev) != GuildResults.Ok)
            {
                SendCrestError(dwRequestID, dwSessionID);
                return;
            }
        }
        else
        {
            ShardAlliance? alliance = FindShardAlliance(dwID);
            if (alliance == null || alliance.SetCrestRev(nCrestRev) != GuildResults.Ok)
            {
                SendCrestError(dwRequestID, dwSessionID);
                return;
            }
        }
        SendAckResult(dwSessionID, dwRequestID, GuildResults.Ok);
        if (byKind == 1)
            SendGuildCrestResult(dwID, nCrestRev);
        else
            SendUnionCrestResult(dwID, nCrestRev);
    }
}
