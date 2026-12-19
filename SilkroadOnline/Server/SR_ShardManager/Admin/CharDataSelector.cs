using OpenVSRO.BSLib.DB;
using OpenVSRO.ServerCommon.Db;

namespace OpenVSRO.ShardManager.Admin;

/// <summary>
/// AQ_CharDataSelector (0x4002, AQCharDataSelector.cpp / AQCharDataQueries.cpp; 0xF8 bytes): the
/// character data queries of the SMC console (answer 0x8002). The query target selects what is
/// read (information, items, quests, skills, guild, pets, training camp, item details, rent info,
/// collection book, open market); the name is a character or guild name. Partial: the request
/// and the dispatch here, the queries by topic in CharDataSelector.*.cs.
/// </summary>
public sealed partial class CharDataSelectorQuery : AdminQueryJob
{
    /// <summary>AQ_OPCODE_CHAR_DATA_SELECT.</summary>
    public const ushort ResponseOpcode = 0x8002;

    /// <summary>+50 m_byQueryTarget (0xFF none).</summary>
    public byte QueryTarget { get; set; } = 0xFF;
    /// <summary>+54 m_dwTargetID: the account (7), the pet (10) or the guild (11) without a name.</summary>
    public uint TargetID { get; set; }
    /// <summary>+58 m_strName: the character (or guild, target 8 / 11) name.</summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>+74 m_strDesc.</summary>
    public string Desc { get; set; } = string.Empty;
    /// <summary>+90 m_qwItemSerial: the item of targets 16, 18 and 20.</summary>
    public ulong ItemSerial { get; set; }
    /// <summary>+98 m_dw98: the ThemeID of target 21, 0 all.</summary>
    public uint ThemeID { get; set; }
    /// <summary>+9C m_dw9C: the TidGroupID of target 23.</summary>
    public uint TidGroupID { get; set; }
    /// <summary>+A0 m_byA0: the ItemClass of target 23, 0 any.</summary>
    public byte ItemClass { get; set; }
    /// <summary>+A1 m_byA1: the Status of target 23.</summary>
    public byte Status { get; set; }
    /// <summary>+C0 m_strC0: the first RegDate of target 23.</summary>
    public string RegDateFrom { get; set; } = string.Empty;
    /// <summary>+DC m_strDC: the RegDate bound (exclusive) of target 23.</summary>
    public string RegDateBefore { get; set; } = string.Empty;

    /// <summary>AQ_CharDataSelector::ReleaseId (0x468860): no target ID, no target, no theme.</summary>
    public override void ReturnToPool()
    {
        base.ReturnToPool();
        TargetID = 0;
        QueryTarget = 0xFF;
        ThemeID = 0;
    }

    /// <summary>
    /// AQ_CharDataSelector::ReadRequest (0x468880): {BYTE target, name}, then target 7 / 10 / 11
    /// {DWORD ID}, 16 / 18 / 20 {QWORD item serial}, 21 {DWORD theme}, 23 {BYTE status, from,
    /// before, DWORD TidGroupID, BYTE ItemClass}. A short message logs "CharData Request Message
    /// is invalid!!" and a name that fails the injection check gives result 5; a name with a
    /// blank fails after the description is built.
    /// </summary>
    public override bool ReadRequest(Msg msg, uint dwRelayID)
    {
        if (!base.ReadRequest(msg, dwRelayID))
            return false;
        try
        {
            QueryTarget = msg.ReadByte();
            Name = msg.ReadString();
            switch (QueryTarget)
            {
                case 7:
                case 10:
                case 11:
                    TargetID = msg.ReadUInt32();
                    break;
                case 16:
                case 18:
                case 20:
                    ItemSerial = msg.ReadUInt64();
                    break;
                case 21:
                    ThemeID = msg.ReadUInt32();
                    break;
                case 23:
                    Status = msg.ReadByte();
                    RegDateFrom = msg.ReadString();
                    RegDateBefore = msg.ReadString();
                    TidGroupID = msg.ReadUInt32();
                    ItemClass = msg.ReadByte();
                    break;
            }
        }
        catch (MsgReadException)
        {
            Log.Printf(LogFlags.Warning, "CharData Request Message is invalid!!");
            Result = AdminQueryResults.Injection;
            return false;
        }
        if (ShardDb.CheckSqlInjection(Name, out _) == 1)
        {
            Result = AdminQueryResults.Injection;
            return false;
        }
        Desc = BuildDescription(QueryTarget, Name);
        return !Name.Contains(' ');
    }

    /// <summary>
    /// AQ_CharDataSelector::BuildDescription (0x46bbb0): "Querying Data of Character (&lt;target&gt;)
    /// : [ CharName &lt;name&gt; ]" (GuildName for target 11).
    /// </summary>
    public static string BuildDescription(byte byTarget, string name)
    {
        string target = byTarget switch
        {
            1 => " (Information)",
            2 => " (Equiped Items)",
            3 => " (Inventory Items)",
            4 => " (COS Inventory Items)",
            5 => " (Quest Information)",
            6 => " (Skill Information)",
            7 => " (Chest Items)",
            8 => " (Guild Information)",
            11 => " (Guild Chest Items)",
            12 => " (TrainingCamp Information)",
            14 => " (Avatar Inventory Items)",
            21 => " (Collection Book)",
            _ => " (INVALID!!!)",
        };
        string prefix = byTarget == 11 ? " : [ GuildName " : " : [ CharName ";
        return "Querying Data of Character" + target + prefix + name + " ]";
    }

    /// <summary>
    /// AQ_CharDataSelector::Execute (0x468aa0): the response {description}, then the query of the
    /// target; an unknown target logs "Unknown QueryTarget is Request!!! [target]" (result 11).
    /// </summary>
    public override bool Execute()
    {
        BeginResponse(ResponseOpcode);
        Response!.WriteString(Desc);
        switch (QueryTarget)
        {
            case 1:
                return QueryCharInfo();
            case 2:
            case 3:
            case 4:
            case 7:
            case 11:
            case 14:
            case 16:
                return QueryItems();
            case 5:
                return QueryQuests();
            case 6:
                return QuerySkills();
            case 8:
                return QueryGuild();
            case 9:
            case 10:
                return QueryPetDetail();
            case 12:
                return QueryTrainingCamp();
            case 18:
                return QueryItemDetail();
            case 20:
                return QueryItemExtra();
            case 21:
                return QueryCollectionBook();
            case 22:
                return QueryOpenMarketByChar();
            case 23:
                return QueryOpenMarketByDate();
            default:
                Result = AdminQueryResults.UnknownTarget;
                Log.Printf(LogFlags.Warning, $"Unknown QueryTarget is Request!!! [{QueryTarget}]");
                return false;
        }
    }

    /// <summary>The {BYTE 1, BYTE target} head of a successful answer.</summary>
    private void WriteOkHead() => Response!.WriteByte(AdminQueryResults.Ok).WriteByte(QueryTarget);

    /// <summary>The table of a slot (the inlined CDBConnPool_GetConnAt).</summary>
    private DBTable? Table(ShardTableSlot slot) => Services.Db.GetTable(slot);

    /// <summary>GM_FormatTimestamp (0x46fc50): "%d-%d-%d %d:%d:%d".</summary>
    public static string FormatTimestamp(in DBTimestamp time) =>
        $"{time.Year}-{time.Month}-{time.Day} {time.Hour}:{time.Minute}:{time.Second}";

    /// <summary>An __int64 as its 8 little-endian bytes.</summary>
    private static void WriteInt64(MassiveMsg msg, long value) =>
        msg.WriteUInt32((uint)value).WriteUInt32((uint)((ulong)value >> 32));

    /// <summary>A float as its 4 bytes.</summary>
    private static void WriteSingle(MassiveMsg msg, float value) => msg.WriteUInt32(BitConverter.SingleToUInt32Bits(value));
}
