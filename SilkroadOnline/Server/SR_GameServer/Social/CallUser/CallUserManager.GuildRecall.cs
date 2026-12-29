using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Social.Parties;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Social.CallUser;

// CGObjPC::RequestGuildRecall (Party.cpp:1693, sub_5B9E00): the guild recall of the guild recall item
// (CGItemExpendable::UseGuildItem, TypeID4 3).
public sealed partial class CallUserManager
{
    /// <summary>The 0x7C00 transaction value of the guild recall (Transaction_NewMsg7C00 (JID, 0x7030)).</summary>
    public const ushort GuildRecallReq = 0x7030;

    /// <summary>The item whose Params[1] (milliseconds) is the guild recall time.</summary>
    public const string GuildRecallItemCodeName = "ITEM_ETC_GUILD_RECALL";

    /// <summary>
    /// CGObjPC::RequestGuildRecall (sub_5B9E00): 0x7C00 {JID, 0x7030} {the player's world and layer
    /// (4 bytes), the region (2), the position (12), the seconds of ITEM_ETC_GUILD_RECALL
    /// (Params[1] / 1000)} to the shard manager. False (asserted) without the item reference.
    /// </summary>
    public bool RequestGuildRecall(PlayerCharacter pc)
    {
        Msg msg = PartyManager.NewMsg7C00(pc.JID, GuildRecallReq);
        msg.WriteUInt32(pc.WorldID | (uint)pc.LayerID << 16);
        msg.WriteUInt16(pc.Place.Region.Value);
        msg.WriteSingle(pc.Place.Position.X).WriteSingle(pc.Place.Position.Y).WriteSingle(pc.Place.Position.Z);
        if (game.Services.RefData.FindRefObjByCodeName(GuildRecallItemCodeName) is not RefObjItem refItem)
        {
            Diagnostics.AssertFail("CGObjPC::RequestGuildRecall: " + GuildRecallItemCodeName);
            return false;
        }
        msg.WriteUInt32(unchecked((uint)(refItem.Params[1].Param / 1000)));
        game.ShardManagerSender(msg);
        return true;
    }
}
