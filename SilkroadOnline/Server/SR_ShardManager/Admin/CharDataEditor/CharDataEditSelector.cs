namespace OpenVSRO.ShardManager.Admin;

/// <summary>
/// CCharDataSelector (CharDataEditor.cpp; vftable 0x78ac44): mode 0 of AQ_CharDataEditor, the
/// read-only queries of a character (position, name, attributes, guild, PK, trade job, items,
/// timed jobs, guild nicknames, training camp, collection book). Named apart from
/// <see cref="CharDataSelectorQuery"/> (AQ_CharDataSelector, 0x4002).
/// </summary>
public sealed class CharDataEditSelector : BaseCharDataEditor
{
    /// <summary>The connection of the statement (AQ_DBQuery::Setup).</summary>
    public const int Connection = 4;
    /// <summary>The description that stays when a query has none or the request fails.</summary>
    public const string DefaultDescription = "No Log. Some Error Occurred";

    /// <summary>How the argument of a query type is read (CDS_*).</summary>
    public enum ArgKind : byte
    {
        /// <summary>CDS_NAME: a character name (checked).</summary>
        Name,
        /// <summary>CDS_NAME_NOT_IN_GAME: a character name (checked, the character offline).</summary>
        NameNotInGame,
        /// <summary>CDS_JID: a DWORD account ID.</summary>
        Jid,
        /// <summary>CDS_FLAG_GUILD: BYTE 1 the guild of a character name, else a guild name (checked).</summary>
        FlagGuild,
        /// <summary>CDS_FLAG_ITEM: BYTE 1 a character / guild name (checked), else a QWORD serial.</summary>
        FlagItem,
        /// <summary>CDS_NAME_DWORD: a character name (checked) and an unused DWORD.</summary>
        NameDword,
    }

    /// <summary>
    /// CDS_QUERY: a query type, how its argument is read, the statement and description of the
    /// name (or JID) variant and of the flag != 1 variant (null description: the default stays).
    /// </summary>
    public sealed record QueryDef(byte Type, ArgKind Read, string Query, string? Desc, string? Query2, string? Desc2);

    /// <summary>s_aSelectorQuery: the query types (2, 5, 8, 16 and 18 have none).</summary>
    public static readonly QueryDef[] Queries =
    [
        new(0, ArgKind.NameNotInGame,
            "select LatestRegion, PosX, PosY, PosZ from _Char with(NOLOCK) where CharName16 = '{0}' ",
            "Querying Character [{0}] Position", null, null),
        new(1, ArgKind.Jid,
            "exec _QueryCharName {0}",
            "Querying Character Name with JID[{0}]", null, null),
        new(3, ArgKind.Name,
            "select CurLevel, MaxLevel, Strength, Intellect, RemainStatPoint, \t\t\t\t\t\t" +
            "RemainSkillPoint, RemainGold, ExpOffset\tfrom _char with (nolock) where  " +
            "CharName16 = '{0}' ",
            "Querying Char Attr with CharName[{0}]", null, null),
        new(4, ArgKind.FlagGuild,
            "select [Name], lvl, gatheredsp from _guild with (nolock) where _guild.id = " +
            "\t\t\t\t\t\t(select guildid from _char with (nolock) where charname16 = '{0}' )",
            "Querying GuildInfo with Char Name[{0}]",
            "select [Name], Lvl, GatheredSP, LastCrestRev, CurCrestRev from _Guild with (nolock) " +
            "where [Name] = '{0}' ",
            "Querying GuildInfo with GuildName[{0}]"),
        new(6, ArgKind.Name,
            "select DailyPK, TotalPK, PKPenaltyPoint from _Char with (nolock) where CharName16 = " +
            "'{0}' ",
            "Querying Char PK Data with CharName[{0}]", null, null),
        new(7, ArgKind.Name,
            "select JobType, [Level], Exp, Contribution, Reward from _CharTrijob with (nolock) " +
            "where CharId = (select CharID from _Char with (nolock) where CharName16 = '{0}') ",
            "Querying Char Trijob Data with CharName[{0}]", null, null),
        new(9, ArgKind.FlagItem,
            "exec _GetInventoryItem '{0}' ",
            "Querying Char Inventory with CharName[{0}]",
            "exec _GetInventoryItemBySerial {0}",
            "Querying Char Inventory with Serial[{0}]"),
        new(10, ArgKind.FlagItem,
            "exec _GetChestItem '{0}' ",
            "Querying Char Chest with CharName[{0}]",
            "exec _GetChestItemBySerial {0}",
            "Querying Char Chest with Serial[{0}]"),
        new(11, ArgKind.FlagItem,
            "exec _GetGuildChestItem '{0}' ",
            "Querying Guild Chest with GuildName[{0}]",
            "exec _GetGuildChestItemBySerial {0}",
            "Querying Guild Chest with Serial[{0}]"),
        new(12, ArgKind.Name,
            "select ID,Category,JobID,TimeToKeep,Data1,Data2,Data3,Data4,Data5,Data6,Data7,Data8 " +
            "from _timedjob where CharId = (select CharID from _Char with (nolock) where " +
            "CharName16 = '{0}')",
            null, null, null),
        new(13, ArgKind.Name,
            "select CharName, Nickname from _guildmember with (nolock) where GuildID = (select " +
            "[ID] from _guild with (nolock) where [Name] = '{0}')",
            "Querying Guild Member Nickname Data with GuildName[{0}]", null, null),
        new(14, ArgKind.Name,
            "select Nickname16 from _Char with (nolock) where CharName16 = '{0}' ",
            "Querying Char Trijob Nickname with CharName[{0}]", null, null),
        new(15, ArgKind.Name,
            "declare @CampID int; exec @CampID = _GetCharTrainingCamp '{0}'; select [ID], Rank, " +
            "GraduateCount, EvaluationPoint from _TrainingCamp with (nolock) where @CampID > 0 " +
            "and [ID] = @CampID",
            "Querying Training Camp Data with MemberName[{0}]", null, null),
        new(17, ArgKind.Name,
            "declare @CampID int;exec @CampID = _GetCharTrainingCamp '{0}'; select CampID, " +
            "CharName, MemberClass, HonorPoint from _TrainingCampMember with (nolock) where " +
            "@CampID > 0 and CampID = @CampID",
            "Querying Training Camp Member Data with MemberName[{0}]", null, null),
        new(19, ArgKind.FlagItem,
            "exec _GetAvatarInventoryItem '{0}' ",
            "Querying Char AvatarInventory with CharName[{0}]",
            "exec _GetAvatarInventoryItemBySerial {0}",
            "Querying Char AvatarInventory with Serial[{0}]"),
        new(20, ArgKind.NameDword,
            "select CharID, ThemeID, SlotIndex, RegDate from _CharCollectionBook where CharId = " +
            "(select CharID from _Char with (nolock) where CharName16 = '{0}')",
            "Querying Char CollectionBook with CharName[{0}]", null, null),
    ];

    /// <summary>s_anSelectorRowSize: the row size of each query type (0: no row buffer).</summary>
    public static ReadOnlySpan<int> RowSizes =>
    [
        14, 68, 0, 28, 77, 0, 7, 14, 0, 323, 323, 323, 45, 81, 17, 13, 0, 73, 0, 323, 28,
    ];

    /// <summary>CCharDataSelector (0x4869b0).</summary>
    public CharDataEditSelector(ShardServices services) : base(services)
    {
    }

    /// <summary>The query definition of a type, null for none.</summary>
    public static QueryDef? FindQuery(byte byType)
    {
        foreach (QueryDef def in Queries)
        {
            if (def.Type == byType)
                return def;
        }
        return null;
    }

    /// <summary>CCharDataSelector::Reset (0x487da0): no type, no result, no statement, the reply released.</summary>
    public override void Reset()
    {
        QueryType = 0xFF;
        Result = 0xFF;
        Query = string.Empty;
        FreeReply();
    }

    /// <summary>
    /// CCharDataSelector::ReadRequest (0x486a90): {BYTE type, argument of the type}; the statement
    /// and description of the type. Type 2 fails without a result; an unknown type, a short
    /// message or a text that does not fit logs "CharDataEdit Request Message is invalid!!"
    /// (result 5); an invalid name fails without a result, a character in game (type 0) with 14.
    /// </summary>
    public override bool ReadRequest(Msg msg, uint dwRequestID, string op)
    {
        string desc = DefaultDescription;
        RequestID = dwRequestID;
        Operator = op;
        try
        {
            AllocReply();
            QueryType = msg.ReadByte();
            if (QueryType == 2)
                return false;
            QueryDef? def = FindQuery(QueryType);
            if (def == null)
                return OnInvalidRequest();

            string name = string.Empty;
            uint dwValue = 0;
            ulong qwSerial = 0;
            bool bName = true;
            string query = def.Query;
            string? descFormat = def.Desc;
            switch (def.Read)
            {
                case ArgKind.Jid:
                    dwValue = msg.ReadUInt32();
                    bName = false;
                    break;
                case ArgKind.FlagGuild:
                {
                    byte byFlag = msg.ReadByte();
                    name = msg.ReadString();
                    if (byFlag != 1)
                    {
                        query = def.Query2!;
                        descFormat = def.Desc2;
                    }
                    break;
                }
                case ArgKind.FlagItem:
                {
                    byte byFlag = msg.ReadByte();
                    if (byFlag == 1)
                    {
                        name = msg.ReadString();
                    }
                    else
                    {
                        // CMsg_ReadQword_Either (0x46f430)
                        qwSerial = msg.ReadUInt64();
                        query = def.Query2!;
                        descFormat = def.Desc2;
                        bName = false;
                    }
                    break;
                }
                case ArgKind.NameDword:
                    name = msg.ReadString();
                    dwValue = msg.ReadUInt32();
                    break;
                default:
                    name = msg.ReadString();
                    break;
            }

            string arg;
            if (bName)
            {
                if (!IsValidName(name))
                    return false;
                if (def.Read == ArgKind.NameNotInGame && !CheckNotInGame(name))
                    return false;
                arg = name;
            }
            else if (def.Read == ArgKind.Jid)
            {
                arg = ((int)dwValue).ToString();
            }
            else
            {
                arg = ((long)qwSerial).ToString();
            }
            Query = Fit(string.Format(query, arg), 0xC00);
            if (descFormat != null)
                desc = Fit(string.Format(descFormat, arg), 0xFF);
            Message = desc;
            return true;
        }
        catch (Exception e) when (e is MsgReadException or FormatOverflowException)
        {
            // CCharDataSelector::vf01_CatchInvalidMsg (0x487d1b)
            return OnInvalidRequest();
        }
    }

    /// <summary>
    /// CCharDataSelector::Execute (0x487dd0): the statement (connection 4) with the row size of the
    /// type; each row goes to the reply as {1, row}. A failed statement is result 7; no row (but
    /// for type 20) writes "No Result" to the reply and is result 4; otherwise the reply ends with 0.
    /// </summary>
    public override bool Execute()
    {
        int nRowSize = QueryType <= 20 ? RowSizes[QueryType] : 0;
        if (RunStatement(Connection, nRowSize) < 0)
        {
            Result = AdminQueryResults.NoRow;
            return false;
        }
        return OnStatementDone();
    }

    /// <summary>The end of <see cref="Execute"/> after a statement that did not fail.</summary>
    public bool OnStatementDone()
    {
        if (NoRow && QueryType != 20)
        {
            Reply!.WriteString("No Result");
            Result = AdminQueryResults.NotFound;
            return false;
        }
        Reply!.WriteByte(0);
        return true;
    }

    /// <summary>0x69bb10: nothing to do after a selection.</summary>
    public override bool BuildReply() => true;

    /// <summary>CCharDataSelector_TriggerWriteRow (0x488100): {BYTE 1, row} per row, no header.</summary>
    public override bool OnQueryRow(ReadOnlySpan<byte> row)
    {
        Reply!.WriteByte(1);
        Reply.Write(row);
        return true;
    }
}
