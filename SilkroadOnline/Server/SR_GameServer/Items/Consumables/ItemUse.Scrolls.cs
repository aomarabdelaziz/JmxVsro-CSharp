using JmxVsro.GameServer.Commands;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.TimedJobs;
using JmxVsro.GameServer.Protocol;
using JmxVsro.GameServer.Util;
using JmxVsro.GameServer.World;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Items.Consumables;

// The scrolls (CGItemExpendable::UseSummonOrScroll, TypeID3 3) and the other items of TypeID3 13
// (UseMiscItem), with the helpers the used item limits share (UseReturnScroll,
// UseResurrectScroll, UseResurrection).
public static partial class ItemUse
{
    /// <summary>The kind byte of the shard-wide chat of a TypeID4 5 scroll (the 0x7025 relay, kind 6).</summary>
    public const byte ScrollChatKind = 6;
    /// <summary>The quest block of the return and resurrection scrolls (QB_IsBlocked (0x20000)): 6239.</summary>
    public const uint QuestBlockScroll = 0x20000;

    /// <summary>
    /// CGItemExpendable::UseSummonOrScroll (vf307, 0x49B9F0): the owner must be in the world for its
    /// client (0x186B); then by TypeID4: 1 the resurrection / thief den scroll, 2 the summon scrolls,
    /// 3 the return scroll, 4 the static avatar, 5 the shard-wide chat, 6 .. 9 and 11 the siege
    /// items, 10 a timed job. Another TypeID4 keeps <paramref name="wResult"/>.
    /// </summary>
    /// <remarks>
    /// 2 is <see cref="UseSummonScroll"/>; 6 .. 9 and 11 are the siege scrolls (ItemUse.SiegeItems.cs).
    /// </remarks>
    private static ushort UseSummonOrScroll(Game game, PlayerCharacter player, InventoryItem item, Msg msg, ushort wResult)
    {
        if (player.WorldState != PlayerWorldState.InWorld)
            return UseItemResult.NotInWorld;
        RefObjItem refItem = item.RefItem!;
        switch (item.TypeID >> 11)
        {
            case 1:
                return UseResurrectScroll(game, player, refItem.Params[0].Param, refItem.Params[1].Param,
                                          refItem.Params[2].Desc, refItem.Params[3].Desc);
            case 2:
                return UseSummonScroll(game, player, item);
            case 3:
                return UseReturnScroll(game, player, msg, refItem.Params[0].Param, refItem.Params[1].Param);
            case 4:
                return SetStaticAvatarParam(game, player, unchecked((uint)refItem.ID)) ? UseItemResult.Ok : UseItemResult.Failed;
            case 5:
                return UseChatScroll(game, player, msg);
            case 6:
            case 7:
                return SummonSiegeGuard(game, player, item, msg, item.TypeID >> 11);
            case 8:
                return UseFortressStructItem(game, player, item, msg);
            case 9:
                return SummonSiegeObject(game, player, item, msg);
            case 11:
                return SummonSiegeMonster(game, player, item);
            case 10:
                return UseTimedJobItem(game, player, item);
            default:
                return wResult;
        }
    }

    /// <summary>
    /// CGItemExpendable::UseTimedJobItem (TypeID4 10 of UseSummonOrScroll): Params[0] seconds,
    /// Params[1] the char param code (the JobID of the record's Data1), Params[2] the value. A
    /// running job of the code answers 6292; else the char param timed job (category 10, the
    /// item's RefObjID, now + the seconds, the code, the value, the item's serial): 1, or 2 when it
    /// fails.
    /// </summary>
    private static ushort UseTimedJobItem(Game game, PlayerCharacter player, InventoryItem item)
    {
        RefObjItem refItem = item.RefItem!;
        int nSeconds = refItem.Params[0].Param;
        int nJobID = refItem.Params[1].Param;
        int nValue = refItem.Params[2].Param;
        int nEnd = unchecked((int)game.UnixNow() + nSeconds);
        if (player.TimedJobMgr.HasCharParamJob(nJobID))
            return 6292;
        return player.TimedJobMgr.AddJob(game, TimedJobCategory.CharParam, refItem.ID, nEnd, nJobID, nValue, 0, 0, 0,
                                         item.Record.Serial64, 0) ? UseItemResult.Ok : UseItemResult.Failed;
    }

    /// <summary>
    /// TypeID4 5 of UseSummonOrScroll: a player whose chat the command source blocks gets 0x3405
    /// (NotifyIfBlocked(0)), the rest of the request is skipped and the result is 2; otherwise the
    /// text (ReadChatText) goes to the shard manager as 0x7808 {0x7025, 6, the name, the text}.
    /// </summary>
    private static ushort UseChatScroll(Game game, PlayerCharacter player, Msg msg)
    {
        if (player.NotifyIfBlocked(0))
        {
            msg.SkipRemaining();
            return UseItemResult.Failed;
        }
        string text = ChatCommands.ReadChatText(msg);
        Msg relay = new(GameOpcodes.ShardRelay);
        relay.WriteUInt16(GameOpcodes.ChatReq).WriteByte(ScrollChatKind).WriteString(player.Name).WriteString(text);
        game.ShardManagerSender(relay);
        return UseItemResult.Ok;
    }

    /// <summary>
    /// CGItemExpendable::UseReturnScroll (sub_4A00C0): refused outside a world one can return to
    /// (6389), in a world without scrolls (6266), during a teleport (6237), with PK state 2 (6261).
    /// The request's kind byte: 2 / 3 the return points A / B (6277 / 6278 without one), 7 an optional
    /// teleport (its DWORD ID follows; an unknown one or one without a region asserts, 2; a level
    /// out of its range 6397); another kind 2. The target world must be one of this server (2) the
    /// player may enter (its error); in a siege world the player needs job state 4 (6377). Then the
    /// player stops, the teleport state becomes 2 (Params[1] 0) or 1 with a job of value 3 after
    /// Params[0] seconds to the target, and the character log gets operation 11 {4, kind}.
    /// </summary>
    /// <remarks>
    /// The target world's CanEnter (vf21) answers its error; in a siege world a running siege
    /// answers 6386. The quest block 0x20000 (CGObj::QB_IsBlocked) answers 6239, a cart (IHaveCart)
    /// 6238.
    /// </remarks>
    public static ushort UseReturnScroll(Game game, PlayerCharacter player, Msg msg, int nParam0, int nParam1)
    {
        GameWorldManager worlds = game.Worlds;
        if (!worlds.CanReturnTo(player.WorldID))
            return 6389;
        if (game.IsNoScrollWorld(player.WorldID))
            return 6266;
        if (player.IsQuestBlocked(QuestBlockScroll))
            return 6239;
        if (player.TeleportState != 0)
            return 6237;
        if (player.PKState == 2)
            return 6261;
        if (player.CosMgr.HasCart)
            return 6238;

        object? record = null;
        byte byKind = msg.ReadByte();
        ushort wWorldID;
        switch (byKind)
        {
            case TeleportTargetKind.ReturnA:
                if (!player.GetReturnPointA(out _, out _, out wWorldID))
                    return 6277;
                break;
            case TeleportTargetKind.ReturnB:
                if (!player.GetReturnPointB(out _, out _, out wWorldID))
                    return 6278;
                break;
            case TeleportTargetKind.Record2C:
            {
                uint dwTeleportID = msg.ReadUInt32();
                if (!game.Services.RefData.OptionalTeleports.TryGetValue(dwTeleportID, out RefOptionalTeleport? teleport)
                    || (teleport.Region?.RegionID ?? 0) == 0)
                {
                    Diagnostics.AssertFail("CGItemExpendable::UseReturnScroll: optional teleport " + dwTeleportID);
                    return UseItemResult.Failed;
                }
                if (!teleport.IsLevelInRange(player.Record.CurLevel))
                    return 6397;
                wWorldID = teleport.WorldID;
                record = teleport;
                break;
            }
            default:
                return UseItemResult.Failed;
        }

        if (worlds.FindWorld(wWorldID) is not { } world)
            return UseItemResult.Failed;
        if (!world.CanEnter(game, player, out ushort wEnterError))
            return wEnterError;
        if (game.IsSiegeWorld(wWorldID))
        {
            if (player.JobState != 4)
                return 6377;
            if (game.Siege.IsSiegeRunning)
                return 6386;
        }

        player.StopMove(player.PrepareWorldEntry(), true);
        player.SetTeleportState(new TeleportTarget(byKind, record), (byte)(nParam1 == 0 ? 2 : 1), 3, unchecked((uint)nParam0));
        game.Services.Log.LogChar(null, player, 11, 4, byKind);
        return UseItemResult.Ok;
    }

    /// <summary>
    /// CGItemExpendable::UseResurrectScroll (sub_4A0380): refused during a teleport (6237), with PK
    /// state 2 (6261), in a siege world while the siege runs (6379), in a world without scrolls (6266); Params[2] must be "RESURRECT" or
    /// "THIEFDEN" (any case; else 2). The thief den needs job state 2 (6250) and the teleport of
    /// the object Params[3] names (2 without), logged as operation 11 {2, 0}; the resurrection goes
    /// to town, logged as {1, 0}. The saved place becomes the teleport point, the player stops and
    /// the teleport state becomes 2 (Params[1] 0) or 1 with a job of value 3 after Params[0] seconds.
    /// </summary>
    /// <remarks>
    /// The quest block 0x20000 answers 6239. The job to town ends in the teleport state's town
    /// return (PlayerCharacter.Teleport.cs).
    /// </remarks>
    public static ushort UseResurrectScroll(Game game, PlayerCharacter player, int nParam0, int nParam1, string desc2, string desc3)
    {
        if (player.IsQuestBlocked(QuestBlockScroll))
            return 6239;
        if (player.TeleportState != 0)
            return 6237;
        if (player.PKState == 2)
            return 6261;
        if (game.Siege.IsSiegeRunning && game.IsSiegeWorld(player.WorldID))
            return 6379;
        if (game.IsNoScrollWorld(player.WorldID))
            return 6266;

        byte byState = (byte)(nParam1 == 0 ? 2 : 1);
        bool bThiefDen = string.Equals(desc2, "THIEFDEN", StringComparison.OrdinalIgnoreCase);
        if (!bThiefDen && !string.Equals(desc2, "RESURRECT", StringComparison.OrdinalIgnoreCase))
            return UseItemResult.Failed;

        TeleportTarget target;
        if (bThiefDen)
        {
            if (player.JobState != 2)
                return 6250;
            if (game.Services.RefData.FindRefObjByCodeName(desc3) is not { Teleport: { } teleport })
                return UseItemResult.Failed;
            target = new TeleportTarget(TeleportTargetKind.Record48, teleport);
            game.Services.Log.LogChar(null, player, 11, 2, 0);
        }
        else
        {
            target = new TeleportTarget(TeleportTargetKind.Town, null);
            game.Services.Log.LogChar(null, player, 11, 1, 0);
        }
        player.SaveCurPosAsLastTelPosition(game.Worlds);
        player.StopMove(player.PrepareWorldEntry(), true);
        player.SetTeleportState(target, byState, 3, unchecked((uint)nParam0));
        return UseItemResult.Ok;
    }

    /// <summary>
    /// CGItemExpendable::UseMiscItem (vf309, 0x49C2B0): the result starts as 2 and one item is used;
    /// the owner must be in the world for its client (0x186B). By TypeID4: 1 .. 3 a skill, 4 / 5 the
    /// premium services, 6 the resurrection (6279 for a player who is not dead), 7 the repair of the
    /// inventory, 8 the mutation of an armour, 9 the character model, 10 / 11 refused (2), 13 asserted
    /// (2), 14 / 15 the data streams, 16 the period of a 3-1-14 item, 17 the inventory expansion, 19
    /// the open market ticket; any other TypeID4 asserts (2).
    /// </summary>
    /// <remarks>
    /// 17 is <see cref="UseInventoryExpansion"/>; 14 / 15 are in ItemUse.DataStreams.cs.
    /// </remarks>
    private static ushort UseMiscItem(Game game, PlayerCharacter player, InventoryItem item, Msg msg, ref int nUsed)
    {
        const ushort wResult = UseItemResult.Failed;
        nUsed = 1;
        if (player.WorldState != PlayerWorldState.InWorld)
            return UseItemResult.NotInWorld;
        switch (item.TypeID >> 11)
        {
            case 1:
            case 2:
            case 3:
                return UseSkillItem(game, player, item);
            case 4:
                // The premium ticket (category 3): one at a time, and only at the drop rate 1.0.
                if (player.TimedJobMgr.HasJobOfCategory(TimedJobCategory.Premium) || 1.0f != player.DropRate)
                    return UseItemResult.ServiceRunning;
                return player.TimedJobMgr.AddJob(game, TimedJobCategory.Premium, item.RefItem!.ID, item.RefItem.Params[0].Param,
                                                 0, 0, 0, 0, 0, item.Record.Serial64, 0) ? UseItemResult.Ok : wResult;
            case 5:
                if (player.TimedJobMgr.HasJobOfCategory(TimedJobCategory.Premium9))
                    return UseItemResult.ServiceRunning;
                return player.TimedJobMgr.AddJob(game, TimedJobCategory.Premium9, item.RefItem!.ID, item.RefItem.Params[0].Param,
                                                 0, 0, 0, 0, 0, item.Record.Serial64, 0) ? UseItemResult.Ok : wResult;
            case 19:
                return UseOpenMarketTicket(game, player, item);
            case 6:
            {
                RefObjItem? refItem = item.RefItem;
                uint dwRecoverRate = refItem != null ? unchecked((uint)refItem.Params[1].Param) : 0;
                uint dwAmount = refItem != null ? unchecked((uint)refItem.Params[0].Param) : 0;
                uint dwExpRate = refItem != null ? unchecked((uint)refItem.Params[2].Param) : 0;
                return UseResurrection(game, player, dwAmount, dwExpRate, dwRecoverRate);
            }
            case 7:
                return UseRepairItem(game, player);
            case 8:
                return UseMutationItem(game, player, item, msg);
            case 9:
            {
                uint dwRefObjID = msg.ReadUInt32();
                byte byScale = msg.ReadByte();
                return player.UpdateCharModel(game, dwRefObjID, byScale);
            }
            case 10:
            case 11:
                return wResult;
            case 13:
                Diagnostics.AssertFail("CGItemExpendable::UseMiscItem: TID4 13");
                return wResult;
            case 14:
                return UseDataStreams(game, player, item, null, ref nUsed);
            case 15:
                return UseDataStreamsOnCos(game, player, item, msg, ref nUsed);
            case 16:
                return ExtendAvatarPeriod(game, player, item, msg);
            case 17:
                return UseInventoryExpansion(game, player, item);
            default:
                Diagnostics.AssertFail("CGItemExpendable::UseMiscItem: TID4 " + (item.TypeID >> 11));
                return wResult;
        }
    }

    /// <summary>
    /// TypeID4 17 of UseMiscItem (GItemExpendable.cpp:2070): Params[0] slots (a BYTE) of the
    /// inventory (Params[1] 0) or the chest (Params[1] 1, kind 3); another Params[1] answers 3.
    /// <see cref="PlayerCharacter.ExpandInventory"/> gives the result.
    /// </summary>
    private static ushort UseInventoryExpansion(Game game, PlayerCharacter player, InventoryItem item)
    {
        RefObjItem? refItem = item.RefItem;
        if (refItem == null)
        {
            Diagnostics.AssertFail("CGItemExpendable::UseMiscItem: TID4 17 without a reference");
            return UseItemResult.Failed;
        }
        byte byCount = (byte)refItem.Params[0].Param;
        int nKind;
        if (refItem.Params[1].Param == 0)
            nKind = 0;
        else if (refItem.Params[1].Param == 1)
            nKind = 3;
        else
            return 3;
        return player.ExpandInventory(game, byCount, nKind);
    }

    /// <summary>
    /// TypeID4 19 of UseMiscItem (the open market ticket, category 11): a ticket of another
    /// service answers 0x1894. A running ticket gets Params[0] seconds more and 0x3531 {JobID,
    /// seconds left}; else a new ticket (the item's RefObjID, now + Params[0], Params[1] .. [3],
    /// the item's serial, the player's JID; 2 when it fails). Then item log 0xAA with the ticket's
    /// record. 1.
    /// </summary>
    private static ushort UseOpenMarketTicket(Game game, PlayerCharacter player, InventoryItem item)
    {
        if (item.RefItem is not { } refItem)
            return UseItemResult.Failed;
        int nID = refItem.ID;
        TimedJobManager mgr = player.TimedJobMgr;
        if (mgr.HasOtherOpenMarketTicket(nID))
            return UseItemResult.ServiceRunning;
        int nSeconds = refItem.Params[0].Param;
        int nParam2 = refItem.Params[2].Param;
        int nParam3 = refItem.Params[3].Param;
        int nParam1 = refItem.Params[1].Param;
        TimedJob? entry = mgr.FindByCategory(TimedJobCategory.OpenMarketTicket);
        if (entry != null)
        {
            if (entry.Record is not { } service)
                return UseItemResult.Failed;
            service.TimeToKeep = unchecked(service.TimeToKeep + nSeconds);
            if (player.AllocClientMsg(0x3531) is { } msg)
            {
                int nLeft = TimedJob.GetRemainSeconds(service.TimeToKeep, unchecked((int)game.UnixNow()));
                msg.WriteInt32(service.JobID).WriteInt32(nLeft);
                player.SendClientMsg(msg);
            }
        }
        else
        {
            int nEnd = unchecked((int)game.UnixNow() + nSeconds);
            if (!mgr.AddJob(game, TimedJobCategory.OpenMarketTicket, nID, nEnd, nParam1, nParam2, nParam3, 0, 0,
                            item.Record.Serial64, unchecked((int)player.JID)))
                return UseItemResult.Failed;
            entry = mgr.FindByCategory(TimedJobCategory.OpenMarketTicket);
        }
        game.Services.Log.LogItem(player, null, 0xAA, 0xFF, 0xFF, 0, 0, item, entry?.Record, 0);
        return UseItemResult.Ok;
    }
}
