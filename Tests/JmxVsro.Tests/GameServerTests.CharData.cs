using JmxVsro.BSLib.DB;
using JmxVsro.GameServer;
using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Login;
using JmxVsro.GameServer.Net;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Player;
using JmxVsro.GameServer.Protocol;
using JmxVsro.GameServer.Skills;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;
using JmxVsro.ServerCommon.Util;

namespace JmxVsro.Tests;

// The character data of a player (Phase 2, part 2, step b2): the packed time and move info, the
// item storages, the player taking its loaded data and the 0x3013 packet, byte by byte.
internal static partial class GameServerTests
{
    private static readonly DateTime CharDataNow = new(2026, 12, 25, 10, 30, 15);

    private const int PotionRefID = 5000, SwordRefID = 5001, SummonerRefID = 5002, CubeRefID = 5003, SilkPetRefID = 5004;

    // The reference data of the character data tests: a player, items, skills, a mastery and a
    // collection book theme.
    private static ReferenceData CharDataRefData()
    {
        ReferenceData refData = new();
        refData.AddRefObj(new RefObjChar { ID = 1907, CodeName128 = "CHAR_CH_MAN_ADVENTURER", TypeID = RefTypeID.Pack(0, 1, 1, 1, 0, 0), Speed1 = 16, Speed2 = 50 });
        refData.AddRefObj(new RefObjItem { ID = PotionRefID, CodeName128 = "ITEM_ETC_HP_POTION_01", TypeID = RefTypeID.Pack(0, 0, 3, 3, 1, 1), MaxStack = 50 });
        refData.AddRefObj(NoReqLevels(new RefObjItem { ID = SwordRefID, CodeName128 = "ITEM_CH_SWORD_01_A", TypeID = RefTypeID.Pack(0, 0, 3, 1, 6, 2), MaxStack = 1 }));
        refData.AddRefObj(new RefObjItem { ID = SummonerRefID, CodeName128 = "ITEM_COS_P_RABBIT_SCROLL", TypeID = RefTypeID.Pack(0, 0, 3, 2, 1, 2), MaxStack = 1 });
        RefObjItem cube = new() { ID = CubeRefID, CodeName128 = "ITEM_MALL_MAGIC_CUBE", TypeID = RefTypeID.Pack(0, 0, 3, 2, 3, 1), MaxStack = 1 };
        cube.Params[8].Param = 20;
        refData.AddRefObj(cube);
        refData.AddRefObj(new RefObjChar { ID = SilkPetRefID, CodeName128 = "COS_P_RABBIT", TypeID = RefTypeID.Pack(0, 1, 1, 2, 3, 4) });
        refData.AddSkill(new RefSkill { ReqCastWeapon1 = 0xFF, ReqCastWeapon2 = 0xFF, ID = 100, GroupID = 10, BasicLevel = 1, BasicCode = "SKILL_CH_SWORD_A_01" });
        refData.AddSkill(new RefSkill { ReqCastWeapon1 = 0xFF, ReqCastWeapon2 = 0xFF, ID = 101, GroupID = 10, BasicLevel = 2, BasicCode = "SKILL_CH_SWORD_A_02" });
        refData.AddSkill(new RefSkill { ReqCastWeapon1 = 0xFF, ReqCastWeapon2 = 0xFF, ID = 102, GroupID = 10, BasicLevel = 3, BasicCode = "SKILL_CH_SWORD_A_03" });
        refData.AddSkill(new RefSkill { ReqCastWeapon1 = 0xFF, ReqCastWeapon2 = 0xFF, ID = 200, GroupID = 20, BasicLevel = 1, BasicCode = "SKILL_HIDDEN", UISkillColumn = 0xFF });
        refData.AddSkill(new RefSkill { ReqCastWeapon1 = 0xFF, ReqCastWeapon2 = 0xFF, ID = 900, BasicCode = "SKILL_CH_FORTRESSWEAPON", UISkillColumn = 0xFF });
        refData.AddSkill(new RefSkill { ReqCastWeapon1 = 0xFF, ReqCastWeapon2 = 0xFF, ID = 901, BasicCode = "SKILL_EU_FORTRESSWEAPON", UISkillColumn = 0xFF });
        refData.AddSkillMastery(new RefSkillMastery { ID = 257, Code = "MASTERY_SWORD" });
        // SkillSystem_Initialize asserts without it.
        refData.AddRefObj(new RefObjChar { ID = 1999, CodeName128 = "MOB_AUTOMOB", TypeID = RefTypeID.Pack(0, 1, 1, 2, 1, 0) });
        refData.AddCollectionBookTheme(new RefCollectionBookTheme { ID = 5, CodeName = "THEME_5", CompleteNum = 40 });
        // A quest record is a quest of the player only when the reference data has its quest.
        foreach ((int nID, string codeName) in new[] { (990, "QNO_TEST_990"), (1000, "QNO_TEST_1000"), (1001, "QNO_TEST_1001") })
            refData.AddQuest(new RefQuest { Service = 1, ID = nID, CodeName = codeName });
        return refData;
    }

    private static InstanceItem Item(long nID64, int nRefID, int nData) => new() { ID64 = nID64, RefItemID = nRefID, Data = nData };

    public static void PackedTimeAndMoveInfo()
    {
        using DiagScope diag = new();
        uint dwExpected = 26u | (12u << 6) | (25u << 10) | (10u << 15) | (30u << 20) | (15u << 26);
        Check(PackedDateTime.Pack(CharDataNow) == dwExpected, "packed date: year - 16 of the byte, month, day, hour, minute, second");

        Check(MoveInfo.PackAngle((float)Math.PI) == 32767 && MoveInfo.PackAngle(0f) == 0 && MoveInfo.PackAngle((float)(Math.PI / 2)) == 16383, "packed angles");
        ByteStream stream = new(64);
        MoveInfo.Initial.Write(stream);
        Check(stream.Data.SequenceEqual(new byte[] { 0, 1, 0, 0, 0 }), "initial move: by command, running, no flags, angle 0");
        stream.WritePos = 0;
        new MoveInfo { Type = MoveType.ByDestination, SpeedMode = 0, RegionID = 25000, X = 100, Y = -2, Z = 300 }.Write(stream);
        Check(stream.Data.SequenceEqual(Concat(new byte[] { 1, 0 }, U16(25000), U16(100), U16(0xFFFE), U16(300))), "a field destination in WORDs");
        stream.WritePos = 0;
        new MoveInfo { Type = MoveType.ByDestination, SpeedMode = 1, RegionID = 0x8001, X = 70000, Y = 5, Z = -1 }.Write(stream);
        Check(stream.Data.SequenceEqual(Concat(new byte[] { 1, 1 }, U16(0x8001), U32(70000), U32(5), U32(uint.MaxValue))), "a dungeon destination in DWORDs");
        Check(diag.Asserts.Count == 0, "no asserts");
    }

    public static void ItemStorageLoadAndWrite()
    {
        using DiagScope diag = new();
        ReferenceData refData = CharDataRefData();
        StorageOwner owner = new("Hero", 77, true, RefTypeID.Pack(0, 1, 1, 1, 0, 0));

        // Two potions (no stack, too big a stack), a sword with a binding option and a rent info.
        List<InstanceItem> items = [Item(11, PotionRefID, 0), Item(12, PotionRefID, 99), Item(7, SwordRefID, 0)];
        List<byte> slots = [13, 20, 6];
        InstanceBindingOptionWithItem sworded = new() { nItemDBID = 7, bOptType = 2, nSlot = 0, nOptID = 33 };
        InstanceBindingOptionWithItem other = new() { nItemDBID = 99, bOptType = 2 };
        List<InstanceBindingOptionWithItem> options = [sworded, other];
        InstanceRentItemInfo rent = new() { nItemDBID = 7, nRentType = 1 };
        List<InstanceRentItemInfo> rentInfos = [rent];
        ItemStorage inventory = new(StorageType.Inventory);
        Check(inventory.Load(45, 45, items, slots, options, rentInfos, refData, owner), "load");
        Check(items.Count == 0 && slots.Count == 0 && options.Single() == other && rentInfos.Count == 0, "the records, slots, options and rent info were taken");
        Check(inventory.Size == 45 && inventory.Capacity == 45 && inventory.CountItems() == 3 && inventory.CountItems(0, 9) == 1, "size and counts");
        Check(inventory[13]!.StockCount == 1 && inventory[20]!.StockCount == 50 && inventory[6]!.Record.RentItemInfo == rent, "stacks fixed, rent attached");
        Check(inventory[6]!.Record.BindingOptions[2].Single() == sworded && inventory[6] is not CosSummonerItem, "binding option on its item");
        Check(diag.Logs.SequenceEqual([
            "Stockable Item count is 0!! [StorageType: 0, Slot: 13, CodeName: ITEM_ETC_HP_POTION_01]",
            "Stoackable Item count is exceeded maximum count! [StorageType: 0, Slot: 20, Count: 99, CodeName: ITEM_ETC_HP_POTION_01]",
        ]), "stack logs: " + string.Join(" | ", diag.Logs));

        // Mode 1: the size, the count, then slot + item for every item in slot order.
        ByteStream expected = new(1024);
        expected.WriteByte(45).WriteByte(3);
        foreach (int nSlot in new[] { 6, 13, 20 })
        {
            expected.WriteByte((byte)nSlot);
            inventory[nSlot]!.Record.Write(expected, 1);
        }
        ByteStream written = new(1024);
        inventory.Write(written, 1);
        Check(written.Data.SequenceEqual(expected.Data), "mode 1 bytes");

        // Mode 2: the equipment only (slots 0 .. 8), no slot indexes.
        expected.WritePos = 0;
        expected.WriteByte(45).WriteByte(1);
        inventory[6]!.Record.Write(expected, 2);
        written.WritePos = 0;
        inventory.Write(written, 2);
        Check(written.Data.SequenceEqual(expected.Data), "mode 2 bytes");

        // An empty avatar inventory: its size and a zero count.
        ItemStorage avatar = new(StorageType.AvatarInventory);
        Check(avatar.Load(5, 5, [], [], null, null, refData, owner), "avatar load");
        written.WritePos = 0;
        avatar.Write(written, 1);
        Check(written.Data.SequenceEqual(new byte[] { 5, 0 }), "empty avatar inventory");

        // Failures: more rows than slots, an item past the size, an unknown item.
        diag.Logs.Clear();
        ItemStorage small = new(StorageType.Inventory);
        Check(!small.Load(1, 1, [Item(1, PotionRefID, 1), Item(2, PotionRefID, 1)], [0, 1], null, null, refData, owner) && small.Size == 0, "too many rows");
        Check(diag.Logs.Last() == "OBJDBID[77] (Item RowCnt:2 / Available size:1 / Used Slot size:2)", "row log: " + diag.Logs.Last());
        Check(!new ItemStorage(StorageType.Inventory).Load(45, 45, [Item(1, PotionRefID, 1)], [45], null, null, refData, owner), "past the size");
        Check(diag.Logs.Last() == "[Hero] have items over their Inventory Size", "over size log");
        Check(!new ItemStorage(StorageType.Inventory).Load(45, 45, [Item(1, 424242, 1)], [13], null, null, refData, owner), "unknown item");
        Check(diag.Logs.Last() == "someone about to create unknown object [reference id: 424242]", "unknown item log");
        Check(diag.Asserts.Single() == "CGStorage::Init: more rows than slots", "asserts: " + string.Join(" | ", diag.Asserts));
    }

    // A loaded character: a summoner with a silk pet, a magic cube with two potions, skills,
    // quests, the collection book, the client configuration and the trijob.
    private static CharacterData FullCharData()
    {
        CharacterData data = new()
        {
            Record = new InstancePC
            {
                CharID = 77, RefObjID = 1907, CharName16 = "Hero", NickName16 = "Nick", CurLevel = 20, MaxLevel = 20, HP = 300, MP = 200,
                LatestRegion = 25000, PosX = 1000f, PosY = 10f, PosZ = 900f, WorldID = 1, InventorySize = 45, DailyPK = 3,
                LastLogout = DBTimestamp.FromDateTime(CharDataNow.AddHours(-2)),
            },
            Trijob = new InstanceCharTrijob { CharID = 77, JobType = 1, Level = 2, Exp = 10, Contribution = 20, Reward = 30 },
            ChestInfo = new InstanceChestInfo(),
        };
        data.Items.AddRange([Item(31, SummonerRefID, 31), Item(32, CubeRefID, 0)]);
        data.InventorySlots.AddRange([13, 14]);
        InstanceCOS pet = new() { ID = 31, OwnerCharID = 77, RefCharID = SilkPetRefID, State = 3, CharName = "Bunny" };
        CosData petData = new(pet);
        petData.Items.Add(Item(40, PotionRefID, 5));
        petData.InventorySlots.Add(0);
        data.Cos.Add(petData);
        LinkedStorageData cubeData = new();
        cubeData.Items.AddRange([Item(51, PotionRefID, 7), Item(0, PotionRefID, 2)]);
        cubeData.Slots.AddRange([0, 1]);
        data.LinkedStorages.Add(32, cubeData);
        data.Skills.AddRange([new InstanceSkill { SkillID = 101 }, new InstanceSkill { SkillID = 100 }, new InstanceSkill { SkillID = 200 }]);
        data.Masteries.Add(new InstanceSkillMastery { MasteryID = 257, Level = 5 });
        data.Quests.AddRange([new InstanceQuest { QuestID = 1000, Status = 5 }, new InstanceQuest { QuestID = 1001, Status = 1, AchievementCount = 2 }]);
        data.CollectionBook.AddRange([new InstanceCollectionBook { ThemeID = 5, SlotIndex = 1 }, new InstanceCollectionBook { ThemeID = 5, SlotIndex = 33 }]);
        data.ClientConfigs.AddRange([
            new InstanceClientConfig { ConfigType = 0, Data = 7 },
            new InstanceClientConfig { ConfigType = 1, SlotSeq = 0, SlotType = 1, Data = 100 },
            new InstanceClientConfig { ConfigType = 1, SlotSeq = 1 },
            new InstanceClientConfig { ConfigType = 11, Data = 500 },
            new InstanceClientConfig { ConfigType = 14, Data = 3 },
        ]);
        return data;
    }

    private static GameServices CharDataServices(ReferenceData refData)
    {
        GameServices services = new(new ShardDb { Mode = ShardDb.GameServerMode }, refData);
        services.Game.LocalNow = () => CharDataNow;
        UseTestQuests(services.Game);
        return services;
    }

    public static void PlayerLoadAndCharDataPacket()
    {
        using DiagScope diag = new();
        ReferenceData refData = CharDataRefData();
        GameServices services = CharDataServices(refData);
        Game game = services.Game;
        CharacterData data = FullCharData();
        CosData petData = data.Cos[0];

        PlayerCharacter? created = game.CreatePlayer(600, data);
        Check(created != null, "created: " + string.Join(" | ", diag.Logs));
        PlayerCharacter player = created!;
        Check(data.Items.Count == 0 && data.Cos.Count == 0 && data.LinkedStorages.Count == 0 && data.Skills.Count == 0 && data.ChestInfo == null, "the data was taken");

        // The inventory: the summoner took its COS (bit 1 cleared: a silk pet without rent time), the cube its storage.
        CosSummonerItem summoner = (CosSummonerItem)player.Inventory[13]!;
        StorageItem cubeItem = (StorageItem)player.Inventory[14]!;
        Check(summoner.Cos == petData && petData.Record.State == 1 && petData.Items.Count == 0 && player.CosMgr.PetData.Count == 0, "summoner and its COS");
        Check(cubeItem.Storage is { Type: StorageType.LinkedStorage, Size: 20 } && cubeItem.CountStoredItems() == 7, "cube storage (only items with an ID64 count)");
        Check(player.Skills.MasteryList.SequenceEqual([257u]) && player.Skills.SkillList.SequenceEqual([101u]) && player.Skills.Skills.ContainsKey(900), "skills: top learned level, granted siege skill");
        Check(player.CollectionBook.Themes[5].SequenceEqual([1u, 1u]), "collection book bits");
        Check(player.WalkSpeed == 16f && player.RunSpeed == 50f && player.Param140 == 100f && player.Record.DailyPK == 3, "speeds; same-day daily PK kept");
        Check(player.JobState == 4 && player.PKState == 0 && player.Move.Type == MoveType.ByCommand && MathF.Abs(MathF.Sin(player.Move.Angle - player.Angle)) < 1e-4f && MathF.Cos(player.Move.Angle - player.Angle) > 0f, "states and move");

        // The client: blocked whisperers and package flags, then the packet.
        RecordingLink link = new();
        GameUserInfo info = UserInfo(600, 77);
        player.AttachCommandSource(new CommandSource(player, info, 0), link);
        player.BlockedWhisperers.Add("Zed");
        player.BlockedWhisperers.Add("Amy");
        game.PackageFlags.Set(9, 1);
        game.PackageFlags.Set(4, 0);
        player.PrepareEnterWorld(game.PlayerDataBuffer, CharDataNow, game.PackageFlags);

        List<(uint Client, ushort Opcode, byte[] Payload)> sent = link.Sent.Select(s => ClientMsg(s.Msg)).ToList();
        Check(sent.Count >= 3 && sent[0].Opcode == GameOpcodes.CharDataStart && sent[^1].Opcode == GameOpcodes.CharDataEnd
              && sent[0].Payload.Length == 0 && sent[^1].Payload.Length == 0, "0x34A5, the parts, 0x34A6");
        Check(sent.Skip(1).SkipLast(1).All(m => m.Opcode == GameOpcodes.CharData && m.Client == TestClientID), "0x3013 parts");
        byte[] packet = sent.Skip(1).SkipLast(1).SelectMany(m => m.Payload).ToArray();

        ByteStream e = new(4096);
        e.WriteDword(PackedDateTime.Pack(CharDataNow));
        player.Record.Write(e, 1);
        e.WriteByte(0);                                          // free battle team
        e.WriteByte(45).WriteByte(2);                            // inventory
        e.WriteByte(13);
        summoner.Record.Write(e, 1);
        e.WriteByte(3).WriteDword(SilkPetRefID).WriteString("Bunny").WriteDword(0).WriteByte(0);
        e.WriteByte(14);
        cubeItem.Record.Write(e, 1);
        e.WriteDword(7);
        e.WriteByte(5).WriteByte(0);                             // avatar inventory
        e.WriteByte(0).WriteByte(1).WriteDword(257).WriteByte(5).WriteByte(2);
        e.WriteByte(0).WriteByte(1).WriteDword(101).WriteByte(1).WriteByte(2);
        e.WriteWord(1).WriteDword(1000);                         // finished quests
        e.WriteByte(1).WriteDword(1001).WriteByte(2).WriteByte(0).WriteByte(8).WriteByte(1);
        e.WriteByte(0);                                          // spots
        e.WriteDword(1).WriteDword(5).WriteDword(0).WriteDword(1).WriteDword(5).WriteDword(1).WriteDword(1);
        float fAngle = player.Angle < 0 ? (float)(player.Angle + 2 * Math.PI) : player.Angle;
        e.WriteDword(player.GameID).WriteWord(25000).Write(1000f).Write(10f).Write(900f).WriteWord(MoveInfo.PackAngle(fAngle));
        e.WriteByte(0).WriteByte(1).WriteByte(0).WriteWord(MoveInfo.PackAngle(player.Move.Angle));
        e.WriteByte(0).WriteByte(0).WriteByte(0).WriteByte(0).Write(16f).Write(50f).Write(100f).WriteByte(0);
        e.WriteString("Hero").WriteString("Nick");
        e.WriteByte(1).WriteByte(2).WriteDword(10).WriteDword(20).WriteDword(30);
        e.WriteByte(0).WriteByte(0).WriteByte(0).WriteByte(0xFF);
        e.WriteInt64(0).WriteDword(600).WriteByte(0);            // QEVENT_GUIDE, JID, flags (byte +0x16 is 6)
        e.WriteByte(7).WriteByte(1).WriteByte(0).WriteByte(1).WriteDword(100).WriteWord(500).WriteWord(0).WriteWord(0).WriteByte(3);
        e.WriteByte(2).WriteString("Amy").WriteString("Zed");
        e.WriteWord(1).WriteWord(1);
        e.WriteByte(1).WriteDword(9);
        Check(packet.SequenceEqual(e.Data.ToArray()), $"0x3013 bytes ({packet.Length} vs {e.WritePos}), first difference at {FirstDifference(packet, e.Data.ToArray())}");
        Check(diag.Asserts.Count == 0 && diag.Logs.Count == 0, "no asserts or logs: " + string.Join(" | ", diag.Asserts.Concat(diag.Logs)));
    }

    public static void PlayerLoadFailures()
    {
        using DiagScope diag = new();
        ReferenceData refData = CharDataRefData();
        Game game = CharDataServices(refData).Game;

        // An unknown mastery fails the load; the game ID goes back.
        CharacterData data = FullCharData();
        data.Masteries.Add(new InstanceSkillMastery { MasteryID = 999 });
        Check(game.CreatePlayer(601, data) == null && game.ObjectIds.Count == 0, "unknown mastery");
        Check(diag.Asserts.Last() == "CGCharSkillBlock::LoadPCSkills: unknown mastery", "mastery assert");

        // No trijob, no chest information.
        data = FullCharData();
        data.Trijob = null;
        Check(game.CreatePlayer(602, data) == null, "no trijob");
        data = FullCharData();
        data.ChestInfo = null;
        Check(game.CreatePlayer(603, data) == null, "no chest information");

        // Logged fixes: a negative ExpOffset, a PK count without a penalty, a new day, an unknown skill,
        // a COS no item took, an unknown config type, a theme slot past its count.
        diag.Logs.Clear();
        diag.Asserts.Clear();
        data = FullCharData();
        data.Record!.ExpOffset = -5;
        data.Record.TotalPK = 2;
        data.Record.LastLogout = DBTimestamp.FromDateTime(CharDataNow.AddDays(-1));
        data.Skills.Add(new InstanceSkill { SkillID = 4242 });
        data.Cos.Add(new CosData(new InstanceCOS { ID = 88, RefCharID = SilkPetRefID }));
        data.ClientConfigs.Add(new InstanceClientConfig { ConfigType = 9 });
        data.CollectionBook.Add(new InstanceCollectionBook { ThemeID = 5, SlotIndex = 41 });
        PlayerCharacter? player = game.CreatePlayer(604, data);
        Check(player != null && player.Record.ExpOffset == 0 && player.Record.PKPenaltyPoint == 1 && player.PKState == 2 && player.Record.DailyPK == 0, "fixed values");
        Check(diag.Logs.SequenceEqual([
            "Hero: PC::Create() ExpOffset is minus!!!!: ExpOffset: -5 [CurLvl: 20, MaxLvl: 20]",
            "PC learned skill reference is not exists!!! RefSkill ID[4242] CharID[77]",
            "SlotIndex is larger than ReferenceData. Why have this Data? ThemeID : 5, SlotIndex : 41 Character : Hero",
            "Unhandled ConfigType was detected!!! (9)",
            "Not Engaged COS Data is exists!! ID[88]",
            "kek! Penalty ( record empty ) -_-; [ID: Hero]",
        ]), "logs: " + string.Join(" | ", diag.Logs));
        Check(diag.Asserts.SequenceEqual(["CPCClientConfig::Load: config type", "CGStorageOP::RefreshEngagedCOSItem: COS not engaged"]),
            "asserts: " + string.Join(" | ", diag.Asserts));

        // A called pet with rent time left is called again.
        diag.Logs.Clear();
        diag.Asserts.Clear();
        data = FullCharData();
        data.Cos[0].Record.RentEndTime = DBTimestamp.FromDateTime(DateTime.Now.AddDays(3));
        player = game.CreatePlayer(605, data);
        Check(player != null && player.CosMgr.PetData.Values.Single().Record.ID == 31 && player.CosMgr.PetData[31].Record.State == 3 && player.CosMgr.PetData[31].Items.Count == 1, "pet to call again");
        Check(diag.Asserts.Count == 0 && diag.Logs.Count == 0, "no asserts or logs: " + string.Join(" | ", diag.Asserts.Concat(diag.Logs)));
    }

    private static byte[] U16(int nValue) => BitConverter.GetBytes(unchecked((ushort)nValue));
    private static byte[] U32(uint dwValue) => BitConverter.GetBytes(dwValue);
    private static byte[] Concat(params byte[][] parts) => parts.SelectMany(p => p).ToArray();

    private static int FirstDifference(byte[] a, byte[] b)
    {
        int n = Math.Min(a.Length, b.Length);
        for (int i = 0; i < n; ++i)
        {
            if (a[i] != b[i])
                return i;
        }
        return a.Length == b.Length ? -1 : n;
    }
}
