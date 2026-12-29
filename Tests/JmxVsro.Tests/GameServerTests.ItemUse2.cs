using JmxVsro.BSNet;
using JmxVsro.GameServer;
using JmxVsro.GameServer.Commands;
using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Items.Consumables;
using JmxVsro.GameServer.Objects;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;
using JmxVsro.ServerFramework;

namespace JmxVsro.Tests;

// The item use effects of the leftover sweep (GItemExpendable.cpp, GItemEquip.cpp,
// GItemMonsterCapsule.cpp, UsedItemLimit.cpp): the repair, mutation, character model, static
// avatar, avatar activation / period, resurrection and Hwan items, and the refusals of the pet,
// rent time, instance world, monster capsule and skill items.
internal static partial class GameServerTests
{
    private const int Iu2RepairRef = 7801, Iu2SwordRef = 7802, Iu2MutateRef = 7803, Iu2ArmorARef = 7804, Iu2ArmorBRef = 7805,
        Iu2ModelRef = 7806, Iu2NewCharRef = 7807, Iu2StaticRef = 7808, Iu2AvatarRef = 7809, Iu2PeriodRef = 7810,
        Iu2DevilRef = 7811, Iu2ResurrectRef = 7812, Iu2PetPotionRef = 7813, Iu2PetCureRef = 7814, Iu2PetReviveRef = 7815,
        Iu2RentRef = 7816, Iu2InstanceRef = 7817, Iu2InstancePartyRef = 7818, Iu2CapsuleRef = 7819, Iu2SkillRef = 7820;

    // An equipment reference (TypeID 3-1-tid3-tid4) that may be used, with the test durability.
    private static RefObjItem Iu2Equip(int nID, string codeName, byte btTID3, byte btTID4, RefObjFlags flags) =>
        NoReqLevels(new RefObjItem
        {
            ID = nID, CodeName128 = codeName, ObjName128 = "SN_" + codeName, TypeID = RefTypeID.Pack(0, 0, 3, 1, btTID3, btTID4),
            MaxStack = 1, Dur = EquipDur, Flags = flags,
        });

    public static void ItemUse2()
    {
        if (!HasLocalMapData())
        {
            Console.Write("(skipped: no local data) ");
            return;
        }
        using DiagScope diag = new();
        RefObjItem repair = UseRef(Iu2RepairRef, "ITEM_ETC_REPAIR_TEST", 13, 7);
        RefObjItem sword = Iu2Equip(Iu2SwordRef, "ITEM_CH_SWORD_REPAIR_TEST", 6, 2, RefObjFlags.CanRepair);
        RefObjItem mutate = UseRef(Iu2MutateRef, "ITEM_ETC_MUTATE_TEST", 13, 8, 0, (1, "xxx"));
        RefObjItem armorA = Iu2Equip(Iu2ArmorARef, "ITEM_CH_ARMOR_A_TEST", 1, 1, RefObjFlags.None);
        armorA.OrgObjCodeName128 = "ITEM_CH_ARMOR_B_TEST";
        RefObjItem armorB = Iu2Equip(Iu2ArmorBRef, "ITEM_CH_ARMOR_B_TEST", 1, 1, RefObjFlags.None);
        RefObjItem model = UseRef(Iu2ModelRef, "ITEM_ETC_MODEL_TEST", 13, 9);
        RefObjItem staticAvatar = UseRef(Iu2StaticRef, "ITEM_ETC_STATIC_AVATAR_TEST", 3, 4);
        RefObjItem avatar = Iu2Equip(Iu2AvatarRef, "ITEM_AVATAR_ACTIVATE_TEST", 14, 1, RefObjFlags.CanUse);
        avatar.Params[0].Param = 3600;
        RefObjItem period = UseRef(Iu2PeriodRef, "ITEM_ETC_AVATAR_PERIOD_TEST", 13, 16, 0, (600, "xxx"));
        RefObjItem devil = Iu2Equip(Iu2DevilRef, "ITEM_DEVIL_PERIOD_TEST", 14, 1, RefObjFlags.None);
        RefObjItem resurrect = UseRef(Iu2ResurrectRef, "ITEM_ETC_RESURRECT_TEST", 13, 6, 0, (0, "xxx"), (50, "xxx"), (50, "xxx"));
        RefObjItem petPotion = UseRef(Iu2PetPotionRef, "ITEM_ETC_PET_HP_TEST", 1, 4, 0, (100, "xxx"));
        RefObjItem petCure = UseRef(Iu2PetCureRef, "ITEM_ETC_PET_CURE_TEST", 2, 7);
        RefObjItem petRevive = UseRef(Iu2PetReviveRef, "ITEM_ETC_PET_REVIVE_TEST", 1, 6);
        RefObjItem rent = UseRef(Iu2RentRef, "ITEM_ETC_PET_RENT_TEST", 13, 12, 0, (60, "xxx"));
        RefObjItem instance = UseRef(Iu2InstanceRef, "ITEM_ETC_INSTANCE_TEST", 12, 7, 0, (0, "xxx"), (0, "INS_DEFAULT"), (50, "xxx"), (60, "xxx"));
        RefObjItem instanceParty = UseRef(Iu2InstancePartyRef, "ITEM_ETC_INSTANCE_PARTY_TEST", 12, 7, 0,
                                          (0, "xxx"), (0, "INS_DEFAULT"), (0, "xxx"), (255, "xxx"), (0, "xxx"), (7, "xxx"));
        RefObjItem capsule = NoReqLevels(new RefObjItem
        {
            ID = Iu2CapsuleRef, CodeName128 = "ITEM_ETC_CAPSULE_TEST", TypeID = RefTypeID.Pack(0, 0, 3, 2, 2, 1), MaxStack = 1,
            Flags = RefObjFlags.CanUse,
        });
        capsule.Params[0].Desc = "SKILL_NOT_THERE";
        RefObjItem skillItem = UseRef(Iu2SkillRef, "ITEM_ETC_SKILL_TEST", 13, 1, 0, (999999, "xxx"));
        var (game, services, _, player, source, client, _) = StorageFixture(
            930, "ItemUser",
            [(401, Iu2RepairRef, 3, 13), (402, Iu2SwordRef, 40, 14), (403, Iu2MutateRef, 2, 15), (404, Iu2ArmorARef, 50, 16),
             (405, Iu2ModelRef, 2, 17), (406, Iu2StaticRef, 2, 18), (407, Iu2AvatarRef, 0, 19), (408, Iu2PeriodRef, 2, 20),
             (409, Iu2DevilRef, 0, 21), (410, Iu2ResurrectRef, 3, 22), (411, Iu2PetPotionRef, 3, 23), (412, Iu2PetCureRef, 3, 24),
             (413, Iu2PetReviveRef, 3, 25), (414, Iu2RentRef, 3, 26), (415, Iu2InstanceRef, 3, 27), (416, Iu2InstancePartyRef, 3, 28),
             (417, Iu2CapsuleRef, 0, 29), (418, Iu2SkillRef, 3, 30)],
            repair, sword, mutate, armorA, armorB, model, staticAvatar, avatar, period, devil, resurrect, petPotion, petCure, petRevive,
            rent, instance, instanceParty, capsule, skillItem);
        RefObjChar newChar = new() { ID = Iu2NewCharRef, CodeName128 = "CHAR_CH_WOMAN_TEST", TypeID = RefTypeID.Pack(0, 1, 1, 1, 0, 0) };
        services.RefData.AddRefObj(newChar);
        var rows = CaptureItemRows(services);
        List<string> brutal = [];
        services.Enchant.JobPoster = job =>
        {
            if (job is BrutalQueryJob query)
                brutal.Add(query.Query);
            return true;
        };
        List<OverlapJobLocal> posted = [];
        game.TimedJobPoster = job =>
        {
            posted.Add(job);
            return true;
        };
        const long nNow = 1_700_000_000;
        BSLib.DB.DBTable itemTable = SaveTable(InstanceItem.Table);
        game.UnixNow = () => nNow;

        List<(ushort Opcode, byte[] Payload)> Answers()
        {
            var list = client.Sent.Select(s => ClientMsg(s.Msg)).Select(m => (m.Opcode, m.Payload)).ToList();
            client.Sent.Clear();
            return list;
        }
        List<(ushort Opcode, byte[] Payload)> last = [];
        byte[] Use(byte bySlot, ushort wTypeID, byte[]? extra = null)
        {
            source.Push(UseRequest(bySlot, wTypeID, extra));
            game.PumpCommands(player);
            last = Answers();
            var answers = last.Where(a => a.Opcode == UseItemCommands.MsgUseItemAck).ToList();
            Check(answers.Count == 1, $"one 0xB04C for slot {bySlot}");
            return answers[0].Payload;
        }
        byte[] Ok(byte bySlot, ushort wLeft, ushort wTypeID) => Bytes((byte)1, bySlot, wLeft, wTypeID);
        byte[] Error(ushort wError) => Bytes((byte)2, wError);

        // The repair item (3-3-13-7): the sword of slot 14 gets its maximum durability back
        // (0x3052 {slot, 100}); with nothing to repair 0x1888.
        Check(Use(13, repair.TypeID).SequenceEqual(Ok(13, 2, repair.TypeID)), "repair: used");
        Check(player.Inventory[14]?.Record.Data == 100, "repair: the sword's durability is 100");
        Check(last.Any(a => a.Opcode == PlayerCharacter.MsgItemDurability && a.Payload.SequenceEqual(Bytes((byte)14, 100u))),
              "repair: 0x3052 {14, 100}");
        Check(Use(13, repair.TypeID).SequenceEqual(Error(0x1888)) && player.Inventory[13]?.StockCount == 2, "repair: nothing to repair, 0x1888");

        // The mutation item (3-3-13-8): a bad slot 0x1882, no armour 0x1884; the armour of slot 16
        // becomes the item of its OrgObjCodeName128 (0x3040 {16, 1, RefItemID} and the update).
        Check(Use(15, mutate.TypeID, Bytes((byte)5)).SequenceEqual(Error(0x1882)), "mutation: slot 5, 0x1882");
        Check(Use(15, mutate.TypeID, Bytes((byte)14)).SequenceEqual(Error(0x1884)), "mutation: a sword, 0x1884");
        brutal.Clear();
        Check(Use(15, mutate.TypeID, Bytes((byte)16)).SequenceEqual(Ok(15, 1, mutate.TypeID)), "mutation: used");
        Check(player.Inventory[16]?.Record.RefItemID == Iu2ArmorBRef && player.Inventory[16]?.Record.RefObj == armorB, "mutation: the new reference");
        Check(last.Any(a => a.Opcode == 0x3040 && a.Payload.SequenceEqual(Bytes((byte)16, (byte)1, (uint)Iu2ArmorBRef))), "mutation: 0x3040 {16, 1, RefItemID}");
        Check(brutal is [var mutateSql] && mutateSql == $"UPDATE _ITEMS SET REFITEMID = {Iu2ArmorBRef} WHERE ID64 = 404", "mutation: the brutal query");

        // The character model item (3-3-13-9) {RefObjID, scale}: an unknown model 2; a player model
        // of the race goes to the record, the update, and the teleport state 1 to the own place.
        Check(Use(17, model.TypeID, Bytes(999999u, (byte)0)).SequenceEqual(Error(2)), "model: unknown, 2");
        brutal.Clear();
        Check(Use(17, model.TypeID, Bytes((uint)Iu2NewCharRef, (byte)40)).SequenceEqual(Ok(17, 1, model.TypeID)), "model: used");
        Check(player.Record.RefObjID == Iu2NewCharRef && player.Record.Scale == 40 && player.Ref == newChar
              && (player.Record.Dirty & 0x20) != 0, "model: the record, the reference and the dirty bit 0x20");
        Check(brutal is [var modelSql] && modelSql == $"UPDATE _CHAR SET REFOBJID = {Iu2NewCharRef}, SCALE = 40 WHERE CHARID = 930", "model: the update");
        Check(player.TeleportState == 1 && player.FindTeleportJob() is { Kind: TeleportTargetKind.Home }, "model: teleport state 1, job home");
        player.RemoveTeleportJobForCancel();
        player.ClearTeleportState();

        // The static avatar scroll (3-3-3-4): Param1 becomes the item's RefObjID by a brutal query;
        // a query that is not posted puts the old value back (2).
        InstanceStaticAvatar staticRow = SaveTable(InstanceStaticAvatar.Table).CreateRecord<InstanceStaticAvatar>();
        staticRow.CharID = 930;
        staticRow.Param1 = 5;
        staticRow.ClearAllDirty();
        player.StaticAvatars.Add(staticRow);
        brutal.Clear();
        Check(Use(18, staticAvatar.TypeID).SequenceEqual(Ok(18, 1, staticAvatar.TypeID)) && staticRow.Param1 == Iu2StaticRef
              && brutal.Count == 1 && brutal[0].Contains("_STATICAVATAR"), "static avatar: Param1 and the update");
        services.Enchant.JobPoster = _ => false;
        staticRow.Param1 = 5;
        staticRow.ClearAllDirty();
        Check(Use(18, staticAvatar.TypeID).SequenceEqual(Error(2)) && staticRow.Param1 == 5, "static avatar: not posted, the old value, 2");
        services.Enchant.JobPoster = job =>
        {
            if (job is BrutalQueryJob query)
                brutal.Add(query.Query);
            return true;
        };

        // The avatar activation (3-1-14-1, CGItemEquip::DoJob): Data becomes now + Params[0] by an
        // AvatarSpecialJob of kind 2 that holds the player; its answer logs 0x97 and frees him.
        player.Inventory[19]!.Record.Owner = itemTable;
        posted.Clear();
        Check(Use(19, avatar.TypeID).SequenceEqual(Ok(19, 1, avatar.TypeID)), "avatar activation: used");
        Check(player.Inventory[19]?.Record.Data == (int)(nNow + 3600), "avatar activation: the end time");
        Check(posted is [AvatarSpecialJob { Kind: AvatarSpecialJob.KindActivate } activate] && activate.Query.StartsWith("UPDATE ")
              && player.AsyncQueryPending, "avatar activation: the job, the player held");
        rows.Clear();
        ((AvatarSpecialJob)posted[0]).OnComplete();
        Check(!player.AsyncQueryPending, "avatar activation: the answer frees the player");
        Check(Use(19, avatar.TypeID).SequenceEqual(Error(2)), "avatar activation: an activated item, 2");
        posted.Clear();

        // The avatar period item (3-3-13-16) {slot}: a bad slot 0x1882, another item 3, no period
        // 0x18F8; a valid period grows by Params[0] (0x3078 {2, slot, seconds left}, log 0x99).
        Check(Use(20, period.TypeID, Bytes((byte)2)).SequenceEqual(Error(0x1882)), "avatar period: slot 2, 0x1882");
        Check(Use(20, period.TypeID, Bytes((byte)14)).SequenceEqual(Error(3)), "avatar period: a sword, 3");
        Check(Use(20, period.TypeID, Bytes((byte)21)).SequenceEqual(Error(0x18F8)), "avatar period: no period, 0x18F8");
        InventoryItem devilItem = player.Inventory[21]!;
        devilItem.Record.Owner = itemTable;
        devilItem.Record.Data = (int)(nNow + 100);
        rows.Clear();
        Check(Use(20, period.TypeID, Bytes((byte)21)).SequenceEqual(Ok(20, 1, period.TypeID)), "avatar period: used");
        Check(devilItem.Record.Data == (int)(nNow + 700), "avatar period: the end grows by 600 s");
        Check(last.Any(a => a.Opcode == ItemUse.MsgAvatarPeriod && a.Payload.SequenceEqual(Bytes((byte)2, (byte)21, 700u))), "avatar period: 0x3078 {2, 21, 700}");
        Check(posted is [AvatarSpecialJob { Kind: AvatarSpecialJob.KindPeriod }], "avatar period: the job of kind 1");
        ((AvatarSpecialJob)posted[0]).OnComplete();
        posted.Clear();

        // The resurrection item (3-3-13-6): a living player 6279; a dead one revives, half (Params[2]
        // 50) of the lost experience comes back.
        Check(Use(22, resurrect.TypeID).SequenceEqual(Error(6279)), "resurrection: alive, 6279");
        player.SetLifeState(2);
        player.LostExp = 1000;
        Check(Use(22, resurrect.TypeID).SequenceEqual(Ok(22, 2, resurrect.TypeID)), "resurrection: used");
        Check(player.LifeState == 1 && player.LostExp == 0, "resurrection: alive again, the lost experience cleared");

        // The pet items: a pet potion for an unknown pet 0x1871;
        // the pet cure for an unknown pet 3; the pet revival of slot 0xFF (asserted, 0x1806) and of
        // an empty slot (3); the rent time of slot 5 (3) and of an empty slot (0x18B8).
        Check(Use(23, petPotion.TypeID, Bytes(0x7FFFFFF0u)).SequenceEqual(Error(0x1871)), "pet potion: no pet, 0x1871");
        Check(Use(24, petCure.TypeID, Bytes(0x7FFFFFF0u)).SequenceEqual(Error(3)), "pet cure: no pet, 3");
        Check(Use(25, petRevive.TypeID, Bytes((byte)0xFF)).SequenceEqual(Error(0x1806))
              && diag.Asserts.Contains("CGItemExpendable::UsePetItem: slot 255"), "pet revival: slot 0xFF, asserted, 0x1806");
        Check(Use(25, petRevive.TypeID, Bytes((byte)40)).SequenceEqual(Error(3)), "pet revival: no summon item, 3");
        Check(Use(26, rent.TypeID, Bytes((byte)5)).SequenceEqual(Error(3)), "rent time: slot 5, 3");
        Check(Use(26, rent.TypeID, Bytes((byte)40)).SequenceEqual(Error(0x18B8)), "rent time: no summon item, 0x18B8");
        Check(player.Inventory[23]?.StockCount == 3 && player.Inventory[26]?.StockCount == 3, "pet items: refused, not used");

        // The instance world entry (3-3-12-7): a level outside 50 .. 60 answers 6225; the party
        // item (Params[5] 7, levels 0 .. 255) without a party 6223.
        Check(Use(27, instance.TypeID).SequenceEqual(Error(6225)), "instance world: level, 6225");
        Check(Use(28, instanceParty.TypeID).SequenceEqual(Error(6223)), "instance world: no party master, 6223");

        // The monster capsule (3-2-2) without Data and the skill item of an unknown skill: 2.
        Check(Use(29, capsule.TypeID).SequenceEqual(Error(2)) && player.Inventory[29] != null, "monster capsule: no Data, 2, kept");
        Check(Use(30, skillItem.TypeID).SequenceEqual(Error(2)) && diag.Asserts.Contains("CGItemExpendable::UseMiscItem: skill item"),
              "skill item: unknown skill, asserted, 2");

        // The Hwan helpers of the used item limits: dead 6281, body mode 1 6350, a full count 6206;
        // otherwise the count grows.
        player.SetLifeState(2);
        Check(ItemUse.CheckHwanItem(player) == 6281, "Hwan: dead, 6281");
        player.SetLifeState(1);
        player.SetStateByte(PlayerStateByte.BodyMode, 1);
        Check(ItemUse.CheckHwanItem(player) == 6350, "Hwan: body mode 1, 6350");
        player.SetStateByte(PlayerStateByte.BodyMode, 0);
        player.Record.RemainHwanCount = 5;
        Check(ItemUse.CheckHwanItem(player) == 6206 && ItemUse.CheckHwanItem(null) == 2, "Hwan: full 6206, no player 2");
        player.Record.RemainHwanCount = 1;
        Check(ItemUse.UseHwanItem(player, 2) == 1 && player.Record.RemainHwanCount == 3, "Hwan: used, the count 3");

        // UseResurrection itself: the experience of PK state 2 is halved, the fraction rounds up.
        player.SetLifeState(2);
        player.LostExp = 3;
        player.SetStateByte(PlayerStateByte.PK, 2);
        long nExpBefore = player.Record.ExpOffset;
        Check(ItemUse.UseResurrection(game, player, 10, 50, 0) == 1 && player.LifeState == 1, "UseResurrection: revived");
        Check(player.Record.ExpOffset - nExpBefore == 1, "UseResurrection: 3 x 0.25 = 0.75 rounds up to 1");
        player.SetStateByte(PlayerStateByte.PK, 0);

        // The notes that are left name their systems.
        Check(!diag.Logs.Any(l => l.Contains("Phase")), "no note names a phase");

        // A pet potion with fewer than 4 bytes left answers 0x1811, which disconnects the player
        // (SendUseItemError), as in the original.
        source.Push(UseRequest(23, petPotion.TypeID, Bytes((ushort)1)));
        game.PumpCommands(player);
        Check(diag.Logs.Contains("PC::UseItem error occurred!! [error_code: 6161]"), "pet potion: short request, 0x1811, disconnected");
    }
}
