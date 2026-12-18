using OpenVSRO.BSNet;
using OpenVSRO.GlobalManager.Billing;
using OpenVSRO.GlobalManager.Users;
using OpenVSRO.GlobalManager.Validation;
using OpenVSRO.ServerFramework;

namespace OpenVSRO.GlobalManager;

// Logins and logouts of the AgentServers, login checks of the GatewayServers, failed validations.
public sealed partial class GlobalManagerMainProcess
{
    private const int LogoutPartSize = 1000;

    // "알수없는" (unknown) in code page 949, as the original's log line.
    private static readonly string UnknownShardText = Ansi.Encoding.GetString([0xBE, 0xC6, 0xBB, 0xD4, 0xBD, 0xCE]);

    /// <summary>0x6200 {IP, JID, BYTE}: may the user log in? 0xA200 {JID, 1} or {JID, 2, refusal}.</summary>
    private void OnUserCheck(Msg msg, uint relayId)
    {
        uint ip = msg.ReadUInt32();
        uint jid = msg.ReadUInt32();
        msg.ReadByte();
        LoginRefusal refusal = Billing.IsReady ? Users.CheckLogin(jid, ip) : LoginRefusal.BillingRefused;
        Msg reply = new Msg(GlobalOpcodes.UserCheckAck).WriteUInt32(jid);
        if (refusal == LoginRefusal.None)
            reply.WriteByte(1);
        else
            reply.WriteByte(2).WriteByte((byte)refusal);
        SendRelayReply(msg.SessionId, relayId, reply);
    }

    /// <summary>
    /// 0x6201 {IP, JID, account, content, shard, AgentServer, MAC (6), WORD play time, DWORD
    /// time}: the user is registered and passed to billing. 0xA201 {JID, 1, address kind, WORD
    /// play time} or {JID, 2, refusal}, now or when the billing server answers.
    /// </summary>
    private void OnUserLogin(Msg msg, uint relayId)
    {
        uint ip = msg.ReadUInt32();
        uint jid = msg.ReadUInt32();
        string account = msg.ReadString();
        byte contentId = msg.ReadByte();
        ushort shardId = msg.ReadUInt16();
        ushort agentBodyId = msg.ReadUInt16();
        Span<byte> mac = stackalloc byte[6];
        msg.ReadBytes(mac);
        ushort playTime = msg.ReadUInt16();
        int lastPlayed = unchecked((int)msg.ReadUInt32());

        ContentUser user = new()
        {
            IP = ip,
            JID = jid,
            ID = account,
            ContentId = contentId,
            ShardId = shardId,
            AgentBodyId = agentBodyId,
            MAC = FormatMac(mac),
            RequestSessionId = msg.SessionId,
            RequestRelayId = relayId,
        };
        // Only today's play time is kept; another day's starts the count now.
        if (GmUtil.IsNotToday(lastPlayed))
            user.PlayTime.RestartNow();
        else
            user.PlayTime.EarlierSeconds = playTime;

        LoginRefusal refusal = Users.Register(user, out ContentUser? registered);
        if (refusal != LoginRefusal.None)
        {
            SendRelayReply(msg.SessionId, relayId, LoginAck(jid, refusal, null));
            return;
        }

        BillingDecision decision = Billing.UserLoggedIn(registered!);
        if (decision == BillingDecision.Pending)
            return;
        SendRelayReply(msg.SessionId, relayId,
            LoginAck(jid, decision == BillingDecision.Accepted ? LoginRefusal.None : LoginRefusal.BillingRefused, registered));
    }

    private static Msg LoginAck(uint jid, LoginRefusal refusal, ContentUser? user)
    {
        Msg reply = new Msg(GlobalOpcodes.UserLoginAck).WriteUInt32(jid);
        if (refusal != LoginRefusal.None)
            return reply.WriteByte(2).WriteByte((byte)refusal);
        return reply.WriteByte(1).WriteByte((byte)user!.AddressKind).WriteUInt16(user.PlayTime.EarlierSeconds);
    }

    /// <summary>
    /// 0x6202 (massive) {WORD count, JIDs}: the users logged out. Billing gets them one by one
    /// ({1, JID}) or in parts of up to 1000; the answer repeats the list.
    /// </summary>
    private void OnUsersLogout(MassiveMsg msg, uint relayId)
    {
        ushort count = msg.ReadUInt16();
        MassiveMsg reply = new(MassiveMode.Write) { Opcode = GlobalOpcodes.UserLogoutAck };
        reply.WriteUInt16(count);
        if (count == 1)
        {
            uint jid = msg.ReadUInt32();
            reply.WriteUInt32(jid);
            if (Users.Unregister(jid))
                Billing.UsersLoggedOut([jid], single: true);
        }
        else
        {
            // In parts of up to 1000 JIDs (one empty part for a count of 0, as the original).
            uint[] part = new uint[Math.Min((int)count, LogoutPartSize)];
            int left = count;
            do
            {
                int size = Math.Min(left, LogoutPartSize);
                for (int i = 0; i < size; i++)
                {
                    part[i] = msg.ReadUInt32();
                    reply.WriteUInt32(part[i]);
                    Users.Unregister(part[i]);
                }
                Billing.UsersLoggedOut(part.AsSpan(0, size), single: false);
                left -= size;
            } while (left != 0);
        }
        SendRelayReplyMassive(msg.SessionId, relayId, reply);
    }

    /// <summary>
    /// 0x620C (massive) {WORD shard, WORD count, users}: a shard registers its users again
    /// (after a GlobalManager restart); 0xA20C answers.
    /// </summary>
    private void OnShardUsers(MassiveMsg? msg, uint relayId)
    {
        if (msg is null)
            return;
        ushort shardId = msg.ReadUInt16();
        ushort count = msg.ReadUInt16();
        Log.Printf(Log.FatalToFileFlags, $"shard id({shardId}) count({count})");
        if (ServerArch.FindShard(shardId) is not { } shard)
        {
            // The original's text with its source path and line.
            Log.Fatal($"{UnknownShardText} D:\\WORK2005\\Source\\JMX_CommonServers\\GlobalManager\\GlobalManager.cpp(1597)");
        }
        else
        {
            byte[] mac = new byte[6];
            for (int i = 0; i < count; i++)
            {
                uint ip = msg.ReadUInt32();
                uint jid = msg.ReadUInt32();
                string account = GmUtil.ReadMassiveString(msg);
                ushort agentBodyId = msg.ReadUInt16();
                msg.Read(mac);
                ContentUser user = new()
                {
                    IP = ip,
                    JID = jid,
                    ID = account,
                    AgentBodyId = agentBodyId,
                    ShardId = shardId,
                    ContentId = shard.ContentId,
                    MAC = FormatMac(mac),
                };
                user.PlayTime.StartedAt = GmUtil.Now32();
                user.PlayTime.EarlierSeconds = msg.ReadUInt16();
                Users.Register(user, out _);
            }
            Billing.ShardUsersAdded();
            Log.Printf(Log.FatalToFileFlags, $"concurrent shard user {count} added : shard id {shard.Name}");
        }
        SendRelayReply(msg.SessionId, relayId, new Msg(GlobalOpcodes.ShardUsersAck));
    }

    /// <summary>0x2320 {JID}: the user's play time count restarts now.</summary>
    private void OnPlayTimeRestart(Msg msg)
    {
        if (Users.Find(msg.ReadUInt32()) is { } user)
            user.PlayTime.StartedAt = GmUtil.Now32();
    }

    /// <summary>
    /// 0x6111 {account, BYTE check}: a failed validation; 0xA111 {account, check, punished,
    /// DWORD tolerance, DWORD failures}. An unknown check is answered with zeros.
    /// </summary>
    private void OnValidationFailed(Msg msg, uint relayId)
    {
        string account = msg.ReadString();
        byte check = msg.ReadByte();
        ValidationFailureResult result = ValidationFailureTracker.IsKnown(check)
            ? Validation.RecordFailure(account, (ValidationCheck)check)
            : default;
        Msg reply = new Msg(GlobalOpcodes.ValidationFailedAck).WriteString(account).WriteByte(check)
            .WriteByte(result.Punished ? (byte)1 : (byte)0).WriteUInt32(result.Tolerance).WriteUInt32(result.Failures);
        SendRelayReply(msg.SessionId, relayId, reply);
    }

    /// <summary>0x6112 {account}: the account passed; its failures are forgotten.</summary>
    private void OnValidationPassed(Msg msg, uint relayId)
    {
        string account = msg.ReadString();
        Validation.Forget(account);
        SendRelayReply(msg.SessionId, relayId, new Msg(GlobalOpcodes.ValidationPassedAck).WriteString(account));
    }

    private static string FormatMac(ReadOnlySpan<byte> mac) =>
        $"{mac[0]:X2}-{mac[1]:X2}-{mac[2]:X2}-{mac[3]:X2}-{mac[4]:X2}-{mac[5]:X2}";
}
