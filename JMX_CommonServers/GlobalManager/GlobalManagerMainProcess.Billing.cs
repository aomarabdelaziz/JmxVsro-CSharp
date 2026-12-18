using OpenVSRO.BSNet;
using OpenVSRO.GlobalManager.Billing;

namespace OpenVSRO.GlobalManager;

// Billing requests of the AgentServers.
public sealed partial class GlobalManagerMainProcess
{
    /// <summary>
    /// 0x6900 {JID}: the billing information of a user. 0xA900 {JID, 1 or 2} now, or the billing
    /// server's answer later.
    /// </summary>
    private void OnBillingInfoRequest(Msg msg, uint relayId)
    {
        uint jid = msg.ReadUInt32();
        if (Users.Find(jid) is { } user)
        {
            user.RequestSessionId = msg.SessionId;
            user.RequestRelayId = relayId;
        }
        BillingDecision decision = Billing.RequestUserInfo(jid);
        if (decision == BillingDecision.Pending)
            return;
        Msg reply = new Msg(GlobalOpcodes.BillingInfoAck).WriteUInt32(jid)
            .WriteByte(decision == BillingDecision.Accepted ? (byte)1 : (byte)2);
        SendRelayReply(msg.SessionId, relayId, reply);
    }

    /// <summary>0x6904 {DWORD, DWORD, DWORD}: forwarded to billing; 0xA904 {1}, or {2} when refused.</summary>
    private void OnBillingEvent(Msg msg, uint relayId)
    {
        BillingDecision decision = Billing.ForwardUserEvent(msg.ReadUInt32(), msg.ReadUInt32(), msg.ReadUInt32());
        Msg reply = new Msg(GlobalOpcodes.BillingEventAck).WriteByte(decision != BillingDecision.Rejected ? (byte)1 : (byte)2);
        SendRelayReply(msg.SessionId, relayId, reply);
    }

    /// <summary>0xA905 {BYTE result, JID}: result 2 logs the user out.</summary>
    private void OnBillingEnded(Msg msg)
    {
        if (msg.ReadByte() == 2)
            Users.Unregister(msg.ReadUInt32());
    }
}
