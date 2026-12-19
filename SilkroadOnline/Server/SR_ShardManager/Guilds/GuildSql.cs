using OpenVSRO.BSLib.DB;

namespace OpenVSRO.ShardManager.Guilds;

/// <summary>
/// The guild statements on the shard DB (the static helpers of Guild.cpp and
/// GuildCommonShard.cpp). The guild code runs them on the main thread, as the original does
/// (connection 7 for the procedures and updates, 6 for the selects). The two exec methods are
/// virtual so a test can stand in for the database.
/// </summary>
public class GuildSql(ShardServices services)
{
    /// <summary>GUILD_DB_CONN: the connection of the procedures and updates.</summary>
    public const int Conn = 7;
    /// <summary>GUILD_DB_SELECT_CONN: the connection of the selects.</summary>
    public const int SelectConn = 6;

    /// <summary>The services of the shard.</summary>
    protected ShardServices Services => services;

    /// <summary>
    /// CDatabase::ExecDirectWithReturnValue on connection 7: with <paramref name="bReturnValue"/>
    /// (DBEXEC_RETURN_INT) the int output parameter 1 into <paramref name="value"/>.
    /// </summary>
    public virtual int ExecDirectWithReturnValue(string sql, bool bReturnValue, out long value) =>
        Database.ExecDirectWithReturnValue(services.Db.Session, Conn, sql, bReturnValue, false, out value);

    /// <summary>CDatabase::ExecDirectWithParams on connection 7.</summary>
    public virtual int ExecDirectWithParams(string sql, IList<DBParam> parameters) =>
        Database.ExecDirectWithParams(services.Db.Session, Conn, sql, parameters);

    /// <summary>
    /// ExecRecordUpdate (Guild.cpp): the UPDATE of one record group (-1: every dirty group) on
    /// connection 7: 0 when nothing could be built, -1 when the statement failed, 1 on success.
    /// </summary>
    public int ExecRecordUpdate(DBRecord record, int nGroup)
    {
        if (record.BuildUpdate(out string sql, nGroup) == 0)
            return 0;
        if ((ExecDirectWithReturnValue(sql, false, out _) & ~1) != 0)
            return -1;
        return 1;
    }

    /// <summary>ExecProcedure (Guild.cpp): a stored procedure with an int return value; false when the statement failed.</summary>
    public bool ExecProcedure(string sql, out int nResult)
    {
        nResult = 0;
        if ((ExecDirectWithReturnValue(sql, true, out long value) & ~1) != 0)
            return false;
        nResult = (int)value;
        return true;
    }

    // -- statement texts -----------------------------------------------------------------------

    /// <summary>CGuild::RefreshMemberStatus: "{CALL _GUILD_REFRESHMEMBERSTATUS (guild, char, 1, value)}".</summary>
    public static string RefreshMemberStatus(uint dwGuildID, uint dwCharID, uint dwValue) =>
        $"{{CALL _GUILD_REFRESHMEMBERSTATUS ({(int)dwGuildID}, {(int)dwCharID}, 1, {(int)dwValue})}}";

    /// <summary>CGuild::DBDeleteMember.</summary>
    public static string DeleteMember(uint dwGuildID, uint dwCharID) =>
        $"{{?=CALL _GUILD_DELMEMBER ({(int)dwGuildID}, {(int)dwCharID})}}";

    /// <summary>CGuild::DBDeleteGuild.</summary>
    public static string DeleteGuild(int nGuildID, uint dwCharID) =>
        $"{{?=CALL _GUILD_DELETEGUILD ({nGuildID}, {(int)dwCharID})}}";

    /// <summary>CGuild::DelegateMaster: guild, old master, new master, 0, 10, 1, 0.</summary>
    public static string DelegateMaster(uint dwGuildID, int nOldMasterCharID, int nNewMasterCharID) =>
        $"{{?=CALL _Guild_Delegate_Master ({(int)dwGuildID}, {nOldMasterCharID}, {nNewMasterCharID}, 0, 10, 1, 0)}}";

    /// <summary>CGuild::DBIsMasterCandidates (no blank before the bracket, as the original).</summary>
    public static string IsMasterCandidate(uint dwCharID) =>
        $"{{?=CALL _Guild_Is_Master_Candidators({(int)dwCharID})}}";

    /// <summary>CAlliance::DBRemove.</summary>
    public static string AllianceRemove(int nAllianceID) => $"{{?=CALL _AllianceRemove ({nAllianceID})}}";

    /// <summary>CGuildManager::DBIsExistingGuildName.</summary>
    public static string IsExistingGuildName(string name) => $"{{?=CALL _Guild_IsExistingGuildName ('{name}')}}";

    /// <summary>CGuildManager::DBCreateGuild.</summary>
    public static string CreateGuild(string name, uint dwCharID) => $"{{?=CALL _Guild_Create ('{name}',{(int)dwCharID})}}";

    /// <summary>CGuildManager::DBAddMember: member class 10.</summary>
    public static string AddMember(uint dwGuildID, uint dwCharID) =>
        $"{{?=CALL _Guild_AddMember ({(int)dwGuildID},{(int)dwCharID},10,0)}}";

    /// <summary>CGuildManager::DBCreateUnion.</summary>
    public static string AllianceCreate(uint dwMasterGuildID, uint dwMemberGuildID) =>
        $"{{?=CALL _AllianceCreate ({(int)dwMasterGuildID}, {(int)dwMemberGuildID})}}";

    /// <summary>CGuildManager::DBBeginGuildWar without an end time (duration 0x7FFFFFFF).</summary>
    public static string GuildWarBeginNoEnd(byte byWarType, byte byVictoryPointIndex, int nLodgedGold, int nGuild1, int nGuild2,
                                            int nMaster1, int nMaster2) =>
        $"{{?=CALL _GuildWar_Begin ({byWarType}, {byVictoryPointIndex}, {nLodgedGold},NULL, {nGuild1}, {nGuild2}, {nMaster1}, {nMaster2})}}";

    /// <summary>CGuildManager::DBBeginGuildWar with the end time 'y-m-d h:m:s'.</summary>
    public static string GuildWarBegin(byte byWarType, byte byVictoryPointIndex, int nLodgedGold, in DBTimestamp end, int nGuild1,
                                       int nGuild2, int nMaster1, int nMaster2) =>
        $"{{?=CALL _GuildWar_Begin ({byWarType}, {byVictoryPointIndex}, {nLodgedGold},'{end.Year}-{end.Month}-{end.Day} " +
        $"{end.Hour}:{end.Minute}:{end.Second}', {nGuild1}, {nGuild2}, {nMaster1}, {nMaster2})}}";

    /// <summary>CGuildManager::DBEndGuildWar.</summary>
    public static string GuildWarEnd(uint dwWarID, uint dwWinnerGuildID, int nLodgedGold) =>
        $"{{?=CALL _GuildWar_EndOfWar ({(int)dwWarID},{(int)dwWinnerGuildID},{nLodgedGold})}}";

    /// <summary>CGuildManager::OnCombatResult.</summary>
    public static string GuildWarCombatResult(uint dwWarID, byte bySide, int nPoint, int nKillerGuildID, uint dwKillerCharID,
                                              int nVictimGuildID, uint dwVictimCharID) =>
        $"{{?=CALL _GuildWar_AccountCombatResult ({(int)dwWarID},{bySide},{nPoint},{nKillerGuildID},{(int)dwKillerCharID}," +
        $"{nVictimGuildID},{(int)dwVictimCharID})}}";

    /// <summary>CGuildManager::AddGPHistoryForCharacter: two output parameters (result, new row ID), then guild, char, GP, reason.</summary>
    public static string AddGPHistory(uint dwGuildID, uint dwCharID, int nGP, byte byReason) =>
        $"{{CALL _AddGPHistory ( ?, ?, {(int)dwGuildID}, {(int)dwCharID}, {nGP}, {byReason} )}}";

    /// <summary>CGuildManager::DBDeleteGPHistory and CGuildCommon::Initialize.</summary>
    public static string DeleteGPHistory(int nGuildID) => $"{{?=CALL _DeleteGPHistory ({nGuildID})}}";

    /// <summary>CGuild::ResetSiegeAuthority.</summary>
    public static string ResetSiegeAuthority(uint dwGuildID) => $"{{?=CALL _Guild_ResetSiegeAuthority ({(int)dwGuildID})}}";

    /// <summary>CGuildCommon::Initialize: the GP history of the last 30 days, newest first.</summary>
    public static string SelectGPHistory(int nGuildID) =>
        $"SELECT TOP 100 * FROM _GPHistory WHERE GuildID = {nGuildID} AND UsedTime >= ( GETDATE() - 30 ) ORDER BY ID DESC";

    /// <summary>"WHERE GuildID = %d" (CGuildCommon::Initialize).</summary>
    public static string WhereGuildID(int nGuildID) => $"WHERE GuildID = {nGuildID}";

    /// <summary>"WHERE GuildID = %d AND CharID = %d" (CGuildCommon::LoadMemberRecord).</summary>
    public static string WhereGuildAndChar(uint dwGuildID, uint dwCharID) => $"WHERE GuildID = {(int)dwGuildID} AND CharID = {(int)dwCharID}";

    /// <summary>"WHERE ID = %d" (LoadGuildById, LoadAllianceById, AddGPHistoryForCharacter).</summary>
    public static string WhereID(int nID) => $"WHERE ID = {nID}";
}
