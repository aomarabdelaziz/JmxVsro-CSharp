using OpenVSRO.ShardManager.Protocol;

namespace OpenVSRO.ShardManager.Guilds;

// The siege authorities (GuildSiegeAuthority.cpp).
public sealed partial class GuildManager
{
    /// <summary>
    /// Subtype 46, CGuildManager::OnSetSiegeAuthority (0x43afc0): {request, guild, CharID, BYTE
    /// authority}: the answer {1} goes before 0x38F5 subtype 46; otherwise {2, WORD error}.
    /// </summary>
    private void OnSetSiegeAuthority(Msg msg)
    {
        uint dwSessionID = msg.SessionId;
        uint dwRequestID = msg.ReadUInt32();
        uint dwGuildID = msg.ReadUInt32();
        uint dwCharID = msg.ReadUInt32();
        byte byAuthority = msg.ReadByte();
        ushort wResult;
        Guild? guild = FindGuildT(dwGuildID);
        if (guild == null)
        {
            wResult = GuildResults.GuildNotFound;
        }
        else
        {
            wResult = guild.SetMemberSiegeAuthority(dwCharID, byAuthority);
            if (wResult == GuildResults.Ok)
            {
                SendAck(dwSessionID, GuildMessages.Ack(dwRequestID).WriteByte(1));
                SendSiegeAuthorityResult(dwGuildID, dwCharID, byAuthority);
                return;
            }
        }
        SendAck(dwSessionID, GuildMessages.Ack(dwRequestID).WriteByte(2).WriteUInt16(wResult));
    }

    /// <summary>CGuildManager::SendSiegeAuthorityResult (0x43dc70): 0x38F5 subtype 46.</summary>
    public void SendSiegeAuthorityResult(uint dwGuildID, uint dwCharID, byte byAuthority) =>
        Broadcast(GuildMessages.SiegeAuthority(dwGuildID, dwCharID, byAuthority));

    /// <summary>CGuildManager::SendSiegeAuthorityReset (0x43dd00): 0x38F5 subtype 47.</summary>
    public void SendSiegeAuthorityReset(uint dwGuildID) => Broadcast(GuildMessages.SiegeAuthorityReset(dwGuildID));

    /// <summary>
    /// CGuildManager::ResetSiegeAuthority (0x43c5a0, CSiegeFortressMgr::OnMsg_385F): the guild that
    /// took a fortress loses the authorities (<see cref="Guild.ResetSiegeAuthority"/>) and the game
    /// servers learn it (subtype 47). Guild 0 does nothing; an unknown guild asserts.
    /// </summary>
    public void ResetSiegeAuthority(uint dwGuildID)
    {
        if (dwGuildID == 0)
            return;
        Guild? guild = FindGuildT(dwGuildID);
        if (guild == null)
        {
            Diagnostics.AssertFail("CGuildManager::ResetSiegeAuthority: no guild");
            return;
        }
        if (guild.ResetSiegeAuthority())
            SendSiegeAuthorityReset(dwGuildID);
    }
}
