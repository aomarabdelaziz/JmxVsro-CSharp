using JmxVsro.BSLib.Util;
using System.Text;
using JmxVsro.BSNet;
using JmxVsro.ServerFramework;
using JmxVsro.ShardManager.Admin;

namespace JmxVsro.Tests;

/// <summary>AQ_CharDataEditor (0x4007) with CCharDataSelector / CCharDataEditor (CharDataEditor.cpp).</summary>
internal static partial class ShardManagerAdminTests
{
    /// <summary>The name filter of the editor tests: a..z, 0..9 and '_' allowed.</summary>
    private static void CdeLoadFilter(AdmScope scope)
    {
        string filter = "#allow_id_table\t97\t122\r\n#allow_id_table\t48\t57\r\n#allow_id_table\t95\t95\r\n";
        byte[] utf16 = [.. new byte[] { 0xFF, 0xFE }, .. Encoding.Unicode.GetBytes(filter)];
        scope.Main.StringCheck.LoadFromUtf16(utf16);
    }

    /// <summary>Raw bytes appended to a request (WriteBytes returns nothing).</summary>
    private static Msg CdeWriteBytes(this Msg msg, byte[] bytes)
    {
        msg.WriteBytes(bytes);
        return msg;
    }

    /// <summary>A 0x4007 request {header, BYTE mode, BYTE type}; the fields of the type follow.</summary>
    private static Msg CdeRequest(byte byMode, byte byType) =>
        AdmRequest(0x4007).WriteByte(byMode).WriteByte(byType);

    /// <summary>A job that read the request (true / false in <paramref name="bRead"/>).</summary>
    private static CharDataEditorQuery CdeRead(AdmScope scope, List<MassiveMsg> sink, Msg msg, out bool bRead)
    {
        CharDataEditorQuery job = scope.Job<CharDataEditorQuery>(sink);
        bRead = job.ReadRequest(msg, 9);
        return job;
    }

    /// <summary>The editor of a mode 1 request that was read.</summary>
    private static CharDataEditor CdeEdit(AdmScope scope, Msg msg)
    {
        CharDataEditorQuery job = CdeRead(scope, [], msg, out bool bRead);
        Check(bRead, "edit request read");
        return (CharDataEditor)job.Editor!;
    }

    /// <summary>The result of a mode 1 / mode 0 request that fails.</summary>
    private static byte CdeFail(AdmScope scope, Msg msg)
    {
        CharDataEditorQuery job = CdeRead(scope, [], msg, out bool bRead);
        Check(!bRead, "request refused");
        return job.Result;
    }

    /// <summary>An item row of the owner.</summary>
    private static byte[] CdeItemRow(string owner, string creater = "", byte byMagParamNum = 2)
    {
        CharDataEditor.ItemRow row = new()
        {
            Slot = 13, ItemID = 0xFFFFFFFFFFFFFFFF, RefItemID = 0x80000000, OptLevel = 3, Variance = 77, Data = 0xFFFFFFFE,
            MagParamNum = byMagParamNum, Serial = 4242,
        };
        Encoding.ASCII.GetBytes(owner).CopyTo(row.Owner, 0);
        Encoding.ASCII.GetBytes(creater).CopyTo(row.CreaterName, 0);
        row.MagParams[0] = 11;
        row.MagParams[1] = 22;
        byte[] raw = new byte[CharDataEditor.ItemRowSize];
        row.Write(raw);
        return raw;
    }

    /// <summary>The mode / type reading of AQ_CharDataEditor and every query type of CCharDataSelector.</summary>
    public static void CharDataEditorRequests()
    {
        using AdmScope scope = new();
        CdeLoadFilter(scope);
        List<MassiveMsg> sink = [];

        // the mode
        CharDataEditorQuery job = CdeRead(scope, sink, AdmRequest(0x4007).WriteByte(2), out bool bRead);
        Check(!bRead && job.Result == AdminQueryResults.Injection && job.Editor == null && job.Mode == 2, "unknown mode: result 5");
        job.OnInitFailed(CharDataEditorQuery.ResponseOpcode);
        MassiveMsg answer = AdmRead(sink[0]);
        Check(answer.Opcode == 0x8007 && AdmText(answer) == string.Empty && answer.ReadByte() == 2 && answer.ReadByte() == 5 &&
              answer.UnreadSize == 0, "unknown mode: {\"\", 2, 5}");
        job = CdeRead(scope, sink, AdmRequest(0x4007), out bRead);
        Check(!bRead && job.Result == AdminQueryResults.Injection && job.Mode == 0xFF, "no mode: result 5");

        // CCharDataSelector: type 2 fails without a result, unknown types are invalid
        sink.Clear();
        job = CdeRead(scope, sink, CdeRequest(0, 2), out bRead);
        Check(!bRead && job.Result == 0xFF && job.Editor is CharDataEditSelector, "selector type 2: no result");
        job.OnInitFailed(CharDataEditorQuery.ResponseOpcode);
        answer = AdmRead(sink[0]);
        Check(AdmText(answer) == string.Empty && answer.ReadByte() == 2 && answer.ReadByte() == 0xFF, "selector type 2: {\"\", 2, 0xFF}");
        Check(CdeFail(scope, CdeRequest(0, 5)) == 5 && CdeFail(scope, CdeRequest(0, 21)) == 5, "selector types 5 / 21: result 5");
        Check(CdeFail(scope, CdeRequest(0, 3)) == 5, "selector short message: result 5");
        Check(CdeFail(scope, CdeRequest(0, 3).WriteString("He ro")) == 0xFF, "selector invalid name: no result");
        Check(CdeFail(scope, CdeRequest(0, 3).WriteString("o'neil")) == 0xFF, "selector quoted name: no result");

        static BaseCharDataEditor Sel(AdmScope scope, Msg msg)
        {
            CharDataEditorQuery job = CdeRead(scope, [], msg, out bool bRead);
            Check(bRead, "selector request read");
            return job.Editor!;
        }
        BaseCharDataEditor sel = Sel(scope, CdeRequest(0, 0).WriteString("Hero"));
        Check(sel.Query == "select LatestRegion, PosX, PosY, PosZ from _Char with(NOLOCK) where CharName16 = 'Hero' " &&
              sel.Message == "Querying Character [Hero] Position" && sel.QueryType == 0 && sel.RequestID == 7 && sel.Operator == "gm",
              "selector position");
        sel = Sel(scope, CdeRequest(0, 1).WriteUInt32(0xFFFFFFFF));
        Check(sel.Query == "exec _QueryCharName -1" && sel.Message == "Querying Character Name with JID[-1]", "selector name of a JID (signed)");
        sel = Sel(scope, CdeRequest(0, 3).WriteString("Hero"));
        Check(sel.Query == "select CurLevel, MaxLevel, Strength, Intellect, RemainStatPoint, \t\t\t\t\t\tRemainSkillPoint, RemainGold, ExpOffset\tfrom _char with (nolock) where  CharName16 = 'Hero' ",
              "selector attributes");
        sel = Sel(scope, CdeRequest(0, 4).WriteByte(1).WriteString("Hero"));
        Check(sel.Query == "select [Name], lvl, gatheredsp from _guild with (nolock) where _guild.id = \t\t\t\t\t\t(select guildid from _char with (nolock) where charname16 = 'Hero' )" &&
              sel.Message == "Querying GuildInfo with Char Name[Hero]", "selector guild of a character");
        sel = Sel(scope, CdeRequest(0, 4).WriteByte(0).WriteString("Knights"));
        Check(sel.Query == "select [Name], Lvl, GatheredSP, LastCrestRev, CurCrestRev from _Guild with (nolock) where [Name] = 'Knights' " &&
              sel.Message == "Querying GuildInfo with GuildName[Knights]", "selector guild by name");
        sel = Sel(scope, CdeRequest(0, 9).WriteByte(1).WriteString("Hero"));
        Check(sel.Query == "exec _GetInventoryItem 'Hero' " && sel.Message == "Querying Char Inventory with CharName[Hero]", "selector inventory");
        sel = Sel(scope, CdeRequest(0, 10).WriteByte(0).WriteUInt64(0xFFFFFFFFFFFFFFFE));
        Check(sel.Query == "exec _GetChestItemBySerial -2" && sel.Message == "Querying Char Chest with Serial[-2]", "selector chest by serial (signed)");
        sel = Sel(scope, CdeRequest(0, 11).WriteByte(2).WriteUInt64(5));
        Check(sel.Query == "exec _GetGuildChestItemBySerial 5" && sel.Message == "Querying Guild Chest with Serial[5]", "selector guild chest by serial");
        sel = Sel(scope, CdeRequest(0, 12).WriteString("Hero"));
        Check(sel.Query.StartsWith("select ID,Category,JobID,TimeToKeep,Data1", StringComparison.Ordinal) &&
              sel.Query.EndsWith("where CharName16 = 'Hero')", StringComparison.Ordinal) && sel.Message == "No Log. Some Error Occurred",
              "selector timed jobs: the default description");
        sel = Sel(scope, CdeRequest(0, 15).WriteString("Hero"));
        Check(sel.Query == "declare @CampID int; exec @CampID = _GetCharTrainingCamp 'Hero'; select [ID], Rank, GraduateCount, EvaluationPoint from _TrainingCamp with (nolock) where @CampID > 0 and [ID] = @CampID",
              "selector training camp");
        sel = Sel(scope, CdeRequest(0, 19).WriteByte(1).WriteString("Hero"));
        Check(sel.Query == "exec _GetAvatarInventoryItem 'Hero' " && sel.Message == "Querying Char AvatarInventory with CharName[Hero]", "selector avatar inventory");
        sel = Sel(scope, CdeRequest(0, 20).WriteString("Hero").WriteUInt32(3));
        Check(sel.Message == "Querying Char CollectionBook with CharName[Hero]" && sel.Query.EndsWith("CharName16 = 'Hero')", StringComparison.Ordinal),
              "selector collection book");
        Check(CdeFail(scope, CdeRequest(0, 20).WriteString("Hero")) == 5, "selector collection book without the DWORD: result 5");
        foreach (CharDataEditSelector.QueryDef def in CharDataEditSelector.Queries)
            Check(CharDataEditSelector.RowSizes[def.Type] != 0, $"selector type {def.Type} has a row size");

        // CCharDataEditor: types without a reader
        Check(CdeFail(scope, CdeRequest(1, 5)) == 5 && CdeFail(scope, CdeRequest(1, 8)) == 5 && CdeFail(scope, CdeRequest(1, 21)) == 5,
              "editor types 5 / 8 / 21: result 5");

        // the edits that need stopped game servers: no self body (not certified) is result 15
        Check(CdeFail(scope, CdeRequest(1, 1).WriteUInt32(1).WriteUInt32(0).WriteUInt32(2).WriteString("Hero").WriteString("Hero2")) == 15,
              "rename: game servers not stopped");
        Check(CdeFail(scope, CdeRequest(1, 2).WriteString("Hero")) == 15, "deletion: 15");
        Check(CdeFail(scope, CdeRequest(1, 4).WriteString("Kn").WriteString("Kn").WriteByte(1).WriteUInt32(0).WriteUInt32(0).WriteUInt32(0)) == 15, "guild: 15");
        Check(CdeFail(scope, CdeRequest(1, 13).WriteString("Kn").WriteString("Hero").WriteString("nick")) == 15, "guild nick: 15");
        Check(CdeFail(scope, CdeRequest(1, 15).WriteUInt32(1).WriteByte(1).WriteUInt32(0).WriteUInt32(0)) == 15, "camp: 15");
        Check(CdeFail(scope, CdeRequest(1, 16).WriteUInt32(1)) == 15, "camp deletion: 15");
        Check(CdeFail(scope, CdeRequest(1, 17).WriteUInt32(1).WriteString("Hero").WriteUInt32(1)) == 15, "camp member: 15");
        Check(CdeFail(scope, CdeRequest(1, 18).WriteUInt32(1).WriteString("Hero")) == 15, "camp member deletion: 15");
        Check(CdeFail(scope, CdeRequest(1, 11).WriteByte(1).WriteString("Kn").WriteByte(3)) == 15, "guild chest: 15");
        Check(CdeFail(scope, CdeRequest(1, 1).WriteUInt32(1).WriteUInt32(0).WriteUInt32(2).WriteString("He ro").WriteString("Hero2")) == 0xFF,
              "rename of an invalid name: no result");
        Check(CdeFail(scope, CdeRequest(1, 2)) == 5, "deletion short message: result 5");

        // the game server states (CheckGameServersStopped)
        CertModule game = new();
        CertModule other = new();
        ServerBody self = new() { State = 4 };
        ServerBody gs1 = new() { State = 5, Module = game };
        ServerBody gs2 = new() { State = 0, Module = game };
        ServerBody agent = new() { State = 2, Module = other };
        Check(BaseCharDataEditor.AreGameServersStopped(self, [self, gs1, gs2, agent], game), "game servers in 0 / 5, another module in 2: stopped");
        gs2.State = 3;
        Check(!BaseCharDataEditor.AreGameServersStopped(self, [self, gs1, gs2], game), "a game server in state 3: running");
        gs2.State = 4;
        self.State = 5;
        Check(!BaseCharDataEditor.AreGameServersStopped(self, [self, gs1, gs2], game), "self not in state 4");
        Check(!BaseCharDataEditor.AreGameServersStopped(null, null, game), "no self body");
    }

    /// <summary>The editor statements, descriptions and SMC log texts, the row callbacks and the answer layouts.</summary>
    public static void CharDataEditorSqlAndReplies()
    {
        using AdmScope scope = new();
        CdeLoadFilter(scope);

        // 0 position: the region signed in the statement, unsigned in the texts
        CharDataEditor ed = CdeEdit(scope, CdeRequest(1, 0).WriteString("Hero").WriteUInt16(0xFFFF)
            .WriteUInt32(BitConverter.SingleToUInt32Bits(1.5f)).WriteUInt32(BitConverter.SingleToUInt32Bits(2f))
            .WriteUInt32(BitConverter.SingleToUInt32Bits(-3.25f)).WriteUInt16(90));
        Check(ed.Query == "exec _ModifyCharPos 'Hero', -1, 1.500000, 2.000000, -3.250000, 90" &&
              ed.Message == "Modifying Char[Hero] Position To [65535, 1.500000, 2.000000, -3.250000, 90]" &&
              ed.EditDesc == "[Hero], 65535, 1.500000, 2.000000, -3.250000, 90", "position");
        Check(ed.GetEditTypeDesc() == "MCP" && CharDataEditor.BuildSMCLog(ed.EditDesc, ed, "x") ==
              "{CALL _ADDLOGCHAR (0,199,0,0,'MCP','[Hero], 65535, 1.500000, 2.000000, -3.250000, 90')}", "position log");
        Check(CdeFail(scope, CdeRequest(1, 0).WriteString("He ro")) == 0xFF, "position invalid name: no result");
        Check(CdeFail(scope, CdeRequest(1, 0).WriteString("Hero").WriteUInt16(1)) == 5, "position short message: result 5");

        // 3 stats: DWORD / QWORD signed
        ed = CdeEdit(scope, CdeRequest(1, 3).WriteString("Hero").WriteByte(10).WriteByte(20).WriteUInt16(30).WriteUInt16(40)
            .WriteUInt16(50).WriteUInt32(0xFFFFFFFF).WriteUInt64(1000).WriteUInt64(0xFFFFFFFFFFFFFFFF));
        Check(ed.Query == "exec _EditCharStat 'Hero', 10, 20, 30, 40, 50, -1, 1000, -1" && ed.Message == "Modifying Character[Hero] Stat" &&
              ed.EditDesc == "[Hero], 10, 20, 30, 40, 50, -1, 1000, -1", "stats");

        // 6 PK, 7 trade job, 14 trade job nickname, 20 collection book
        ed = CdeEdit(scope, CdeRequest(1, 6).WriteString("Hero").WriteByte(1).WriteUInt16(2).WriteUInt32(3));
        Check(ed.Query == "exec _EditCharPK 'Hero', 1, 2, 3" && ed.Message == "Modifying Character[Hero] PK Data" && ed.EditDesc == "[Hero], 1, 2, 3" &&
              ed.GetEditTypeDesc() == "MCK", "PK");
        ed = CdeEdit(scope, CdeRequest(1, 7).WriteString("Hero").WriteByte(1).WriteByte(2).WriteUInt32(3).WriteUInt32(4).WriteUInt32(5));
        Check(ed.Query == "exec _SMC_EDIT_TRIJOB 'Hero', 1, 2, 3, 4, 5" && ed.Message == "Modifying Character[Hero] Trijob Data" &&
              ed.EditDesc == "[Hero], 1, 2, 3, 4, 5" && ed.GetEditTypeDesc() == "MCO", "trade job");
        ed = CdeEdit(scope, CdeRequest(1, 14).WriteString("Hero").WriteString("nick"));
        Check(ed.Query == "exec _SMC_EDIT_TRIJOBNICK 'Hero', 'nick'" && ed.Message == "Modifying Character[Hero] Trijob Nickname" &&
              ed.EditDesc == "[Hero], nick" && ed.GetEditTypeDesc() == "MCO", "trade job nickname");
        ed = CdeEdit(scope, CdeRequest(1, 20).WriteByte(1).WriteString("Hero").WriteUInt32(0xFFFFFFFF).WriteUInt32(4));
        Check(ed.Query == "exec _SMC_UPDATE_COLLECTION_BOOK 'Hero', 1, 4294967295, 4" &&
              ed.Message == "Modifying Character[Hero] CollectionBook [Action : Register] [ThemeID : 4294967295] [SlotIndex : 4]" &&
              ed.EditDesc == "[Hero], 1, 4294967295, 4" && ed.GetEditTypeDesc() == "MCC", "collection book");
        ed = CdeEdit(scope, CdeRequest(1, 20).WriteByte(0).WriteString("Hero").WriteUInt32(1).WriteUInt32(2));
        Check(ed.Message.Contains("[Action : Unregister]", StringComparison.Ordinal), "collection book unregister");

        // 12 timed job: operation 1 only, the description in 0x80 characters
        ed = CdeEdit(scope, CdeRequest(1, 12).WriteByte(1).WriteString("Hero").WriteUInt32(0xFFFFFFFF).WriteByte(2).WriteUInt32(3));
        Check(ed.Query == "exec _SMC_DEL_TimedJob 'Hero', -1" && ed.Message == "Delete Char TimedJob CharName[Hero] Category[2] JobID[3]" &&
              ed.EditDesc == "[Hero]" && ed.GetEditTypeDesc() == "_D", "timed job");
        Check(CharDataEditor.BuildSMCLog(ed.EditDesc, ed, "x") == "{CALL _ADDLOGCHAR (0,199,0,0,'_D','[Hero]')}", "timed job log");
        Check(CdeFail(scope, CdeRequest(1, 12).WriteByte(2).WriteString("Hero")) == 0xFF, "timed job operation 2: no result");
        string longName = new('a', 80);
        Check(CdeFail(scope, CdeRequest(1, 12).WriteByte(1).WriteString(longName).WriteUInt32(1).WriteByte(2).WriteUInt32(3)) == 5,
              "timed job description over 0x80: result 5");
        Check(scope.Asserts.Count == 1, "the format failure asserts");
        scope.Asserts.Clear();

        // item edits: 9 delete reads RefItemID and serial
        ed = CdeEdit(scope, CdeRequest(1, 9).WriteByte(1).WriteString("Hero").WriteByte(13).WriteUInt32(555).WriteUInt64(9000));
        Check(ed.Query == "exec _SMC_DEL_ITEM 0, 'Hero', 13" && ed.Message == "Deleting Character[Hero] Inventory Item[Slot: 13]" &&
              ed.EditDesc == "[Hero]" && ed.Slot == 13 && ed.RefItemID == 555 && ed.Serial == 9000, "inventory delete");
        Check(CharDataEditor.BuildSMCLog(ed.EditDesc, ed, "x") == "{CALL _ADDLOGITEM (0,555,9000,7, 0,99,255,13, 'MII_D','[Hero]', 0)}",
              "inventory delete log");
        // 10 delete without the IDs
        ed = CdeEdit(scope, CdeRequest(1, 10).WriteByte(1).WriteString("Hero").WriteByte(4));
        Check(ed.Query == "exec _SMC_DEL_ITEM 1, 'Hero', 4" && ed.Message == "Deleting Character[Hero] Chest Item[Slot: 4]" && ed.RefItemID == 0,
              "chest delete");
        // 9 edit (3) and add (2)
        ed = CdeEdit(scope, CdeRequest(1, 9).WriteByte(3).WriteString("Hero").CdeWriteBytes(CdeItemRow("Hero", "Smith")));
        Check(ed.Query == "exec _SMC_EDIT_ITEM 0, 'Hero', 13, -1, -2147483648, 3, 77, -2, 'Smith', 2, 11, 22, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0" &&
              ed.Message == "Modifying Character[Hero] Inventory Item[Slot: 13]" && ed.EditDesc == "[Hero]" &&
              ed.RefItemID == 0x80000000 && ed.ItemID == ulong.MaxValue && ed.Serial == 4242 && ed.Slot == 0xFF, "inventory edit");
        Check(CharDataEditor.BuildSMCLog(ed.EditDesc, ed, "x") == "{CALL _ADDLOGITEM (0,-2147483648,4242,7, 0,99,255,255, 'MII_M','[Hero]', 0)}",
              "inventory edit log");
        ed = CdeEdit(scope, CdeRequest(1, 19).WriteByte(2).WriteString("Hero").CdeWriteBytes(CdeItemRow("Hero")));
        Check(ed.Query == "exec _SMC_ADD_ITEM 3, 'Hero', -2147483648, 3, 77, -2, '', 2, 11, 22, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0" &&
              ed.Message == "Adding Character[Hero] Inventory Item[RefID: -2147483648]" && ed.GetEditTypeDesc() == "MAI_A", "avatar add");
        ed = CdeEdit(scope, CdeRequest(1, 10).WriteByte(2).WriteString("Hero").CdeWriteBytes(CdeItemRow("Hero")));
        Check(ed.Message == "Adding Character[Hero] Chest Item[RefItemID: -2147483648]" && ed.Query.StartsWith("exec _SMC_ADD_ITEM 1, 'Hero', ", StringComparison.Ordinal),
              "chest add");
        // SM-341 row checks
        Check(CdeFail(scope, CdeRequest(1, 9).WriteByte(3).WriteString("Hero").CdeWriteBytes(CdeItemRow("Other"))) == 0xFF, "row of another owner");
        Check(CdeFail(scope, CdeRequest(1, 9).WriteByte(3).WriteString("Hero").CdeWriteBytes(CdeItemRow("Hero", "", 13))) == 0xFF, "13 magic parameters");
        Check(CdeFail(scope, CdeRequest(1, 9).WriteByte(3).WriteString("Hero").CdeWriteBytes(CdeItemRow("Hero", "o'x"))) == 0xFF, "quoted creator");
        byte[] unterminated = CdeItemRow("Hero");
        unterminated.AsSpan(0x9A, 0x40).Fill((byte)'a');
        Check(CdeFail(scope, CdeRequest(1, 9).WriteByte(3).WriteString("Hero").CdeWriteBytes(unterminated)) == 0xFF, "unterminated creator");
        Check(CdeFail(scope, CdeRequest(1, 9).WriteByte(3).WriteString("Hero").CdeWriteBytes(new byte[10])) == 5, "short item row: result 5");
        // 4 gold: chests only
        ed = CdeEdit(scope, CdeRequest(1, 10).WriteByte(4).WriteString("Hero").WriteUInt64(123456789012));
        Check(ed.Query == "exec _SMC_EDIT_USERGOLD 'Hero', 123456789012" && ed.Message == "Modifying Character[Hero] Chest Gold[NewGold: 123456789012]" &&
              ed.EditDesc == "[Hero], 123456789012" && ed.GetEditTypeDesc() == "MCI_G", "chest gold");
        Check(CdeFail(scope, CdeRequest(1, 9).WriteByte(4).WriteString("Hero").WriteUInt64(1)) == 0xFF, "inventory gold: no result");
        Check(CdeFail(scope, CdeRequest(1, 9).WriteByte(5).WriteString("Hero")) == 0xFF, "item operation 5: no result");
        Check(CdeFail(scope, CdeRequest(1, 9).WriteByte(1).WriteString("")) == 0xFF, "empty owner: no result");

        // GetEditTypeDesc / BuildSMCLog of types without a code or a log
        ed = new CharDataEditor(scope.Services) { QueryType = 5 };
        Check(ed.GetEditTypeDesc() == string.Empty && CharDataEditor.BuildSMCLog("d", ed, "keep") == "keep", "type 5: no code, no log");
        ed.QueryType = 13;
        ed.ItemOp = 7;
        Check(ed.GetEditTypeDesc() == "MGN" && ed.EditType == "MGN", "type 13, operation 7: no suffix");
        ed.QueryType = 16;
        Check(CharDataEditor.BuildSMCLog(new string('x', 100), ed, "keep") == string.Empty, "a log over 0x80: empty");
        string[] codes = ["MCP", "MCN", "DEC", "MCS", "MCG", "", "MCK", "MCO", "", "MII", "MCI", "MGI", "", "MGN", "MCO", "MTC", "DTC", "MCM", "DCM", "MAI", "MCC", ""];
        ed.ItemOp = 0xFF;
        for (int i = 0; i < codes.Length; ++i)
        {
            ed.QueryType = (byte)i;
            Check(ed.GetEditTypeDesc() == codes[i], $"code of type {i}");
        }

        // the editor rows: an item creation reads {int, QWORD, QWORD}
        List<MassiveMsg> sink = [];
        CharDataEditorQuery job = CdeRead(scope, sink, CdeRequest(1, 9).WriteByte(2).WriteString("Hero").CdeWriteBytes(CdeItemRow("Hero")), out bool bRead);
        Check(bRead, "add request read");
        ed = (CharDataEditor)job.Editor!;
        byte[] row = new byte[CharDataEditor.AddItemRowSize];
        BitConverter.GetBytes(5).CopyTo(row, 0);
        BitConverter.GetBytes(77L).CopyTo(row, 4);
        BitConverter.GetBytes(88L).CopyTo(row, 12);
        ed.OnBeforeRow();
        Check(ed.OnQueryRow(row) && ed.Slot == 5 && ed.ItemID == 77 && ed.Serial == 88 &&
              ed.Message == "Adding Character[Hero] Inventory Item[RefID: -2147483648](ID : 77, SN : 88, SlotTo : 5)", "add row");
        ed.OnStatementDone();
        Check(ed.LogQuery == "{CALL _ADDLOGITEM (0,-2147483648,88,7, 0,99,255,5, 'MII_A','[Hero]', 0)}", "add log statement");
        job.BeginResponse(CharDataEditorQuery.ResponseOpcode);
        Check(job.OnComplete() && sink.Count == 1, "add answered");
        MassiveMsg answer = AdmRead(sink[0]);
        Check(answer.Opcode == 0x8007 && AdmText(answer) == ed.Message && answer.ReadByte() == 1 && answer.ReadByte() == 1 && answer.ReadByte() == 9 &&
              answer.ReadByte() == 1 && Convert.ToHexString(answer.ReadBytes(row.Length)) == Convert.ToHexString(row) && answer.ReadByte() == 0 &&
              answer.UnreadSize == 0, "add answer {desc, 1, mode 1, type 9, {1, row}, 0}");

        ed = new CharDataEditor(scope.Services) { ItemOp = 2, Reply = new MassiveMsg(MassiveMode.Write) };
        BitConverter.GetBytes(-4).CopyTo(row, 0);
        Check(ed.OnQueryRow(row) && ed.Message == "(Add Item Failed (ErrCode:-4)!!)" && ed.Slot == 0xFF, "add failed row");

        // an edit failure: {description, 2, result}
        sink.Clear();
        job = CdeRead(scope, sink, CdeRequest(1, 6).WriteString("Hero").WriteByte(1).WriteUInt16(2).WriteUInt32(3), out bRead);
        job.BeginResponse(CharDataEditorQuery.ResponseOpcode);
        job.Result = AdminQueryResults.NoRow;
        job.OnFail();
        answer = AdmRead(sink[0]);
        Check(bRead && AdmText(answer) == "Modifying Character[Hero] PK Data" && answer.ReadByte() == 2 && answer.ReadByte() == 7 && answer.UnreadSize == 0,
              "edit failure answer");

        // the selector rows and its answers
        sink.Clear();
        job = CdeRead(scope, sink, CdeRequest(0, 6).WriteString("Hero"), out bRead);
        CharDataEditSelector sel = (CharDataEditSelector)job.Editor!;
        byte[] pk = [1, 2, 0, 3, 0, 0, 0];
        sel.NoRow = true;
        sel.OnBeforeRow();
        Check(sel.OnQueryRow(pk) && sel.OnStatementDone(), "selector row");
        job.BeginResponse(CharDataEditorQuery.ResponseOpcode);
        job.OnComplete();
        answer = AdmRead(sink[0]);
        Check(bRead && AdmText(answer) == "Querying Char PK Data with CharName[Hero]" && answer.ReadByte() == 1 && answer.ReadByte() == 0 &&
              answer.ReadByte() == 6 && answer.ReadByte() == 1 && Convert.ToHexString(answer.ReadBytes(7)) == "01020003000000" &&
              answer.ReadByte() == 0 && answer.UnreadSize == 0, "selector answer {desc, 1, mode 0, type 6, {1, row}, 0}");
        sel = new CharDataEditSelector(scope.Services) { QueryType = 6, Reply = new MassiveMsg(MassiveMode.Write), NoRow = true };
        Check(!sel.OnStatementDone() && sel.Result == AdminQueryResults.NotFound, "selector no row: result 4");
        MassiveMsg noResult = AdmRead(sel.Reply!);
        Check(AdmText(noResult) == "No Result", "selector no row: \"No Result\" in the reply");
        sel = new CharDataEditSelector(scope.Services) { QueryType = 20, Reply = new MassiveMsg(MassiveMode.Write), NoRow = true };
        Check(sel.OnStatementDone(), "selector collection book without rows succeeds");

        // released
        job.ReturnToPool();
        Check(job.Mode == 0xFF && job.Editor == null, "released");
        Check(scope.Asserts.Count == 0, "no asserts: " + string.Join(", ", scope.Asserts));
    }
}
