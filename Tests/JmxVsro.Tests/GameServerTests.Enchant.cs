using JmxVsro.BSLib.DB;
using JmxVsro.BSNet;
using JmxVsro.GameServer;
using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Items.Enchant;
using JmxVsro.GameServer.Net;
using JmxVsro.GameServer.Objects;
using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Reference;
using JmxVsro.ServerCommon.Util;
using static JmxVsro.Tests.ServerCommonTests;

namespace JmxVsro.Tests;

// Phase 3 enchanting: the reinforcement 0x7150, the stones 0x7151, the sockets 0x716A and the
// avatar bless 0x74A9, their tick steps, database jobs, answers and item log rows.
internal static partial class GameServerTests
{
    private const int EnchantElixirRef = 7101, EnchantMagicStoneRef = 7102, EnchantSocketMakerRef = 7103,
        EnchantSocketStoneRef = 7104, EnchantSocketEraserRef = 7105, EnchantAvatarRef = 7106, EnchantAttrStoneRef = 7107;
    private const ushort EnchantLuckOptID = 50, EnchantSocketOptID = 51, EnchantAvatarOptID = 52;
    private const uint EnchantSocketGroup = 500;

    // The storage fixture with the enchant services of a test: the rolls from the queue, the jobs
    // run at once (brutal queries, binding options), the inventory saves recorded.
    private sealed class EnchantHarness
    {
        public required Game Game;
        public required GameServices Services;
        public required FakeShardQueries Db;
        public required PlayerCharacter Player;
        public required CommandSource Source;
        public required RecordingLink Client;
        public readonly Queue<int> Rolls = new();
        public readonly List<int> Saves = [];
        public List<GameServer.Logging.ItemLogEntry> Rows = [];

        public void Send(ushort wOpcode, params object[] values)
        {
            Msg msg = new(wOpcode);
            foreach (object value in values)
            {
                if (value is string text)
                    msg.WriteString(text);
                else
                    msg.WriteBytes(Bytes(value));
            }
            msg.ReadPos = Msg.HeaderSize;
            Source.Push(msg);
            Game.PumpCommands(Player);
        }

        public List<(ushort Opcode, byte[] Payload)> Answers()
        {
            var list = Client.Sent.Select(s => ClientMsg(s.Msg)).Select(m => (m.Opcode, m.Payload)).ToList();
            Client.Sent.Clear();
            return list;
        }

        // Exactly one answer, of the opcode and payload; the answers seen are kept for the message.
        public string LastDump { get; private set; } = string.Empty;

        public bool AnswerIs(ushort wOpcode, byte[] payload)
        {
            var answers = Answers();
            LastDump = ": " + EnchantDump(answers);
            return answers.Count == 1 && answers[0].Opcode == wOpcode && answers[0].Payload.SequenceEqual(payload);
        }

        public List<string> Statements()
        {
            List<string> list = [.. Db.Statements];
            Db.Statements.Clear();
            return list;
        }

        // The four ticks of a make-stuff job: the step runs at the fourth.
        public void Ticks(int nCount = 4)
        {
            for (int i = 0; i < nCount; ++i)
                Player.TickMakeStuff();
        }
    }

    private static EnchantHarness EnchantFixture(uint dwJID, (long ID64, int Ref, int Data, byte Slot)[] items, params RefObjItem[] refs)
    {
        var (game, services, db, player, source, client, _) = StorageFixture(dwJID, "Alchemist", items, refs);
        EnchantHarness h = new() { Game = game, Services = services, Db = db, Player = player, Source = source, Client = client };
        services.Enchant.Rand = () => h.Rolls.Count > 0 ? h.Rolls.Dequeue() : 0;
        services.Enchant.JobPoster = job =>
        {
            if (job.Prepare() && job.Execute())
                job.OnComplete();
            else
                job.OnFail();
            return true;
        };
        services.Enchant.SaveJobPoster = (_, nMask) =>
        {
            h.Saves.Add(nMask);
            return 1;
        };
        // _Bind_Option_Manager: return value 0, the slot as it was.
        db.ParamsResult = (_, parameters) =>
        {
            parameters[0].Value = 0;
            return 0;
        };
        // The item records get the _Items table and lose their dirty bits, as the loader leaves them.
        OwnSaveRecords(player);
        h.Rows = CaptureItemRows(services);
        return h;
    }

    // An equipment / item reference with its parameters (index, Param, Desc).
    private static RefObjItem EnchantItem(int nID, string codeName, ushort wTypeID, byte byItemClass = 0, byte byMaxMagicOpt = 0,
                                          int nMaxStack = 1, params (int Index, int Param, string Desc)[] parameters)
    {
        RefObjItem item = NoReqLevels(new RefObjItem
        {
            ID = nID, CodeName128 = codeName, ObjName128 = "SN_" + codeName, TypeID = wTypeID, MaxStack = nMaxStack, ReqGender = 2,
            Dur = EquipDur, ItemClass = byItemClass, MaxMagicOptCount = byMaxMagicOpt,
        });
        foreach (var (nIndex, nParam, strDesc) in parameters)
        {
            item.Params[nIndex].Param = nParam;
            item.Params[nIndex].Desc = strDesc;
        }
        return item;
    }

    // A _RefMagicOpt row (as ServerCommonTests' rows): one available item group.
    private static DBRow EnchantMagicOptRow(int nID, string strName, int nMLevel, int nCode, string strAvail)
    {
        List<DBCell> cells = [RI(1), RI(nID), RS(strName), RS("+"), RI(nMLevel), RF(0.5), RI(3)];
        for (int i = 0; i < 16; ++i)
            // Six values 1, 2, 3 (Param2 .. Param3); a range code ('luca') gets the range 1 .. 1 (Param3, Param4).
            cells.Add(RI(nCode == 0x6C756361
                ? i switch { 0 => nCode, 2 => 1, 3 => 1, _ => 0 }
                : i switch { 0 => nCode, 1 => 0x00010002, 2 => 0x00030000, _ => 0 }));
        for (int i = 0; i < 6; ++i)
            cells.Add(RI(0));
        for (int i = 0; i < 10; ++i)
        {
            cells.Add(RS(i == 0 ? strAvail : "xxx"));
            cells.Add(RI(0));
        }
        return DBRow.FromValues([.. cells]);
    }

    // The magic options of the tests: 'luck' for weapons (the magic stone), a socket option and an
    // avatar option ('luca', of the bless code list), and the socket stone's group.
    private static void AddEnchantMagicOpts(ReferenceData data)
    {
        RefTableEntry options = RefEntry(RefTableSlot.MagicOpt,
            EnchantMagicOptRow(EnchantLuckOptID, "MATTR_LUCK", 1, 0x6C75636B, "weapon"),
            EnchantMagicOptRow(EnchantSocketOptID, "MATTR_SOCKET_TEST", 2, 0x00737472, "weapon"),
            EnchantMagicOptRow(EnchantAvatarOptID, "MATTR_AVATAR_LUCK", 1, 0x6C756361, "avatar"));
        data.MagicOpt.BuildMagicOptTable(options.Rows, data);
        Check(data.BuildAllTables(RefSlots((RefTableSlot.MagicOptGroup, RefEntry(RefTableSlot.MagicOptGroup,
            DBRow.FromValues(RI(1), RI(EnchantSocketGroup), RI(1), RS("MATTR_SOCKET_TEST"), RI(EnchantSocketOptID), RI(2), RI(0), RI(0), RS(""), RI(0), RS("")))))),
            "magic option group");
    }

    // The item data of an answer (CGItem::WriteToStream mode 1).
    private static string EnchantDump(IEnumerable<(ushort Opcode, byte[] Payload)> answers)
        => string.Join(" | ", answers.Select(a => $"{a.Opcode:X4} {Convert.ToHexString(a.Payload)}"));

    private static byte[] EnchantItemData(InventoryItem item)
    {
        ByteStream stream = new(0x1000);
        item.Write(stream, 1);
        return stream.Data.ToArray();
    }

    public static void EnchantReinforcement()
    {
        if (!HasLocalMapData())
        {
            Console.Write("(skipped: no local data) ");
            return;
        }
        using DiagScope diag = new();
        // The elixir fits weapons (TID3 6 in the high byte of Params[0]); its ratio is 100 at plus 0 and 50 at plus 1 (the bytes of Params[1], high first).
        RefObjItem elixir = EnchantItem(EnchantElixirRef, "ITEM_ETC_ARCHEMY_REINFORCE_RECIPE_WEAPON_A", RefTypeID.Pack(0, 0, 3, 3, 10, 1),
                                        nMaxStack: 50, parameters: [(0, 0x06000000, "xxx"), (1, 0x64326464, "xxx")]);
        EnchantHarness h = EnchantFixture(1100, [(301, StorageSwordRef, 100, 13), (302, EnchantElixirRef, 3, 14)], elixir);
        PlayerCharacter player = h.Player;
        InventoryItem sword = player.Inventory[13]!;

        // The request prepares the job: state 2, nothing answered yet.
        h.Send(0x7150, (byte)2, (byte)3, (byte)2, (byte)13, (byte)14);
        Check(h.Answers().Count == 0 && player.MakeStuff.Active == 1 && player.MakeStuff.Kind == 3 && player.State[PlayerStateByte.State14] == 2,
              "reinforce: prepared");
        // The step at the fourth tick: success (roll 0 < 100), plus 1, the UPDATE, the elixir stack 3 -> 2.
        h.Rolls.Enqueue(0);
        h.Ticks(3);
        Check(h.Answers().Count == 0 && sword.Record.OptLevel == 0, "reinforce: not before the third tick");
        h.Ticks(1);
        var answers = h.Answers();
        Check(sword.Record.OptLevel == 1, "reinforce: plus 1");
        Check(answers.Count == 2 && answers[1].Opcode == 0xB150
              && answers[1].Payload.SequenceEqual((byte[])[1, 2, 1, 13, .. EnchantItemData(sword)]), "reinforce: 0x3040 of the elixir, then 0xB150 {1, 2, 1, slot, item}: " + EnchantDump(answers));
        Check(answers[0].Opcode == 0x3040 && answers[0].Payload.SequenceEqual(Bytes((byte)14, (byte)8, (ushort)2)),
              "reinforce: elixir stack 0x3040 {14, 8, 2}");
        Check(player.Inventory[14]?.StockCount == 2 && h.Saves.SequenceEqual([0x40]), "reinforce: partial stack saved (mask 0x40)");
        var statements = h.Statements();
        Check(statements.Count == 1 && statements[0].StartsWith("EXEC UPDATE", StringComparison.Ordinal) && statements[0].Contains("301"),
              "reinforce: the brutal UPDATE of the item: " + string.Join(" | ", statements));
        Check(player.MakeStuff.Active == 0 && player.State[PlayerStateByte.State14] == 0, "reinforce: job done, state 0");
        Check(h.Rows.Count == 1 && h.Rows[0] is { Operation: 0x5A, From: 13, To: 0xFF } row && row.Data == (1u << 16) && row.RefItemID == StorageSwordRef,
              "reinforce: logged 0x5A (plus before | after << 16)");

        // A failed roll at plus 1: the plus goes back to 0 (flags 8), the item is kept.
        h.Rows.Clear();
        h.Send(0x7150, (byte)2, (byte)3, (byte)2, (byte)13, (byte)14);
        h.Rolls.Enqueue(99);
        h.Ticks();
        answers = h.Answers();
        Check(sword.Record.OptLevel == 0 && answers[^1].Opcode == 0xB150
              && answers[^1].Payload.SequenceEqual((byte[])[1, 2, 0, 13, 0, .. EnchantItemData(sword)]), "reinforce failed: {1, 2, 0, slot, 0, item}: " + EnchantDump(answers));
        Check(h.Rows.Count == 1 && h.Rows[0] is { Operation: 0x5B, Dw64: 8 }, "reinforce failed: logged 0x5B with the flags 8");

        // The last elixir: a whole stack goes with the storage update 0x0F.
        player.Inventory[14]!.StockCount = 1;
        h.Statements();
        h.Rows.Clear();
        h.Send(0x7150, (byte)2, (byte)3, (byte)2, (byte)13, (byte)14);
        h.Rolls.Enqueue(0);
        h.Ticks();
        answers = h.Answers();
        Check(player.Inventory[14] == null && answers.Any(a => a.Opcode == 0xB034 && a.Payload.SequenceEqual(Bytes((byte)1, (byte)0x0F, (byte)14, (byte)4))),
              "reinforce: the last elixir deleted (0xB034 {1, 0x0F, 14, 4})");
        Check(h.Statements().Any(s => s == $"STRG {{?=CALL _STRG_DEL_ITEM (15, {player.CharID},14, 0)}}"), "reinforce: _STRG_DEL_ITEM");
        Check(h.Rows.Any(r => r is { Operation: 41, From: 14 } && r.RefItemID == EnchantElixirRef && r.Data == (1u << 16 | 4)),
              "reinforce: the deletion logged (41, the reference ID, count | By08)");

        // Refusals: a cancel before the step answers {1, 1}; an empty slot 3; a potion is no target.
        h.Send(0x7150, (byte)2, (byte)3, (byte)1, (byte)13);
        h.Send(0x7150, (byte)1);
        Check(h.AnswerIs(0xB150, new byte[] { 1, 1 }) && player.MakeStuff.Active == 0, "cancel: {1, 1}" + h.LastDump);
        h.Send(0x7150, (byte)2, (byte)3, (byte)1, (byte)20);
        Check(h.AnswerIs(0xB150, Bytes((byte)2, (ushort)3)), "empty slot: {2, 3}" + h.LastDump);
        h.Send(0x7150, (byte)2, (byte)3, (byte)0);
        Check(h.AnswerIs(0xB150, Bytes((byte)2, (ushort)0x5413)), "no count: 0x5413" + h.LastDump);
        h.Send(0x7150, (byte)2, (byte)3, (byte)1, (byte)5);
        Check(h.AnswerIs(0xB150, Bytes((byte)2, (ushort)0x5414)), "equipment slot: 0x5414" + h.LastDump);
        // The step without the elixir: CheckItems answers 0x5407 at the tick.
        h.Send(0x7150, (byte)2, (byte)3, (byte)1, (byte)13);
        h.Ticks();
        Check(h.AnswerIs(0xB150, Bytes((byte)2, (ushort)0x5407)) && player.MakeStuff.Active == 0, "no elixir: 0x5407" + h.LastDump);

        Check(diag.Asserts.All(a => a.Contains("PC_TRIJOB_BLOCK::WriteToStream")), "no asserts: " + string.Join("; ", diag.Asserts));
    }

    public static void EnchantStones()
    {
        if (!HasLocalMapData())
        {
            Console.Write("(skipped: no local data) ");
            return;
        }
        using DiagScope diag = new();
        RefObjItem stone = EnchantItem(EnchantMagicStoneRef, "ITEM_ETC_ARCHEMY_MAGICSTONE_LUCK_01", RefTypeID.Pack(0, 0, 3, 3, 11, 1), nMaxStack: 50,
                                       parameters: [(0, 1, "MATTR_LUCK"), (3, 100, "xxx")]);
        RefObjItem attr = EnchantItem(EnchantAttrStoneRef, "ITEM_ETC_ARCHEMY_ATTRSTONE_HR_01", RefTypeID.Pack(0, 0, 3, 3, 11, 2), nMaxStack: 50,
                                      parameters: [(0, 1, "NATTR_HR"), (3, 100, "weapon")]);
        EnchantHarness h = EnchantFixture(1101, [(311, StorageSwordRef, 100, 13), (312, EnchantMagicStoneRef, 1, 14), (313, EnchantMagicStoneRef, 1, 15),
                                                 (314, EnchantAttrStoneRef, 1, 16)], stone, attr);
        AddEnchantMagicOpts(h.Services.RefData);
        RefObjItem swordRef = (RefObjItem)h.Services.RefData.FindRefObj(StorageSwordRef)!;
        swordRef.ItemClass = 1;
        swordRef.MaxMagicOptCount = 2;
        PlayerCharacter player = h.Player;
        InventoryItem sword = player.Inventory[13]!;

        // A magic stone: 'luck' 1 added (the success roll 0, the assimilation roll 50 above the stone's plus 0).
        h.Send(0x7151, (byte)2, (byte)4, (byte)2, (byte)13, (byte)14);
        h.Rolls.Enqueue(0);
        h.Rolls.Enqueue(50);
        h.Ticks();
        var answers = h.Answers();
        Check(sword.Record.MagParamNum == 1 && sword.Record.GetMagParam(0) == ((1L << 32) | EnchantLuckOptID), "magic stone: 'luck' 1 added");
        Check(answers.Count >= 1 && answers[^1].Opcode == 0xB151 && answers[^1].Payload.SequenceEqual((byte[])[1, 2, 1, 13, .. EnchantItemData(sword)]),
              "magic stone: 0xB151 {1, 2, 1, slot, item}: " + EnchantDump(answers));
        Check(player.Inventory[14] == null, "magic stone: consumed");
        Check(h.Rows.Any(r => r is { Operation: 0x82, From: 13 } && r.Data == 0x00040001), "magic stone: logged 0x82 (new 1, old 0, code index 4)");
        Check(h.Statements().Any(s => s.StartsWith("EXEC UPDATE", StringComparison.Ordinal)), "magic stone: the brutal UPDATE");

        // At 6 the counter is full: 0x5422.
        sword.Record.SetMagParam(0, (6L << 32) | EnchantLuckOptID);
        h.Send(0x7151, (byte)2, (byte)4, (byte)2, (byte)13, (byte)15);
        h.Rolls.Enqueue(0);
        h.Ticks();
        Check(h.AnswerIs(0xB151, Bytes((byte)2, (ushort)0x5422)) && player.Inventory[15] != null, "magic stone: full counter 0x5422" + h.LastDump);

        // An attribute stone (HR of a weapon, index 3): the variance from the rolls (capacity 2 and
        // four rolls of 5: tier 2 -> 43 * 31 / 100 = 13), logged 0x85; the assimilation roll 50 is
        // above the stone's plus.
        h.Rows.Clear();
        h.Send(0x7151, (byte)2, (byte)5, (byte)2, (byte)13, (byte)16);
        foreach (int nRoll in new[] { 0, 5, 5, 5, 5, 50 })
            h.Rolls.Enqueue(nRoll);
        h.Ticks();
        answers = h.Answers();
        Check(((sword.Record.Variance >> 15) & 0x1F) == 13, "attribute stone: HR variance 13: " + sword.Record.Variance);
        Check(answers.Count >= 1 && answers[^1].Opcode == 0xB151 && answers[^1].Payload[2] == 1, "attribute stone: success");
        Check(h.Rows.Any(r => r is { Operation: 0x85, From: 13, To: 3 }), "attribute stone: logged 0x85");

        Check(diag.Asserts.All(a => a.Contains("PC_TRIJOB_BLOCK::WriteToStream")), "no asserts: " + string.Join("; ", diag.Asserts));
    }

    public static void EnchantSockets()
    {
        if (!HasLocalMapData())
        {
            Console.Write("(skipped: no local data) ");
            return;
        }
        using DiagScope diag = new();
        RefObjItem maker = EnchantItem(EnchantSocketMakerRef, "ITEM_ETC_SOCKET_MAKER", RefTypeID.Pack(0, 0, 3, 3, 11, 10), nMaxStack: 50);
        RefObjItem socketStone = EnchantItem(EnchantSocketStoneRef, "ITEM_ETC_SOCKET_STONE", RefTypeID.Pack(0, 0, 3, 3, 11, 8), nMaxStack: 50,
                                             parameters: [(0, (int)EnchantSocketGroup, "xxx"), (1, 1, "xxx")]);
        RefObjItem eraser = EnchantItem(EnchantSocketEraserRef, "ITEM_ETC_SOCKET_ERASER", RefTypeID.Pack(0, 0, 3, 3, 11, 9), nMaxStack: 50);
        EnchantHarness h = EnchantFixture(1102, [(321, StorageSwordRef, 100, 13), (322, EnchantSocketMakerRef, 2, 14), (323, EnchantSocketStoneRef, 1, 15),
                                                 (324, EnchantSocketEraserRef, 1, 16)], maker, socketStone, eraser);
        AddEnchantMagicOpts(h.Services.RefData);
        RefObjItem swordRef = (RefObjItem)h.Services.RefData.FindRefObj(StorageSwordRef)!;
        swordRef.ItemClass = 1;
        swordRef.Params[19].Param = 2;
        PlayerCharacter player = h.Player;
        InventoryItem sword = player.Inventory[13]!;

        // A new socket 0 at once: the binding option job (kind 0), {1, 3, slot, item}, the maker stack 2 -> 1.
        h.Send(0x716A, (byte)3, (byte)8, (byte)13, (byte)0);
        var answers = h.Answers();
        Check(sword.GetSocketState(0) == 1 && sword.GetBindingOption1() == 1, "socket made");
        Check(answers.Count == 2 && answers[1].Opcode == 0xB16A && answers[1].Payload.SequenceEqual((byte[])[1, 3, 13, .. EnchantItemData(sword)]),
              "socket made: {1, 3, slot, item}: " + EnchantDump(answers));
        Check(answers[0].Opcode == 0x3040 && player.Inventory[14]?.StockCount == 1, "socket made: the maker stack 2 -> 1");
        Check(h.Statements().SequenceEqual(["PARAMS {?=CALL _Bind_Option_Manager (0, 321, 1, ?, 0, 0, 0, 0, 0)}"]), "socket made: _Bind_Option_Manager kind 0");
        Check(!player.AsyncQueryPending, "socket made: the async flag cleared by the job");
        Check(h.Rows.Count == 1 && h.Rows[0] is { Operation: 0x9F, From: 14, To: 13, Description: "Remain hole :(1/2)" } made && made.Data == 1
              && made.RefItemID == EnchantSocketMakerRef, "socket made: logged 0x9F kind 1: " + (h.Rows.Count > 0 ? h.Rows[0].Description : "none"));

        // The same socket again: 0x6C0B.
        h.Send(0x716A, (byte)3, (byte)8, (byte)13, (byte)0);
        Check(h.AnswerIs(0xB16A, Bytes((byte)2, (byte)3, (ushort)0x6C0B)), "socket exists: {2, 3, 0x6C0B}" + h.LastDump);

        // A stone into socket 0: prepared, then the tick step (the group's only row, rolls 0).
        h.Rows.Clear();
        h.Send(0x716A, (byte)2, (byte)9, (byte)13, (byte)15, (byte)0);
        Check(h.Answers().Count == 0 && player.MakeStuff is { Active: 1, Kind: 9, Socket: 0 }, "socket insert: prepared");
        h.Ticks();
        answers = h.Answers();
        Check(sword.GetSocketState(0) == 2 && sword.Record.FindBindingOption(0) is { nOptID: EnchantSocketOptID, nOptLvl: 2, nParam1: EnchantSocketStoneRef },
              "socket insert: the option of the group");
        Check(answers.Count >= 1 && answers[^1].Opcode == 0xB16A && answers[^1].Payload.SequenceEqual((byte[])[1, 2, 13, .. EnchantItemData(sword)]),
              "socket insert: {1, 2, slot, item}");
        Check(player.Inventory[15] == null, "socket insert: the stone consumed");
        Check(h.Statements().Contains($"PARAMS {{?=CALL _Bind_Option_Manager (1, 321, 1, ?, {EnchantSocketOptID}, 2, 0, {EnchantSocketStoneRef}, 0)}}"),
              "socket insert: _Bind_Option_Manager kind 1");
        Check(h.Rows.Any(r => r is { Operation: 0x9F, From: 15, To: 13 } && r.Description == $"Insert Skill is Invalid!! [SkillID:{EnchantSocketOptID}][Lvl:2]"),
              "socket insert: logged 0x9F kind 2");

        // The stone erased.
        h.Rows.Clear();
        h.Send(0x716A, (byte)4, (byte)10, (byte)13, (byte)0);
        answers = h.Answers();
        Check(sword.GetSocketState(0) == 1 && answers[^1].Opcode == 0xB16A && answers[^1].Payload[0] == 1 && answers[^1].Payload[1] == 4, "socket erased: {1, 4, ..}");
        Check(player.Inventory[16] == null, "socket erased: the eraser consumed");
        Check(h.Rows.Any(r => r is { Operation: 0x9F, From: 16, To: 13 } && r.Description == $"Erased Skill is Invalid!! [SkillID:{EnchantSocketOptID}][Lvl:2]"),
              "socket erased: logged 0x9F kind 3");
        // No eraser left: 0x6C08.
        h.Send(0x716A, (byte)4, (byte)10, (byte)13, (byte)0);
        Check(h.AnswerIs(0xB16A, Bytes((byte)2, (byte)4, (ushort)0x6C08)), "no eraser: 0x6C08" + h.LastDump);

        Check(diag.Asserts.All(a => a.Contains("PC_TRIJOB_BLOCK::WriteToStream")), "no asserts: " + string.Join("; ", diag.Asserts));
    }

    public static void EnchantAvatarBless()
    {
        if (!HasLocalMapData())
        {
            Console.Write("(skipped: no local data) ");
            return;
        }
        using DiagScope diag = new();
        RefObjItem hat = EnchantItem(EnchantAvatarRef, "ITEM_MALL_AVATAR_TEST_HAT", RefTypeID.Pack(0, 0, 3, 1, 13, 1), byItemClass: 1, byMaxMagicOpt: 1);
        EnchantHarness h = EnchantFixture(1103, [(331, EnchantAvatarRef, 0, 13), (332, StorageSwordRef, 100, 14)], hat);
        AddEnchantMagicOpts(h.Services.RefData);
        PlayerCharacter player = h.Player;
        InventoryItem avatar = player.Inventory[13]!;

        // The option of the text is added: {1, 1, slot, item}, the UPDATE, logged 0x94 (index 11 of the bless codes).
        h.Send(0x74A9, (byte)13, "MATTR_AVATAR_LUCK");
        var answers = h.Answers();
        Check(avatar.Record.MagParamNum == 1 && (ushort)avatar.Record.GetMagParam(0) == EnchantAvatarOptID, "bless: option added");
        Check(answers.Count == 1 && answers[0].Opcode == 0x34AA && answers[0].Payload.SequenceEqual((byte[])[1, 1, 13, .. EnchantItemData(avatar)]),
              "bless: 0x34AA {1, 1, slot, item}: " + EnchantDump(answers));
        Check(h.Statements().Any(s => s.StartsWith("EXEC UPDATE", StringComparison.Ordinal)), "bless: the brutal UPDATE: " + string.Join(" | ", h.Statements()));
        Check(h.Rows.Count == 1 && h.Rows[0] is { Operation: 0x94, From: 13 } bless && (bless.Data >> 16) == 11, "bless: logged 0x94");

        // Refusals: no inventory slot 9, an empty slot 3, no avatar 8, an unknown option 10.
        h.Send(0x74A9, (byte)5, "MATTR_AVATAR_LUCK");
        Check(h.AnswerIs(0x34AA, Bytes((byte)2, (ushort)9)), "bless: slot 5 -> 9" + h.LastDump);
        h.Send(0x74A9, (byte)20, "MATTR_AVATAR_LUCK");
        Check(h.AnswerIs(0x34AA, Bytes((byte)2, (ushort)3)), "bless: empty slot -> 3" + h.LastDump);
        h.Send(0x74A9, (byte)14, "MATTR_AVATAR_LUCK");
        Check(h.AnswerIs(0x34AA, Bytes((byte)2, (ushort)8)), "bless: no avatar -> 8" + h.LastDump);
        h.Send(0x74A9, (byte)13, "MATTR_NOTHING");
        Check(h.AnswerIs(0x34AA, Bytes((byte)2, (ushort)10)), "bless: unknown option -> 10" + h.LastDump);

        // The avatar enchantment of 0x74A7 has no text in the make-stuff path: answered 2 at the step.
        h.Send(0x74A7, (byte)2, (byte)1, (byte)13);
        h.Ticks();
        Check(h.AnswerIs(0x34A8, Bytes((byte)2, (ushort)2)), "avatar enchant: no text -> {2, 2}" + h.LastDump);

        Check(diag.Asserts.All(a => a.Contains("PC_TRIJOB_BLOCK::WriteToStream") || a.Contains("CEnchant_EnchantAvatarItem::GetSuccessRatio")),
              "no other asserts: " + string.Join("; ", diag.Asserts));
    }
}
