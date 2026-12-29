using JmxVsro.BSNet;
using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Items.Enchant;
using JmxVsro.GameServer.Login;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Objects.Cos;

// The answers of the COS jobs (GObjPC_COSManager.cpp: OnCOSJob and the spawns, names, HGP and rent
// times it leads to).
public sealed partial class CosManager
{
    /// <summary>The name a COS without one is logged with when it gets one ("##Nonamed##").</summary>
    public const string NoNameText = "##Nonamed##";

    /// <summary>
    /// CGObjPC_COSManager::OnCOSJob (sub_4FAF60): the answer of a COS job by its kind.
    /// <list type="bullet">
    /// <item>0 (a new COS): the reference must still be allowed (asserted, 0x4412); a COS of each
    /// new ID is made from the job's record (<see cref="SpawnNewCos"/>, 0x4413 when it fails); a
    /// mercenary logs 0x52 (a running penalty job 2 / 4 asserts) and gets the summon penalty timed
    /// job (category 2, JobID 4, 1200 s, the summon item's serial; its failure is logged
    /// "AddNewTimedJob failed!!! PENALTY_TYPE_MERCENARY_SUMMON_DISABLE!" and still answers 1), a pet
    /// logs 0xD2.</item>
    /// <item>1 (delete): the item lets its COS data go.</item>
    /// <item>3 (load): the pet of the loaded data next to its item (<see cref="SpawnLoadedPet"/>, 0x4415).</item>
    /// <item>4 / 8: nothing.</item>
    /// <item>5: the item sends its state; 6: <see cref="OnHgpChanged"/>; 7: <see cref="SendRentTime"/>.</item>
    /// <item>9: -2 answers 0xB117 {0x440F}; otherwise <see cref="OnRenamed"/>.</item>
    /// </list>
    /// 1 when done; other kinds answer 5.
    /// </summary>
    public ushort OnCosJob(Game game, CosJob job)
    {
        switch (job.Kind)
        {
            case CosJobKind.AddNew:
            {
                if (job.Ref is not { } refChar)
                {
                    Diagnostics.AssertFail("CGObjPC_COSManager::OnCOSJob: no reference");
                    return 0x4412;
                }
                if (CanSummon(game, refChar) != 1)
                {
                    Diagnostics.AssertFail("CGObjPC_COSManager::OnCOSJob: summon refused");
                    return 0x4412;
                }
                if (game.Services.Db.GetTable(ServerCommon.Db.ShardTableSlot.COS) == null)
                    Diagnostics.AssertFail("CGObjPC_COSManager::OnCOSJob: no COS table");
                bool bMercenary = RefTypeID.IsGuildMercenary(refChar.TypeID);
                byte byCount = bMercenary ? job.MercenaryCount : (byte)1;
                for (int i = 0; i < byCount && i < job.NewCosIDs.Count; ++i)
                {
                    InstanceCOS record = game.Services.Db.GetTable(ServerCommon.Db.ShardTableSlot.COS)?.CreateRecord() as InstanceCOS ?? new InstanceCOS();
                    record.InitData();
                    job.NewCos.CopyTo(record);
                    record.ID = unchecked((int)job.NewCosIDs[i]);
                    record.ResolveRefObj(game.Services.RefData);
                    record.ClearAllDirty();
                    if (!SpawnNewCos(game, record, bMercenary ? null : job.Item))
                        return 0x4413;
                }
                if (bMercenary)
                {
                    if (Owner?.TimedJobMgr.HasJobWithID(PlayerCharacter.TimedJobPenalty, PenaltyMercenarySummon) == true)
                        Diagnostics.AssertFail("CGObjPC_COSManager::OnCOSJob: mercenary penalty");
                    game.Services.Log.LogChar(null, Owner, 0x52, unchecked((uint)refChar.ID), byCount);
                    if (Owner?.TimedJobMgr.AddJob(game, PlayerCharacter.TimedJobPenalty, PenaltyMercenarySummon, MercenarySummonPenaltySeconds,
                                                  0, 0, 0, 0, 0, job.ItemSerial, 0) != true)
                    {
                        Diagnostics.Log(LogFlags.Fatal, "AddNewTimedJob failed!!! PENALTY_TYPE_MERCENARY_SUMMON_DISABLE!");
                        return 1;
                    }
                }
                else if (InstanceRecordUtil.IsCOSTypeID4_3or4(refChar.TypeID))
                {
                    game.Services.Log.LogChar(null, Owner, 0xD2, unchecked((uint)refChar.ID), 0);
                }
                return 1;
            }
            case CosJobKind.Delete:
                if (job.Item is { } item)
                    ReleaseItemCosData(item);
                return 1;
            case CosJobKind.Load:
                return job.Item != null && job.Data != null && SpawnLoadedPet(game, job.Data, job.Item) ? (ushort)1 : (ushort)0x4415;
            case CosJobKind.ChangeState:
            case CosJobKind.ChangeState8:
                return 1;
            case CosJobKind.Update:
                SendItemState(job.Item ?? FindData(job.CosGameID)?.Item);
                return 1;
            case CosJobKind.UpdateHgp:
                OnHgpChanged(job.OldHgp, job.CosGameID);
                return 1;
            case CosJobKind.UpdateRentTime:
                SendRentTime(job.Item, job.CosID);
                return 1;
            case CosJobKind.Naming:
                if (job.Result == -2)
                {
                    Owner?.SendError(0xB117, 0x440F);
                    return 1;
                }
                OnRenamed(game, job.CosGameID, job.Name);
                return 1;
            default:
                return 5;
        }
    }

    /// <summary>PENALTY_TYPE_MERCENARY_SUMMON_DISABLE: the JobID of the mercenary summon penalty (category 2).</summary>
    public const int PenaltyMercenarySummon = 4;
    /// <summary>The seconds of the mercenary summon penalty (the record's TimeToKeep).</summary>
    public const int MercenarySummonPenaltySeconds = 1200;

    // CGItemCOSSummoner::ReleaseCharData (vf305): the item's COS data is released.
    private static void ReleaseItemCosData(CosSummonerItem item)
    {
        if (item.Cos is { } data)
            PlayerCharacter.FreeCosData(data);
        item.Cos = null;
    }

    /// <summary>
    /// CGObjPC_COSManager::SpawnNewCOS (sub_4FB2C0): a new COS of the record. With an item, the item
    /// takes the COS (SetEngagedCOS) and gets state 2; the COS is spawned
    /// (<see cref="SpawnCos"/>, asserted and false when it fails), joins the manager, is mounted when
    /// it is a vehicle and the owner rides none, and sends its owner state (3, a cart 7).
    /// </summary>
    public bool SpawnNewCos(Game game, InstanceCOS record, CosSummonerItem? item)
    {
        if (Owner is not { } owner)
            return false;
        CosData data = new(record) { Summoner = item };
        byte bySlot = 0xFF;
        if (item != null)
        {
            SetEngagedCos(item, data, game.LocalNow());
            bySlot = owner.Inventory.FindItemSlotFrom(item, 13);
            if (bySlot != 0xFF)
                InventoryOps.SendItemChange(owner, bySlot, 0x40, 2, 0);
        }
        if (record.RefObj is not RefObjChar refChar)
        {
            Diagnostics.AssertFail("CGObjPC_COSManager::SpawnNewCOS: no reference");
            return false;
        }
        if (SpawnCos(game, refChar, data, bySlot) is not { } cos)
        {
            Diagnostics.AssertFail("CGObjPC_COSManager::SpawnNewCOS: spawn");
            return false;
        }
        AddCos(game, new CosEntry(cos, item));
        if (cos.CanBeVehicle && Ride == null)
            owner.MountCos(game, cos.GameID, out _);
        cos.SendOwnerState(cos.IsCart ? (byte)7 : (byte)3);
        return true;
    }

    /// <summary>
    /// CGItemCOSSummoner::SetEngagedCOS (vf326, 0x493440): the item record keeps the COS ID (Data);
    /// a silk pet sends its rent seconds to the owner (item update 0x80); the item keeps the data.
    /// </summary>
    private void SetEngagedCos(CosSummonerItem item, CosData data, DateTime localNow)
    {
        if (Owner is not { } owner)
        {
            Diagnostics.AssertFail("CGItemCOSSummoner::SetEngagedCOS: no player");
            return;
        }
        InstanceCOS record = data.Record;
        item.Record.Data = record.ID;
        if (record.RefObj == null)
            Diagnostics.AssertFail("CGItemCOSSummoner::SetEngagedCOS: no reference");
        if (CosSummonerItem.IsSilkPet(record.RefObj?.TypeID ?? 0))
        {
            byte bySlot = owner.Inventory.FindItemSlotFrom(item, 13);
            if (bySlot == 0xFF)
                Diagnostics.AssertFail("CGItemCOSSummoner::SetEngagedCOS: no slot");
            InventoryOps.SendItemChange(owner, bySlot, 0x80, 0, unchecked((uint)CosSummonerItem.RemainingRentSeconds(record, localNow)));
        }
        item.Cos = data;
    }

    /// <summary>
    /// CGObjPC_COSManager::SpawnLoadedPet (sub_4FB490): the item takes the loaded storage and timed
    /// jobs (CGItemCOSSummoner::TakeCharData); the pet of the item's data is spawned next to it
    /// (asserted and false when it fails), state bits 0 and 1 are set, the item gets the summon
    /// state, the pet joins the manager (asserted when it is no pet), sends its owner state (3) and
    /// is logged (0xD3).
    /// </summary>
    public bool SpawnLoadedPet(Game game, CosData loaded, CosSummonerItem item)
    {
        if (Owner is not { } owner)
            return false;
        TakeCharData(item, loaded);
        if (item.Cos is not { } data)
        {
            Diagnostics.AssertFail("CGObjPC_COSManager::SpawnLoadedPet: no data");
            return false;
        }
        data.Summoner = item;
        if (data.Record.RefObj is not RefObjChar refChar)
        {
            Diagnostics.AssertFail("CGObjPC_COSManager::SpawnLoadedPet: no reference");
            return false;
        }
        byte bySlot = owner.Inventory.FindItemSlotFrom(item, 13);
        if (SpawnCos(game, refChar, data, bySlot) is not { } cos)
        {
            Diagnostics.AssertFail("CGObjPC_COSManager::SpawnLoadedPet: spawn");
            return false;
        }
        InstanceCOS record = cos.Record;
        if ((record.State & 1) == 0)
            record.State = (byte)(record.State | 1);
        if ((record.State & 2) == 0)
            record.State = (byte)(record.State | 2);
        InventoryOps.SendItemChange(owner, bySlot, 0x40, CosSummonerItem.GetSummonState(record.State), 0);
        if (!cos.IsPet)
            Diagnostics.AssertFail("CGObjPC_COSManager::SpawnLoadedPet: not a pet");
        AddCos(game, new CosEntry(cos, item));
        cos.SendOwnerState(3);
        game.Services.Log.LogChar(record.GetName(), owner, 0xD3, cos.RefObjID, 0);
        return true;
    }

    /// <summary>
    /// CGItemCOSSummoner::TakeCharData (sub_493650): an item without COS items takes the items, slots,
    /// timed jobs, binding options and rent infos of the loaded data (asserted when it has some); the
    /// loaded data is emptied. The record of the item's data stays.
    /// </summary>
    private static void TakeCharData(CosSummonerItem item, CosData loaded)
    {
        if (item.Cos is not { } data)
        {
            Diagnostics.AssertFail("CGItemCOSSummoner::TakeCharData: no data");
            return;
        }
        if (data.Items.Count != 0 || data.InventorySlots.Count != 0)
            Diagnostics.AssertFail("CGItemCOSSummoner::TakeCharData: items left");
        Replace(data.Items, loaded.Items);
        Replace(data.InventorySlots, loaded.InventorySlots);
        Replace(data.TimedJobs, loaded.TimedJobs);
        Replace(data.BindingOptions, loaded.BindingOptions);
        Replace(data.RentItemInfos, loaded.RentItemInfos);
        loaded.Clear();
        loaded.TimedJobs.Clear();
    }

    private static void Replace<T>(List<T> target, List<T> source)
    {
        target.Clear();
        target.AddRange(source);
    }

    /// <summary>
    /// CGObjPC_COSManager::OnRenamed (sub_4FB610): the new name of the COS (asserted without it; the
    /// naming job saved it, so its dirty bit is cleared); the log 0xDA "old -> new" (an empty old
    /// name is "##Nonamed##"), 0x30C9 {ID, 5, name} to the owner and to the region.
    /// </summary>
    public void OnRenamed(Game game, uint dwGameID, string name)
    {
        if (FindData(dwGameID) is not { } entry)
        {
            Diagnostics.AssertFail("CGObjPC_COSManager::OnRenamed: no COS");
            return;
        }
        InstanceCOS record = entry.Cos.Record;
        string oldName = record.CharName;
        record.CharName = name;
        record.ClearDirty(CosRecordGroup.CharName);
        if (oldName.Length == 0)
            oldName = NoNameText;
        game.Services.Log.LogChar($"{oldName} -> {name}", Owner, 0xDA, 0, 0);

        if (Owner?.AllocClientMsg(CosObject.MsgCosNotice) is { } own)
        {
            own.WriteUInt32(entry.Cos.GameID).WriteByte(5).WriteString(name);
            Owner.SendClientMsg(own);
        }
        Msg msg = new(CosObject.MsgCosNotice);
        msg.WriteUInt32(entry.Cos.GameID).WriteByte(5).WriteString(name);
        entry.Cos.SendToBlock(msg);
    }

    /// <summary>
    /// COSItem_SendState (sub_4FB890): the summon item sends its state to the owner
    /// (CGItemCOSSummoner::SendStateToOwner); asserted when it is gone.
    /// </summary>
    public void SendItemState(CosSummonerItem? item)
    {
        if (item == null || Owner is not { } owner)
        {
            Diagnostics.AssertFail("COSItem_SendState: no item");
            return;
        }
        if (item.Cos?.Record is not { } record)
        {
            Diagnostics.AssertFail("CGItemCOSSummoner::SendStateToOwner: no COS");
            return;
        }
        byte bySlot = owner.Inventory.FindItemSlotFrom(item, 13);
        if (bySlot == 0xFF)
            Diagnostics.AssertFail("CGItemCOSSummoner::SendStateToOwner: no slot");
        InventoryOps.SendItemChange(owner, bySlot, 0x40, CosSummonerItem.GetSummonState(record.State), 0);
    }

    /// <summary>
    /// CGObjPC_COSManager::OnHGPChanged (sub_4FB8C0): a COS whose HGP rises to 30 percent takes its
    /// parameters again (slot 345); then 0x30C9 {ID, 4, HGP} to the owner. Asserted without the COS.
    /// </summary>
    public void OnHgpChanged(int nOldHgp, uint dwGameID)
    {
        if (FindData(dwGameID) is not { } entry)
        {
            Diagnostics.AssertFail("CGObjPC_COSManager::OnHGPChanged: no COS");
            return;
        }
        InstanceCOS record = entry.Cos.Record;
        float fOld = (float)(unchecked((uint)(100 * nOldHgp)) / 10000.0);
        if (fOld < 30.0)
        {
            float fNew = (float)(100 * (ushort)record.HGP / 10000.0);
            if (fNew >= 30.0)
                entry.Cos.InitParams();
        }
        if (Owner?.AllocClientMsg(CosObject.MsgCosNotice) is { } msg)
        {
            msg.WriteUInt32(dwGameID).WriteByte(4).WriteUInt16(unchecked((ushort)record.HGP));
            Owner.SendClientMsg(msg);
        }
    }

    /// <summary>
    /// CGObjPC_COSManager::SendRentTime (sub_4FB9D0): the remaining rent seconds of the item's COS go
    /// to the owner (item update 0xC0 with the summon state); asserted when the item, its COS (another
    /// COS ID) or its slot is wrong.
    /// </summary>
    public void SendRentTime(CosSummonerItem? item, uint dwCosID)
    {
        if (item == null || Owner is not { } owner)
        {
            Diagnostics.AssertFail("CGObjPC_COSManager::SendRentTime: no item");
            return;
        }
        if (item.Cos?.Record is not { } record)
        {
            Diagnostics.AssertFail("CGObjPC_COSManager::SendRentTime: no COS");
            return;
        }
        if (record.ID != unchecked((int)dwCosID))
            Diagnostics.AssertFail("CGObjPC_COSManager::SendRentTime: another COS");
        byte bySlot = owner.Inventory.FindItemSlotFrom(item, 13);
        if (bySlot == 0xFF)
        {
            Diagnostics.AssertFail("CGObjPC_COSManager::SendRentTime: no slot");
            return;
        }
        long nSeconds = CosSummonerItem.RemainingRentSeconds(record, DateTime.Now);
        InventoryOps.SendItemChange(owner, bySlot, 0xC0, CosSummonerItem.GetSummonState(record.State), unchecked((uint)nSeconds));
    }
}
