using JmxVsro.BSNet;
using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Util;

namespace JmxVsro.GameServer.Objects;

/// <summary>
/// The silk of the player (GObjPC_Shard.cpp: the three amounts m_adw2188, +0x2188) and the parts
/// of the purchase answer that pay with it (CGObjPC::ApplyUpdatePrice, the rent infos of the
/// bought items).
/// </summary>
/// <remarks>
/// The amounts come from the billing server when the player enters (<see cref="SilkSelectJob"/>)
/// and from the shard manager's 0xAA00 (<see cref="OnShardSilkUpdate"/>, through the 0xB808 relay
/// of CGame::OnShardMsg); until the first answer the player has 0 of each, as the original's
/// constructor sets them.
/// </remarks>
public sealed partial class PlayerCharacter
{
    /// <summary>The silk amounts (0x3153 {DWORD silk, DWORD gift silk, DWORD point silk}).</summary>
    public const ushort MsgSilk = 0x3153;
    /// <summary>The silk update notice (0x3154 {BYTE reason, BYTE type, DWORD offset}).</summary>
    public const ushort MsgSilkUpdate = 0x3154;

    // m_adw2188: [0] silk, [1] gift silk, [2] point silk.
    private readonly uint[] _silk = new uint[3];

    /// <summary>m_adw2188[n]: 0 silk, 1 gift silk, 2 point silk.</summary>
    public uint GetSilk(int nType) => _silk[nType];

    /// <summary>
    /// CGObjPC::SetSilk (sub_4F0940): the three amounts (a negative one as 0); with
    /// <paramref name="nSend"/> 1 the player gets 0x3153 with them.
    /// </summary>
    public void SetSilk(int nSilk0, int nSilk1, int nSilk2, int nSend)
    {
        _silk[0] = unchecked((uint)Math.Max(nSilk0, 0));
        _silk[1] = unchecked((uint)Math.Max(nSilk1, 0));
        _silk[2] = unchecked((uint)Math.Max(nSilk2, 0));
        if (nSend != 1)
            return;
        if (AllocClientMsg(MsgSilk) is not { } msg)
            return;
        msg.WriteUInt32(_silk[0]).WriteUInt32(_silk[1]).WriteUInt32(_silk[2]);
        SendClientMsg(msg);
    }

    /// <summary>
    /// CGObjPC::OnShardMsgAA00 (sub_4F0750): {DWORD remain, DWORD offset, BYTE type, BYTE reason}:
    /// the remaining silk of one of the three types after an update for one of six reasons; 0x3154
    /// {reason, type, offset} to the player, then the amounts (SetSilk, sent). An unknown type or
    /// reason is asserted and logged.
    /// </summary>
    public void OnShardSilkUpdate(Msg msg)
    {
        uint dwRemain = msg.ReadUInt32();
        uint dwOffset = msg.ReadUInt32();
        byte byType = msg.ReadByte();
        byte byReason = msg.ReadByte();
        if (byType > 2)
        {
            Diagnostics.AssertFail("CGObjPC::OnShardMsgAA00: type");
            Diagnostics.Log(LogFlags.FatalToFile,
                $"Silk is updated by unknown cashtype!! [type: {byType}, offset: {unchecked((int)dwOffset)}, remain: {unchecked((int)dwRemain)}]");
            return;
        }
        if (byReason > 5)
        {
            Diagnostics.AssertFail("CGObjPC::OnShardMsgAA00: reason");
            Diagnostics.Log(LogFlags.FatalToFile,
                $"Silk is updated by unknown reason!! [reason: {byReason}, type: {byType}, offset: {unchecked((int)dwOffset)}, remain: {unchecked((int)dwRemain)}]");
            return;
        }
        if (AllocClientMsg(MsgSilkUpdate) is { } notice)
        {
            notice.WriteByte(byReason).WriteByte(byType).WriteUInt32(dwOffset);
            SendClientMsg(notice);
        }
        _silk[byType] = dwRemain;
        SetSilk(unchecked((int)_silk[0]), unchecked((int)_silk[1]), unchecked((int)_silk[2]), 1);
    }

    /// <summary>
    /// CGObjPC::ApplyUpdatePrice (GObjPC.cpp:6648): a purchase paid with silk (currencies 1, 2 or
    /// 4) sets the amounts the database returned (SetSilk, sent); guild points go to the guild
    /// manager and honor points to the training camp.
    /// </summary>
    /// <remarks>
    /// The guild points go to the shard manager (SendGatheredSPChange reason 6 with the update's
    /// guild ID, the JID and the negative price; GObjPC.cpp:6682), which needs the game. The camp's honor points change on the
    /// member record and go to the shard manager (0x7C81 kind 3).
    /// </remarks>
    public void ApplyUpdatePrice(StorageUpdate update, Game? game = null)
    {
        uint dwMask = unchecked((uint)update.CostMask);
        if ((dwMask & (2 | 4 | 0x10)) != 0)
        {
            if (update.Costs[1] >= 0x7FFFFFFF || update.Costs[2] >= 0x7FFFFFFF || update.Costs[4] >= 0x7FFFFFFF)
                Diagnostics.AssertFail("CGObjPC::ApplyUpdatePrice: silk");
            SetSilk(unchecked((int)update.Costs[1]), unchecked((int)update.Costs[2]), unchecked((int)update.Costs[4]), 1);
        }
        if ((dwMask & 8) != 0)
        {
            if (update.Costs[3] >= 0x7FFFFFFF)
                Diagnostics.AssertFail("CGObjPC::ApplyUpdatePrice: guild points");
            if (game == null)
                Diagnostics.AssertFail("CGObjPC::ApplyUpdatePrice: no guild manager");
            else
                game.Guilds.SendGatheredSPChange(6, update.GuildID, JID, -(int)update.Costs[3]);
            return;
        }
        if ((dwMask & 0x20) == 0)
            return;
        if (update.Costs[5] >= 0x7FFFFFFF)
            Diagnostics.AssertFail("CGObjPC::ApplyUpdatePrice: honor points");
        if (TrainingCamp is { } camp && camp.FindMember(CharID) is { } member)
        {
            int nHonor = Social.TrainingCamps.TrainingCampMembers.AddHonorPoint(member, -(int)update.Costs[5]);
            Social.TrainingCamps.TrainingCamp.SendMemberChanged(camp.Manager.Game, camp, CharID, 3, unchecked((uint)nHonor));
        }
    }

    /// <summary>
    /// The purchase part of CGObjPC::SendStorageUpdate for the operations 8, 0x13, 0x18 and 0x2B:
    /// the price (ApplyUpdatePrice, before the answer goes out), then for each bought slot the rent
    /// info of its item (mode 1), a DWORD 0 for an empty slot.
    /// </summary>
    /// <remarks>
    /// The quest event of a bought item of class 0x0C (operations 8 / 0x2B, RaiseEvent2 0x27) is
    /// raised by <see cref="SendStorageUpdate"/>, which also lets the tokens of operation 0x2B go
    /// (<see cref="ReleaseTokens"/>) first.
    /// </remarks>
    internal void WritePurchaseAnswer(Msg msg, StorageUpdate update, ItemStorage storage, Game? game = null)
    {
        ApplyUpdatePrice(update, game);
        ByteStream stream = new(16 * 1024);
        int nSlots = unchecked((byte)update.BoughtSlots.Count);
        for (int i = 0; i < nSlots; ++i)
        {
            InventoryItem? item = storage[update.BoughtSlots[i]];
            if (item != null)
                item.Record.WriteRentItemInfo(stream, 1);
            else
                stream.WriteDword(0);
        }
        msg.WriteBytes(stream.Data);
    }
}
