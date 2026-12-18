using OpenVSRO.BSNet;
using OpenVSRO.ServerFramework;
using OpenVSRO.SMC.Core;

namespace OpenVSRO.SMC.Plugins;

// SR_Notice (SMPlugins\SR_Notice.dll): sends a notice to the game. The text goes to the shard
// manager of one shard, or of every shard, which passes it to its game servers as a notice chat
// message: 0x7203 {WORD manager body, WORD 0x4004, string notice}; the answer 0x8004 {BYTE
// result, WORD shard, string notice if 1} comes back unwrapped from 0xB203.
public sealed class SRNotice : PluginPage
{
    public const ushort MsgNoticeReq = 0x4004;
    public const ushort MsgNoticeAck = 0x8004;
    public const int TextMax = 200;

    private readonly ComboBox _shard;
    private readonly TextBox _notice;

    public override string Name => "SR_Notice";

    public SRNotice(SmcContext context) : base(context)
    {
        RegisterHandler(MsgNoticeAck, OnNoticeAck);
        // IDD_SR_NOTICE (471 x 260)
        D.Label(this, "Shard", 7, 8, 20, 8);
        _notice = D.Edit(this, 7, 21, 457, 14);
        D.Button(this, "Send", 7, 37, 50, 14, (_, _) => OnSend());
        _shard = D.Combo(this, 30, 7, 89, 159);
        foreach (CertShard shard in Arch.Shards)
            AddComboItem(_shard, shard.Name, shard);
        AddComboItem(_shard, "All", "All");
    }

    // 0x7203 {WORD shard manager body, WORD 0x4004, notice} when the shard manager is running.
    private void SendNotice(CertShard shard, string notice)
    {
        ServerBody? manager = Arch.FindServerBody(shard.ManagerId);
        if (manager == null)
        {
            Warning("invalid shard (there is no startup server)");
            return;
        }
        if (manager.State != SmcArchitecture.BodyStateRunning)
        {
            Warning("shard startup server is not ^2operating");
            return;
        }
        Msg msg = new(SmcNet.MsgRelayToBody);
        msg.WriteUInt16(shard.ManagerId);
        msg.WriteUInt16(MsgNoticeReq);
        msg.WriteString(notice);
        Net.SendMsg(msg);
    }

    // The notice to the chosen shard, or to every shard for "All".
    private void OnSend()
    {
        string notice = _notice.Text;
        object? shard = SelectedData(_shard);
        if (notice.Length == 0)
        {
            Warning("please type notice text");
            return;
        }
        if (shard == null)
        {
            Warning("please select shard");
            return;
        }
        if (Ansi.Encoding.GetByteCount(notice) > TextMax)
        {
            Warning("notice is too long : 200 byte limit");
            return;
        }
        _notice.Text = string.Empty;
        if (shard is CertShard one)
        {
            SendNotice(one, notice);
            return;
        }
        foreach (CertShard each in Arch.Shards)
            SendNotice(each, notice);
    }

    // {BYTE result, WORD shard, string notice if the result is 1}.
    private void OnNoticeAck(Msg msg)
    {
        byte byResult = msg.ReadByte();
        ushort wShardId = msg.ReadUInt16();
        string shardName = Arch.FindShard(wShardId)?.Name ?? string.Empty;
        if (byResult == 1)
            Notify($"successfully sent notice [{shardName}] : {msg.ReadString()}");
        else
            Notify($"failed to send notice [{shardName}]");
    }
}
