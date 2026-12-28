using JmxVsro.BSNet;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Cos;
using JmxVsro.GameServer.Social.Guilds;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Items.Consumables;

// The guild items (CGItemExpendable::UseGuildItem, GItemExpendable.cpp:903): TypeID3 12, TypeID4 1 the
// mercenaries, 2 the guild / alliance crests, 3 the guild recall.
public static partial class ItemUse
{
    /// <summary>The size of the crest of a crest item (GuildCrestData, 0x4A1B20: 0x100 bytes).</summary>
    public const int GuildCrestSize = 0x100;

    /// <summary>The region of the guild recall that refuses it (0x18C7).</summary>
    public const ushort GuildRecallRefusedRegion = 0x60B6;

    /// <summary>
    /// CGItemExpendable::UseGuildItem (GItemExpendable.cpp:903). TypeID4 1 (a mercenary): the quest
    /// block 0x10000 (0x185F), a teleport (0x1869), motion 4 (5), the state byte 0x13 (2: 0x18AD,
    /// else 0x189D), a free battle team (0x18C8); the code name of Params[0] (none, "xxx" or unknown:
    /// 5), motion 0x11 / 0x0F, casting or the protection wall (5); the object must be a COS (1-1-2-3,
    /// asserted), CanSummonCOS, TypeID4 5 (else asserted, 2), the mercenary penalty (timed job 2 / 4:
    /// 0x18BF), the country of the player's reference (0x18D2); the mercenary of the code name at
    /// the player's level (m_hashMercenary; none: 0x1811 and "Trying to summon unknown mernacery
    /// codename[%s] level[%d]") is added by a COS job with this item (1, or 0x1811). TypeID4 2 (a
    /// crest): Params[0] 1 guild / 2 alliance, Params[1] 1 register (the 0x100 crest bytes of the
    /// message) / 2 unregister (else 5); the answer of CGuildManager as the item's error
    /// (ToItemResult). TypeID4 3 (the guild recall): 2 unless no guild (0x4C0D), a world without
    /// return (0x18C1), not the master or a guild level below Params[2] (0x18BC), a battle field
    /// (0x18C2), region 0x60B6 (0x18C7), the recall penalty (timed job 2 / 3: 0x185B); the timed
    /// job 2 / 3 of Params[0] / 1000 seconds with the item's ID and serial and the recall request
    /// (<see cref="Social.CallUser.CallUserManager.RequestGuildRecall"/>) give 1 and LogChar 0x51.
    /// Another TypeID4 keeps the result.
    /// </summary>
    /// <remarks>
    /// The original reads GetC0C of the player; as elsewhere in the port it is the protection wall
    /// (<see cref="Skills.SkillBlock.ShieldBuff"/>). A mercenary object that is not a character
    /// reference is asserted and refused (5); the original hands it to CanSummonCOS. A crest message
    /// shorter than 0x100 bytes throws as every short read of the port.
    /// </remarks>
    private static ushort UseGuildItem(Game game, PlayerCharacter player, InventoryItem item, Msg msg, ushort wResult)
    {
        RefObjItem refItem = item.RefItem!;
        switch ((item.TypeID >> 11) & 0x1F)
        {
            case 1:
                return UseMercenaryItem(game, player, item, refItem);
            case 2:
            {
                int nOp1 = refItem.Params[0].Param;
                int nOp2 = refItem.Params[1].Param;
                if (!((nOp1 == 1 || nOp1 == 2) && (nOp2 == 1 || nOp2 == 2)))
                    return 5;
                ushort wCrest = 2;
                GuildManager guilds = game.Guilds;
                if (nOp1 == 1)
                    wCrest = nOp2 == 1 ? guilds.RegisterGuildCrest(player, ReadGuildCrest(msg)) : guilds.UnregisterGuildCrest(player);
                else
                    wCrest = nOp2 == 1 ? guilds.RegisterAllianceCrest(player, ReadGuildCrest(msg)) : guilds.UnregisterAllianceCrest(player);
                return GuildManager.ToItemResult(wCrest);
            }
            case 3:
                return UseGuildRecallItem(game, player, item, refItem);
        }
        return wResult;
    }

    /// <summary>pMsg-&gt;Read(GuildCrestData): the 0x100 crest bytes.</summary>
    private static byte[] ReadGuildCrest(Msg msg)
    {
        byte[] crest = new byte[GuildCrestSize];
        msg.ReadBytes(crest);
        return crest;
    }

    /// <summary>TypeID4 1 of <see cref="UseGuildItem"/>: the mercenary.</summary>
    private static ushort UseMercenaryItem(Game game, PlayerCharacter player, InventoryItem item, RefObjItem refItem)
    {
        if (player.IsQuestBlocked(QuestBlockSummon))
            return 0x185F;
        if (player.TeleportState == 1)
            return 0x1869;
        if (player.MotionState == 4)
            return 5;
        byte byState = player.State13;
        if (byState != 0)
            return byState == 2 ? (ushort)0x18AD : (ushort)0x189D;
        if (player.IsInFreeBattleTeam)
            return 0x18C8;
        string codeName = refItem.Params[0].Desc;
        if (codeName.Length == 0 || string.Equals(codeName, NoCosCodeName, StringComparison.OrdinalIgnoreCase))
            return 5;
        if (game.Services.RefData.FindRefObjByCodeName(codeName) is not { } obj)
            return 5;
        if (player.MotionState is 0x11 or 0x0F)
            return 5;
        if (player.IsCasting || player.SkillBlock.ShieldBuff != null)
            return 5;
        if (!RefTypeID.Is(obj.TypeID, 1, 1, 2, 3))
            Diagnostics.AssertFail("CGItemExpendable::UseGuildItem: mercenary TypeID");
        if (obj is not RefObjChar refChar)
        {
            Diagnostics.AssertFail("CGItemExpendable::UseGuildItem: not a character");
            return 5;
        }
        ushort wResult = player.CanSummonCos(game, refChar);
        if (wResult != 1)
            return wResult;
        if ((obj.TypeID & 0xF800) != 0x2800)
        {
            Diagnostics.AssertFail("CGItemExpendable::UseGuildItem: not a mercenary");
            return 2;
        }
        if (player.TimedJobMgr.HasJobWithID(PlayerCharacter.TimedJobPenalty, CosManager.PenaltyMercenarySummon))
            return 0x18BF;
        if (player.Ref?.Country != obj.Country)
            return 0x18D2;
        byte byLevel = player.Level;
        // RefValueListMap_Get (sub_4A2CE0): the entry level - 1 of the code name; level 0 or above the list none.
        RefObjCommon? mercenary = null;
        if (game.Services.RefData.FindMercenaries(codeName) is { } list && byLevel != 0 && byLevel <= list.Count)
            mercenary = list[byLevel - 1];
        if (mercenary is not RefObjChar refMercenary)
        {
            Diagnostics.Log(LogFlags.FatalToFile, $"Trying to summon unknown mernacery codename[{codeName}] level[{byLevel}]");
            return 0x1811;
        }
        CosJob job = new(game);
        if (!job.InitAddNew(player, refMercenary, item))
            return 0x1811;
        return game.PostTimedJob(job) ? (ushort)1 : (ushort)0x1811;
    }

    /// <summary>TypeID4 3 of <see cref="UseGuildItem"/>: the guild recall.</summary>
    private static ushort UseGuildRecallItem(Game game, PlayerCharacter player, InventoryItem item, RefObjItem refItem)
    {
        if (player.Guild is not { } guild)
            return 0x4C0D;
        if (!game.Worlds.CanReturnTo(player.WorldID))
            return 0x18C1;
        if (!guild.IsMemberMaster(player.CharID))
            return 0x18BC;
        if (guild.LevelChecked < refItem.Params[2].Param)
            return 0x18BC;
        if (player.Region?.Ref is { } regionRef)
        {
            if (regionRef.IsBattleField != 0)
                return 0x18C2;
            if (regionRef.RegionID == GuildRecallRefusedRegion)
                return 0x18C7;
        }
        int nValue = refItem.Params[0].Param / 1000;
        if (player.TimedJobMgr.HasJobWithID(PlayerCharacter.TimedJobPenalty, PenaltyGuildRecall))
            return 0x185B;
        long nSerial = item.Record.Serial64;
        if (player.TimedJobMgr.AddJob(game, PlayerCharacter.TimedJobPenalty, PenaltyGuildRecall, nValue,
                                      refItem.ID, 0, 0, 0, 0, nSerial, 0)
            && game.CallUsers.RequestGuildRecall(player))
        {
            game.Services.Log.LogChar(null, player, 0x51, 0, 0);
            return 1;
        }
        return 2;
    }

    /// <summary>The penalty timed job of the guild recall (HasTimedJob (TIMED_JOB_PENALTY, 3)).</summary>
    public const int PenaltyGuildRecall = 3;
}
