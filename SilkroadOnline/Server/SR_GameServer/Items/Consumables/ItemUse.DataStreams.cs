using JmxVsro.BSLib.DB;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Cos;
using JmxVsro.GameServer.Objects.TimedJobs;
using JmxVsro.GameServer.Skills;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Items.Consumables;

// The data stream items of UseMiscItem (TypeID 3-3-13-14 on the player, 3-3-13-15 on the summoned
// COS of a summon item): CGItemExpendable::CheckDataStreams and UseDataStreams
// (GItemExpendable.cpp:2654 / 2825) with their helpers (RentEnd, CheckRentTime, GetRentExtension,
// CGItem::RegisterTimedJob / NotifyTimedJob / IsTimeLimitItem).
public static partial class ItemUse
{
    /// <summary>The item log operations of a data stream (NotifyTimedJob): a buff / limit, a skill.</summary>
    private const byte LogOpDataStreamJob = 0x79, LogOpDataStreamSkill = 0x6E;

    /// <summary>
    /// UseMiscItem case 15: the data streams on the summoned COS of the summon item in the slot BYTE
    /// (FindSummonerItem; 0x18B8 when the COS is not summoned, CGObjPC::vf375).
    /// </summary>
    private static ushort UseDataStreamsOnCos(Game game, PlayerCharacter player, InventoryItem item, Msg msg, ref int nUsed)
    {
        byte bySlot = msg.ReadByte();
        InstanceCOS? cos = FindSummonerItem(player, bySlot, out _, out ushort wResult);
        if (wResult != UseItemResult.Ok || cos == null)
            return wResult;
        if (player.CosMgr.FindDataByCosID(unchecked((uint)cos.ID))?.Cos is not { } target)
            return 0x18B8;
        return UseDataStreams(game, player, item, target, ref nUsed);
    }

    /// <summary>CGObjPC::vf374: the timed job manager of a player or a pet, null for another object.</summary>
    private static TimedJobManager? TimedJobsOf(CharacterObject? obj) => obj switch
    {
        PlayerCharacter pc => pc.TimedJobMgr,
        PetObject pet => pet.TimedJobMgr,
        _ => null,
    };

    /// <summary>CGItemExpendable::RentEnd: the rent end of the COS record as a local time (now when it is not a valid date).</summary>
    private static DateTime RentEnd(CharacterObject cos, DateTime now)
    {
        if (cos is not CosObject { Record: { } record })
            return now;
        DBTimestamp ts = record.RentEndTime;
        try
        {
            return new DateTime(ts.Year, ts.Month, ts.Day, ts.Hour, ts.Minute, ts.Second, DateTimeKind.Local);
        }
        catch (ArgumentOutOfRangeException)
        {
            return now;
        }
    }

    /// <summary>
    /// CGItemExpendable::CheckRentTime: a silk pet and a 3-3-13-15 item whose Params[5] has bit 2
    /// (else 3); 2 when at most two minutes of its rent remain, else 1.
    /// </summary>
    private static ushort CheckRentTime(Game game, CharacterObject cos, InventoryItem item, RefObjItem refItem)
    {
        if (!cos.IsSilkPet || !RefTypeID.Is(item.TypeID, 0, 3, 3, 13, 15) || (refItem.Params[5].Param & 2) == 0)
            return 3;
        DateTime now = game.LocalNow();
        return (ushort)(((long)Math.Floor((RentEnd(cos, now) - now).TotalMinutes) <= 2 ? 1 : 0) + 1);
    }

    /// <summary>
    /// CGItemExpendable::GetRentExtension: the minutes the stack covers (the stack count, at most
    /// the minutes of the COS's rent left) are added to <paramref name="nEnd"/>.
    /// </summary>
    private static void GetRentExtension(Game game, CharacterObject cos, InventoryItem item, ref int nUsed, ref long nEnd)
    {
        DateTime now = game.LocalNow();
        int nMinutes = (int)Math.Floor((RentEnd(cos, now) - now).TotalMinutes);
        int nCount = item.StockCount < nMinutes ? item.StockCount : nMinutes;
        nUsed = nCount;
        nEnd += nCount * 60L;
    }

    /// <summary>CGItem::IsTimeLimitItem: a 3-3-13-15 item whose Params[5] has the flag.</summary>
    private static bool IsTimeLimitItem(InventoryItem item, RefObjItem refItem, byte byFlag) =>
        RefTypeID.Is(item.TypeID, 0, 3, 3, 13, 15) && (unchecked((byte)refItem.Params[5].Param) & byFlag) != 0;

    /// <summary>The skill of a PSU1 stream: "&lt;name&gt;_&lt;level, 3 digits&gt;" with a value, else the name.</summary>
    private static RefSkill? FindStreamSkill(Game game, RefDataStreamPSU stream, CharacterObject target) =>
        game.RefData.FindSkillByCodeName(stream.Value != 0 ? $"{stream.Name}_{target.Level:D3}" : stream.Name);

    /// <summary>RefSkill::GetDurationSec: the skill's 'dura' (ms) / 1000.</summary>
    private static long SkillDurationSec(Game game, RefSkill skill) =>
        game.Skills.Find(unchecked((uint)skill.ID)) is { } data && data.Params.Has(SkillSlot.Dura)
            ? data.Params.GetU(SkillSlot.Dura) / 1000
            : 0;

    /// <summary>
    /// CGItemExpendable::CheckDataStreams (GItemExpendable.cpp:2654): the target (the owner when
    /// null) may take the item's data streams. 0x1894 when a composite item job of the item runs;
    /// then per stream: BCS1 (INC_INVENTORY_SIZE) a pet with room for the size and no job of the
    /// kind; PSU1 / USU1 a skill whose job does not run and that may engage (PSU1 on a pet only);
    /// UIL1 / BFI1 no composite job of the object; UIU1 no premium job for a 3-3-13 TypeID4 4
    /// object; UQL1 a quest of the name. 1 when all pass.
    /// </summary>
    private static ushort CheckDataStreams(Game game, PlayerCharacter owner, InventoryItem item, CharacterObject? target)
    {
        target ??= owner;
        RefObjItem refItem = item.RefItem!;
        TimedJobManager? jobs = TimedJobsOf(target);
        if (jobs != null && jobs.HasJobWithID(TimedJobCategory.CompositeItem, refItem.ID))
            return UseItemResult.ServiceRunning;
        if (refItem.LinkTables is not { } tables)
            return UseItemResult.Ok;
        foreach (RefDataStream stream in tables.All.Values)
        {
            switch (stream.Tag)
            {
                case RefDataStream.TagBCS:
                {
                    int nKind = GetStatusKind(stream);
                    if (nKind == 0)
                        return UseItemResult.Failed;
                    if (jobs?.FindCompositeItemJob(CompositeItemKeeper.WorkBuffCharStatus, nKind) != null)
                        return UseItemResult.ServiceRunning;
                    if (target.IsGoldPet)
                    {
                        if (!RefTypeID.Is(item.TypeID, 0, 3, 3, 13, 15) || (refItem.Params[5].Param & 1) == 0)
                            return 3;
                    }
                    else
                    {
                        if (!target.IsSilkPet)
                        {
                            Diagnostics.AssertFail("CGItemExpendable::CheckDataStreams: BCS1 target");
                            return UseItemResult.Failed;
                        }
                        ushort wRent = CheckRentTime(game, target, item, refItem);
                        if (wRent != UseItemResult.Ok)
                            return wRent;
                    }
                    if (nKind == 1 && target is CosObject { Inventory: { } inventory }
                        && stream is RefDataStreamCharacterStatus status && status.Status.Count > 0
                        && inventory.Capacity < inventory.Size + status.Status[0])
                        return UseItemResult.Failed;
                    break;
                }
                case RefDataStream.TagPSU:
                {
                    if (FindStreamSkill(game, (RefDataStreamPSU)stream, target) is not { } skill)
                    {
                        Diagnostics.AssertFail("CGItemExpendable::CheckDataStreams: PSU1 skill");
                        return UseItemResult.Failed;
                    }
                    if (jobs != null && jobs.HasJobWithID(TimedJobCategory.Skill, skill.ID))
                        return UseItemResult.ServiceRunning;
                    if (!SkillKeeper.CanEngage(game, unchecked((uint)skill.ID), target))
                        return UseItemResult.Failed;
                    if (target.IsSilkPet)
                    {
                        ushort wRent = CheckRentTime(game, target, item, refItem);
                        if (wRent != UseItemResult.Ok)
                            return wRent;
                    }
                    else
                    {
                        if (!target.IsGoldPet)
                        {
                            Diagnostics.AssertFail("CGItemExpendable::CheckDataStreams: PSU1 target");
                            return UseItemResult.Failed;
                        }
                        if (!RefTypeID.Is(item.TypeID, 0, 3, 3, 13, 15) || (refItem.Params[5].Param & 1) == 0)
                            return 3;
                    }
                    break;
                }
                case RefDataStream.TagUIL:
                case RefDataStream.TagBFI:
                {
                    if (game.RefData.FindRefObjByCodeName(stream.Name) is not { } obj)
                    {
                        Diagnostics.AssertFail("CGItemExpendable::CheckDataStreams: object " + stream.Name);
                        return UseItemResult.Failed;
                    }
                    if (jobs?.FindCompositeItemJob(unchecked((int)stream.Tag), obj.ID) != null)
                        return UseItemResult.ServiceRunning;
                    break;
                }
                case RefDataStream.TagUIU:
                {
                    if (game.RefData.FindRefObjByCodeName(stream.Name) is not { } obj)
                    {
                        Diagnostics.AssertFail("CGItemExpendable::CheckDataStreams: object " + stream.Name);
                        return UseItemResult.Failed;
                    }
                    if (RefTypeID.Is(obj.TypeID, 0, 3, 3, 13) && (obj.TypeID & 0xF800) == 0x2000
                        && jobs != null && jobs.HasJobOfCategory(TimedJobCategory.Premium))
                        return UseItemResult.ServiceRunning;
                    break;
                }
                case RefDataStream.TagUSU:
                {
                    if (game.RefData.FindSkillByCodeName(stream.Name) is not { } skill)
                    {
                        Diagnostics.AssertFail("CGItemExpendable::CheckDataStreams: USU1 skill");
                        return UseItemResult.Failed;
                    }
                    if (jobs != null && jobs.HasJobWithID(TimedJobCategory.Skill, skill.ID))
                        return UseItemResult.ServiceRunning;
                    if (!SkillKeeper.CanEngage(game, unchecked((uint)skill.ID), target))
                        return UseItemResult.Failed;
                    break;
                }
                case RefDataStream.TagUQL:
                    if (game.Quests.FindQuestByCodeName(stream.Name) == null)
                    {
                        Diagnostics.AssertFail("CGItemExpendable::CheckDataStreams: quest " + stream.Name);
                        return UseItemResult.Failed;
                    }
                    break;
                case RefDataStream.TagUSL:
                    break;
                default:
                    Diagnostics.AssertFail("CGItemExpendable::CheckDataStreams: tag");
                    break;
            }
        }
        return UseItemResult.Ok;
    }

    /// <summary>sDataStream::GetStatusKind (ShardDB.cpp:909): 1 for INC_INVENTORY_SIZE, else asserted 0.</summary>
    private static int GetStatusKind(RefDataStream stream)
    {
        if (stream.Name == "INC_INVENTORY_SIZE")
            return 1;
        Diagnostics.AssertFail("sDataStream::GetStatusKind: " + stream.Name);
        return 0;
    }

    /// <summary>
    /// CGItemExpendable::UseDataStreams (sub_49F590, GItemExpendable.cpp:2825): after
    /// <see cref="CheckDataStreams"/>, every stream of the item registers its timed job on the target
    /// (the owner when null) with the item's serial: PSU1 / USU1 a skill job (category 0) to the
    /// skill's end (PSU1 on a rent item: the rent minutes the stack covers); BFI1 a composite job
    /// for a 3-3-3 TypeID4 4 object; BCS1 a composite job to the rent extension; UIL1 / UQL1 a
    /// composite limit job (the base end is now + Params[0]); UIU1 a premium job (a 3-3-13 TypeID4 4
    /// object, Params[0] as the time) or a char param job (a 3-3-3-10 object, 6292 when it runs).
    /// Each is logged (NotifyTimedJob). 1, or the first error.
    /// </summary>
    private static ushort UseDataStreams(Game game, PlayerCharacter owner, InventoryItem item, CharacterObject? target, ref int nUsed)
    {
        ushort wResult = CheckDataStreams(game, owner, item, target);
        if (wResult != UseItemResult.Ok)
            return wResult;
        target ??= owner;
        RefObjItem refItem = item.RefItem!;
        TimedJobManager? jobs = TimedJobsOf(target);
        long nNow = TimedJobClock.Of(game).Now;
        long nBase = nNow + refItem.Params[0].Param;
        long nSerial = item.Record.Serial64;
        if (refItem.LinkTables is not { } tables)
            return UseItemResult.Ok;

        // CGItem::RegisterTimedJob: CGObjPC::RegisterTimedJob of the target with the item's serial.
        bool Register(byte byCategory, int nJobID, long nEnd, int n5, int n6, int n7, int n8, int n9) =>
            jobs != null && jobs.AddJob(game, byCategory, nJobID, unchecked((int)nEnd), n5, n6, n7, n8, n9, nSerial, 0);

        foreach (RefDataStream stream in tables.All.Values)
        {
            uint dwTag = stream.Tag;
            int nID;
            long nEnd;
            switch (dwTag)
            {
                case RefDataStream.TagPSU:
                {
                    if (FindStreamSkill(game, (RefDataStreamPSU)stream, target) is not { } skill)
                    {
                        Diagnostics.AssertFail("CGItemExpendable::UseDataStreams: PSU1 skill");
                        return UseItemResult.Failed;
                    }
                    nID = skill.ID;
                    nEnd = nNow;
                    if (IsTimeLimitItem(item, refItem, 2))
                    {
                        GetRentExtension(game, target, item, ref nUsed, ref nEnd);
                    }
                    else
                    {
                        if (!IsTimeLimitItem(item, refItem, 1))
                        {
                            Diagnostics.AssertFail("CGItemExpendable::UseDataStreams: PSU1 time limit");
                            return UseItemResult.Failed;
                        }
                        nEnd += SkillDurationSec(game, skill);
                    }
                    if (!Register(TimedJobCategory.Skill, skill.ID, nEnd, 0, 1, 0, 0, 0))
                    {
                        Diagnostics.AssertFail("CGItemExpendable::UseDataStreams: PSU1 job");
                        return UseItemResult.Failed;
                    }
                    break;
                }
                case RefDataStream.TagUSU:
                {
                    if (game.RefData.FindSkillByCodeName(stream.Name) is not { } skill)
                    {
                        Diagnostics.AssertFail("CGItemExpendable::UseDataStreams: USU1 skill");
                        return UseItemResult.Failed;
                    }
                    nID = skill.ID;
                    nEnd = nNow + SkillDurationSec(game, skill);
                    if (!Register(TimedJobCategory.Skill, skill.ID, nEnd, 0, 1, 0, 0, 0))
                    {
                        Diagnostics.AssertFail("CGItemExpendable::UseDataStreams: USU1 job");
                        return UseItemResult.Failed;
                    }
                    break;
                }
                case RefDataStream.TagBFI:
                {
                    if (game.RefData.FindRefObjByCodeName(stream.Name) is not { } obj)
                    {
                        Diagnostics.AssertFail("CGItemExpendable::UseDataStreams: BFI1 object");
                        return UseItemResult.Failed;
                    }
                    nID = obj.ID;
                    // Only a 3-3-3 object of TypeID4 4 gets a timed job; the notice is logged anyway.
                    if (RefTypeID.Is(obj.TypeID, 0, 3, 3, 3) && (obj.TypeID & 0xF800) == 0x2000)
                    {
                        nEnd = nNow + ((RefDataStreamBuffItem)stream).Value;
                        if (!Register(TimedJobCategory.CompositeItem, refItem.ID, nEnd, unchecked((int)RefDataStream.TagBFI), obj.ID, 0, 0, 0))
                        {
                            Diagnostics.AssertFail("CGItemExpendable::UseDataStreams: BFI1 job");
                            return UseItemResult.Failed;
                        }
                    }
                    break;
                }
                case RefDataStream.TagBCS:
                {
                    int nKind = GetStatusKind(stream);
                    nID = nKind;
                    if (nKind == 0)
                        return UseItemResult.Failed;
                    nEnd = nNow;
                    if (!IsTimeLimitItem(item, refItem, 2))
                    {
                        Diagnostics.AssertFail("CGItemExpendable::UseDataStreams: BCS1 time limit");
                        return UseItemResult.Failed;
                    }
                    GetRentExtension(game, target, item, ref nUsed, ref nEnd);
                    IReadOnlyList<int> status = ((RefDataStreamCharacterStatus)stream).Status;
                    if (status.Count == 0)
                        return UseItemResult.Failed;
                    // A failed registration returns 2 without an assert here.
                    if (!Register(TimedJobCategory.CompositeItem, refItem.ID, nEnd, unchecked((int)RefDataStream.TagBCS), nKind, status[0], 0, 0))
                        return UseItemResult.Failed;
                    break;
                }
                case RefDataStream.TagUIL:
                {
                    RefUsedObjectLimit limit = (RefUsedObjectLimit)stream;
                    if (game.RefData.FindRefObjByCodeName(stream.Name) is not { } obj)
                    {
                        Diagnostics.AssertFail("CGItemExpendable::UseDataStreams: UIL1 object");
                        return UseItemResult.Failed;
                    }
                    nID = obj.ID;
                    // The remaining count: one less for the target P.
                    uint dwRemain = unchecked((ushort)limit.Value2);
                    if (limit.Target == RefDataStream.TargetP)
                    {
                        if (unchecked((ushort)dwRemain) != 0)
                            dwRemain += 0xFFFF;
                        else
                            Diagnostics.AssertFail("CGItemExpendable::UseDataStreams: UIL1 count");
                    }
                    nEnd = nNow + limit.Value1;
                    uint dwCounts = ((uint)unchecked((ushort)dwRemain) << 16) | unchecked((ushort)limit.Value2);
                    if (!Register(TimedJobCategory.CompositeItem, refItem.ID, nBase, unchecked((int)RefDataStream.TagUIL), obj.ID,
                                  limit.Value1, unchecked((int)nEnd), unchecked((int)dwCounts)))
                    {
                        Diagnostics.AssertFail("CGItemExpendable::UseDataStreams: UIL1 job");
                        return UseItemResult.Failed;
                    }
                    break;
                }
                case RefDataStream.TagUQL:
                {
                    RefUsedObjectLimit limit = (RefUsedObjectLimit)stream;
                    if (game.Quests.FindQuestByCodeName(stream.Name) is not { } quest)
                    {
                        Diagnostics.AssertFail("CGItemExpendable::UseDataStreams: UQL1 quest");
                        return UseItemResult.Failed;
                    }
                    ushort wCount = unchecked((ushort)limit.Value2);
                    nID = quest.ID;
                    nEnd = nNow + limit.Value1;
                    uint dwCounts = ((uint)wCount << 16) | unchecked((ushort)limit.Value2);
                    if (!Register(TimedJobCategory.CompositeItem, refItem.ID, nEnd, unchecked((int)RefDataStream.TagUQL), quest.ID,
                                  limit.Value1, unchecked((int)nEnd), unchecked((int)dwCounts)))
                    {
                        Diagnostics.AssertFail("CGItemExpendable::UseDataStreams: UQL1 job");
                        return UseItemResult.Failed;
                    }
                    break;
                }
                case RefDataStream.TagUIU:
                {
                    if (game.RefData.FindRefObjByCodeName(stream.Name) is not RefObjItem obj)
                    {
                        Diagnostics.AssertFail("CGItemExpendable::UseDataStreams: UIU1 object");
                        return UseItemResult.Failed;
                    }
                    nID = obj.ID;
                    if (RefTypeID.Is(obj.TypeID, 0, 3, 3, 13) && (obj.TypeID & 0xF800) == 0x2000)
                    {
                        // The premium job: Params[0] of the object as the time.
                        if (!Register(TimedJobCategory.Premium, obj.ID, obj.Params[0].Param, 0, 0, 0, 0, 0))
                        {
                            Diagnostics.AssertFail("CGItemExpendable::UseDataStreams: UIU1 premium job");
                            return UseItemResult.Failed;
                        }
                    }
                    else
                    {
                        if (!RefTypeID.Is(obj.TypeID, 0, 3, 3, 3, 10))
                            break;
                        int nJobID = obj.Params[1].Param;
                        int nValue = obj.Params[2].Param;
                        nEnd = nNow + obj.Params[0].Param;
                        if (owner.TimedJobMgr.HasJobWithID(TimedJobCategory.CharParam, nJobID))
                            return 6292;
                        if (!Register(TimedJobCategory.CharParam, obj.ID, nEnd, nJobID, nValue, 0, 0, 0))
                        {
                            Diagnostics.AssertFail("CGItemExpendable::UseDataStreams: UIU1 char param job");
                            return UseItemResult.Failed;
                        }
                    }
                    break;
                }
                default:
                    Diagnostics.AssertFail("CGItemExpendable::UseDataStreams: tag");
                    return UseItemResult.Failed;
            }

            if (nID == 0 || jobs == null)
            {
                Diagnostics.AssertFail("CGItemExpendable::UseDataStreams: no ID or manager");
                return UseItemResult.Failed;
            }
            switch (dwTag)
            {
                case RefDataStream.TagBCS:
                case RefDataStream.TagBFI:
                    NotifyTimedJob(game, owner, jobs, item, LogOpDataStreamJob, dwTag, 0, nID);
                    break;
                case RefDataStream.TagPSU:
                case RefDataStream.TagUSU:
                    NotifyTimedJob(game, owner, jobs, item, LogOpDataStreamSkill, dwTag, 0, nID);
                    break;
                case RefDataStream.TagUIL:
                case RefDataStream.TagUQL:
                    // The low byte of UsedObjectLimit::m_nValue2.
                    NotifyTimedJob(game, owner, jobs, item, LogOpDataStreamJob, dwTag,
                                   unchecked((byte)((RefUsedObjectLimit)stream).Value2), nID);
                    break;
            }
        }
        return UseItemResult.Ok;
    }

    /// <summary>
    /// CGItem::NotifyTimedJob: the item log of the timed job manager (slot 5): the operation, the
    /// item's inventory slot (from 13), the value, the item's reference object ID, the tag and the ID.
    /// </summary>
    /// <remarks>The original takes the slot from the storage at +0x1C10 of the target; the item is the owner's, so the owner's inventory is searched.</remarks>
    private static void NotifyTimedJob(Game game, PlayerCharacter owner, TimedJobManager jobs, InventoryItem item, byte byOp,
                                       uint dwTag, byte byValue, int nID)
    {
        byte bySlot = owner.Inventory.FindItemSlotFrom(item, 13);
        jobs.LogItem(game, byOp, bySlot, byValue, unchecked((uint)item.Record.RefItemID), unchecked((int)dwTag), null, nID, null);
    }
}
