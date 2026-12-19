using OpenVSRO.BSLib.DB;

namespace OpenVSRO.ShardManager.TrainingCamps;

/// <summary>
/// The training camp statements on the shard DB (TrainingCamp.cpp). The camps run them on the main
/// thread, as the original does: the _TRAINING_CAMP_* procedures and the camp update on connection
/// 7 (ShardExec), the selects on connection 6 (<see cref="ServerCommon.TrainingCamp.TrainingCampCommon"/>).
/// The exec method is virtual so a test can stand in for the database.
/// </summary>
public class TrainingCampSql(ShardServices services)
{
    /// <summary>The connection of the procedures and updates.</summary>
    public const int Conn = 7;

    /// <summary>The services of the shard.</summary>
    protected ShardServices Services => services;

    /// <summary>
    /// CDatabase::ExecDirectWithReturnValue on connection 7: with <paramref name="bReturnValue"/>
    /// (flags 3: DBEXEC_RETURN_INT wins) the int output parameter 1 into <paramref name="value"/>;
    /// without it (flags 0 / 1 without a value) no parameter is bound.
    /// </summary>
    public virtual int ExecDirectWithReturnValue(string sql, bool bReturnValue, out long value) =>
        Database.ExecDirectWithReturnValue(services.Db.Session, Conn, sql, bReturnValue, false, out value);

    /// <summary>ShardExec (flags 3): the statement with its int return value in <paramref name="nValue"/>; the exec result.</summary>
    public int Exec(string sql, out int nValue)
    {
        int nResult = ExecDirectWithReturnValue(sql, true, out long value);
        nValue = (int)value;
        return nResult;
    }

    // -- statement texts -----------------------------------------------------------------------

    /// <summary>CTrainingCamp::RefreshMemberStatus: "{CALL _TRAINING_CAMP_REFRESHMEMBERSTATUS (%d, %d, %d, %d)}".</summary>
    public static string RefreshMemberStatus(uint dwCampID, uint dwCharID, byte byType, uint dwValue) =>
        $"{{CALL _TRAINING_CAMP_REFRESHMEMBERSTATUS ({(int)dwCampID}, {(int)dwCharID}, {byType}, {(int)dwValue})}}";

    /// <summary>CTrainingCamp::DBDelMember: "{?=CALL _TRAINING_CAMP_DELMEMBER (%d, %d, %d)}".</summary>
    public static string DelMember(uint dwCampID, uint dwCharID, byte byKicked) =>
        $"{{?=CALL _TRAINING_CAMP_DELMEMBER ({(int)dwCampID}, {(int)dwCharID}, {byKicked})}}";

    /// <summary>CTrainingCamp::DBMemberGraduate: "{?=CALL _TRAINING_CAMP_MEMBER_GRADUATE (%d, %d, %d)}".</summary>
    public static string MemberGraduate(uint dwCampID, uint dwCharID, int nHonor) =>
        $"{{?=CALL _TRAINING_CAMP_MEMBER_GRADUATE ({(int)dwCampID}, {(int)dwCharID}, {nHonor})}}";

    /// <summary>CTrainingCampManager::DBDeleteCamp: "{?=CALL _TRAINING_CAMP_DELCAMP (%d, %d)}".</summary>
    public static string DelCamp(uint dwCampID, uint dwCharID) =>
        $"{{?=CALL _TRAINING_CAMP_DELCAMP ({(int)dwCampID}, {(int)dwCharID})}}";

    /// <summary>CTrainingCamp::DBCreateCamp: "{?=CALL _TRAINING_CAMP_CREATE (%d)}".</summary>
    public static string CreateCamp(uint dwCharID) => $"{{?=CALL _TRAINING_CAMP_CREATE ({(int)dwCharID})}}";

    /// <summary>CTrainingCamp::DBAddMember: "{?=CALL _TRAINING_CAMP_ADDMEMBER (%d,%d)}" (no blank after the comma).</summary>
    public static string AddMember(uint dwCampID, uint dwCharID) =>
        $"{{?=CALL _TRAINING_CAMP_ADDMEMBER ({(int)dwCampID},{(int)dwCharID})}}";

    /// <summary>CTrainingCamp::DBIsHonorUpdateNeeded.</summary>
    public const string HonorUpdateNeeded = "{?=CALL _TRAINING_CAMP_STARTUP_HONOR_UPDATE_NEEDED}";

    /// <summary>CTrainingCamp::DBUpdateHonorRank.</summary>
    public const string UpdateHonorRank = "{?=CALL _TRAINING_CAMP_UPDATEHONORRANK}";
}
