using System.Buffers.Binary;
using OpenVSRO.BSLib.DB;
using OpenVSRO.BSNet;
using OpenVSRO.GlobalManager.Jobs.Smc;
using OpenVSRO.GlobalManager.Users;
using OpenVSRO.ServerFramework;

namespace OpenVSRO.GlobalManager.Smc;

// The logged-in game users: the user list, bans, counts, franchise addresses, user log lines and
// the JID of an account.
public sealed partial class ServiceManager
{
    private const byte BanUserLoggedOut = 2;

    private void RegisterUserHandlers()
    {
        OnRequest(0x7200, OnQueryOnlineUsers);
        OnRequest(0x7201, OnBanUser);
        OnAnswer(0xA20D, OnBanAnswer);
        OnRequest(0x7204, OnUserCounts);
        OnRequest(0x7205, OnReloadFranchiseAddresses);
        OnRelayedRequest(0x6313, OnUserLogLine);
        OnRequest(0x7411, OnQueryAccountJid);
    }

    /// <summary>0x7200 {pattern}: the online users whose account matches, (massive) 0xB200 {1, users..., 0}.</summary>
    private void OnQueryOnlineUsers(Msg msg)
    {
        string pattern = msg.ReadString();
        Audit(msg.SessionId, SmcLogType.UserQuery, $"Online User Query REQ : {pattern}");
        MassiveMsg reply = SmcReply.NewMassive(0xB200).WriteByte(1);
        _main.Users.WriteUserQuery(reply, pattern);
        reply.SendTo(msg.SessionId, false);
    }

    /// <summary>
    /// 0x7201 {account}: the user's AgentServer logs it out (0x620D {JID}); 0xB201 {1}, or
    /// {2, 1} when the user is not online, {2, 2} when the relay fails.
    /// </summary>
    private void OnBanUser(Msg msg)
    {
        string account = msg.ReadString();
        Audit(msg.SessionId, SmcLogType.Ban, $"Online User Ban REQ : {account}");
        if (_main.Users.FindByAccount(account) is not { } user)
        {
            Send(msg.SessionId, new Msg(0xB201).WriteByte(2).WriteByte(1));
            return;
        }
        if (!Relay(new Msg(0x620D).WriteUInt32(user.JID), user.AgentBodyId, new RelayContext(msg.SessionId, user.AgentBodyId, user.JID)))
            Send(msg.SessionId, new Msg(0xB201).WriteByte(2).WriteByte(2));
    }

    /// <summary>The AgentServer's answer {BYTE result}: 2 means the user was logged out (removed here too).</summary>
    private void OnBanAnswer(Msg msg, uint context)
    {
        byte result = msg.ReadByte();
        if (_relays.Take(context) is not { } relay)
            return;
        if (result == BanUserLoggedOut)
            _main.Users.Unregister(relay.Value);
        Send(relay.SmcSession, new Msg(0xB201).WriteByte(1));
    }

    /// <summary>0x7204: 0xB204 {division, online, visited today, visited, users per shard}.</summary>
    private void OnUserCounts(Msg msg)
    {
        (int online, int visitedToday, int visitedTotal) = _main.Users.GetCounts();
        Msg reply = new Msg(0xB204).WriteByte(ServerArch.SelfBody!.DivisionId)
            .WriteInt32(online).WriteInt32(visitedToday).WriteInt32(visitedTotal);
        _main.Users.UpdateShardCounts();
        ContentUserRegistry.WriteShardCounts(reply);
        Send(msg.SessionId, reply);
    }

    /// <summary>0x7205: reloads the franchise addresses; 0xB205 {1, DWORD count} or {2}.</summary>
    private void OnReloadFranchiseAddresses(Msg msg)
    {
        // The original's log text.
        Audit(msg.SessionId, SmcLogType.ServerControl, "Launch Server REQ");
        int count = _main.ReloadFranchiseAddresses();
        Send(msg.SessionId, count < 0 ? new Msg(0xB205).WriteByte(2) : new Msg(0xB205).WriteByte(1).WriteInt32(count));
    }

    /// <summary>0x6313 {JID, text} (relayed from an AgentServer): logged with the user's account; 0xA313 {1}.</summary>
    private void OnUserLogLine(Msg msg, uint relayId)
    {
        uint jid = msg.ReadUInt32();
        string text = msg.ReadString();
        if (_main.Users.Find(jid) is { } user)
            AuditUser(user.ID, text);
        _main.SendRelayReply(msg.SessionId, relayId, new Msg(0xA313).WriteByte(1));
    }

    /// <summary>
    /// 0x7411 {account}: the JID of a game account (account DB; the table depends on the
    /// division): 0xB411 {1, DWORD}, {2, 1} without a row, {2, 0} when the query fails.
    /// </summary>
    private static void OnQueryAccountJid(Msg msg)
    {
        string account = GmUtil.Sql(msg.ReadString());
        Msg reply = new(0xB411);
        DBQuery query = new(GmDB.Account, 1, 4);
        BinaryPrimitives.WriteUInt32LittleEndian(query.Buffer, uint.MaxValue);
        query.Trigger = q =>
        {
            if (q.RowFetched)
                reply.WriteByte(1).WriteBytes(q.Buffer.AsSpan(q.BufferOffset, 4));
            return true;
        };
        string text = (ServerArch.SelfBody!.Division?.Id ?? 0) switch
        {
            1 or 2 => $"select sr_code from sr_member1 with (nolock) where sr_id = '{account}'",
            4 => $"select nID from sr_member1 with (nolock) where sr_id = '{account}'",
            18 => $"select nID from _User with (nolock) where szUserID = '{account}'",
            _ => $"select JID from TB_User with (nolock) where strUserID = '{account}'",
        };
        if (query.ExecuteFormat(text) < 0)
            reply.WriteByte(2).WriteByte(0);
        else if (BinaryPrimitives.ReadUInt32LittleEndian(query.Buffer) == uint.MaxValue)
            reply.WriteByte(2).WriteByte(1);
        Send(msg.SessionId, reply);
    }
}
