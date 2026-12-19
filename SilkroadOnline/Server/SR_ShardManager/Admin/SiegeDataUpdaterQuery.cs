using OpenVSRO.ServerCommon.Db;
using OpenVSRO.ServerCommon.Records;
using OpenVSRO.ShardManager.Protocol;

namespace OpenVSRO.ShardManager.Admin;

/// <summary>
/// AQ_SiegeDataUpdater (0x401F, AdminQueryJobs.h): the introduction of a siege fortress or its
/// modification permission: the request reading and Execute (AdminQueryJobs.cpp), the update and
/// its two game server notices (SiegeDataUpdaterWorld1.cpp).
/// </summary>
public sealed class SiegeDataUpdaterQuery : AdminQueryJob
{
    /// <summary>The update group of the introduction.</summary>
    public const int GroupIntroduction = 7;
    /// <summary>The update group of the introduction modification permission.</summary>
    public const int GroupIntroPermission = 10;

    /// <summary>m_Fortress: the fortress row with the changed column.</summary>
    public InstanceSiegeFortress Fortress { get; set; } = new();
    /// <summary>m_byQueryTarget: 0 the introduction, 1 the permission.</summary>
    public byte QueryTarget { get; set; }
    /// <summary>m_dwFortressID.</summary>
    public uint FortressID { get; set; }
    /// <summary>m_strIntroduction.</summary>
    public string Introduction { get; set; } = string.Empty;
    /// <summary>m_byIntroPermission.</summary>
    public byte IntroPermission { get; set; }

    /// <summary>AQ_OPCODE_SIEGE_DATA_UPDATE.</summary>
    public const ushort ResponseOpcode = 0x801F;

    /// <summary>m_strDesc.</summary>
    public string Desc { get; set; } = string.Empty;

    /// <summary>AQ_SiegeDataUpdater::ReleaseId: no description and introduction, target and fortress 0.</summary>
    public override void ReturnToPool()
    {
        base.ReturnToPool();
        Desc = string.Empty;
        Introduction = string.Empty;
        QueryTarget = 0;
        FortressID = 0;
    }

    /// <summary>
    /// AQ_SiegeDataUpdater::ReadRequest (AdminQueryJobs.cpp): {BYTE target, DWORD fortress, then
    /// for target 0 the introduction (an SQL injection is logged and refused), for target 1 BYTE
    /// permission}; the column goes into the fortress row with its dirty bit. A short message
    /// logs "UpdateSiegeData Request Message is invalid!!" (result 5). The description: "Siege
    /// Data (Introduction)", " (Introduction Modification Permission)" or " (INVALID!!!)".
    /// </summary>
    public override bool ReadRequest(Msg msg, uint dwRelayID)
    {
        if (!base.ReadRequest(msg, dwRelayID))
            return false;
        try
        {
            Desc = string.Empty;
            QueryTarget = msg.ReadByte();
            FortressID = msg.ReadUInt32();
            if (FortressID != (uint)Fortress.FortressID)
                Fortress.FortressID = (int)FortressID;
            if (QueryTarget == 0)
            {
                Introduction = msg.ReadString();
                if (ShardDb.CheckSqlInjection(Introduction, out _) == 1)
                {
                    Log.Printf(LogFlags.FatalToFile, $"SMC AQ_SiegeDataUpdater QueryTarget[{QueryTarget}] Injection[{Introduction}]");
                    return false;
                }
                Fortress.SetIntroduction(Introduction);
            }
            else if (QueryTarget == 1)
            {
                IntroPermission = msg.ReadByte();
                Fortress.SetIntroModifyPermission(IntroPermission);
            }
        }
        catch (MsgReadException)
        {
            Log.Printf(LogFlags.FatalToFile, "UpdateSiegeData Request Message is invalid!!");
            Result = AdminQueryResults.Injection;
            return false;
        }
        Desc = BuildDescription(QueryTarget);
        return true;
    }

    /// <summary>The description of the target (AQ_SiegeDataUpdater::ReadRequest).</summary>
    public static string BuildDescription(byte byTarget) => "Siege Data" + byTarget switch
    {
        0 => " (Introduction)",
        1 => " (Introduction Modification Permission)",
        _ => " (INVALID!!!)",
    };

    /// <summary>
    /// AQ_SiegeDataUpdater::Execute (AdminQueryJobs.cpp): the response {description}; a target
    /// above 1 logs "Unknown UpdateSiegeData QueryTarget" (result 11), otherwise
    /// <see cref="ExecuteAndReply"/>.
    /// </summary>
    public override bool Execute()
    {
        BeginResponse(ResponseOpcode);
        Response!.WriteString(Desc);
        if (QueryTarget > 1)
        {
            Result = AdminQueryResults.UnknownTarget;
            Log.Printf(LogFlags.FatalToFile, $"Unknown UpdateSiegeData QueryTarget [{QueryTarget}]");
            return false;
        }
        return ExecuteAndReply();
    }

    /// <summary>AQ_SiegeDataUpdater::BroadcastIntroduction_3542 (0x401ad0): {0, fortress, text} to the running game servers.</summary>
    public static Msg BuildIntroduction(uint dwFortressID, string text) =>
        new Msg(ShardOpcodes.SiegeIntroduction).WriteByte(0).WriteUInt32(dwFortressID).WriteString(text);

    /// <summary>AQ_SiegeDataUpdater::BroadcastIntroPermission_3542 (0x401b50): {1, fortress, BYTE permission}.</summary>
    public static Msg BuildIntroPermission(uint dwFortressID, byte byPermission) =>
        new Msg(ShardOpcodes.SiegeIntroduction).WriteByte(1).WriteUInt32(dwFortressID).WriteByte(byPermission);

    /// <summary>
    /// AQ_SiegeDataUpdater::ExecuteAndReply (0x401990): the fortress row updated (group 7 or 10);
    /// on success the response gets {1, target, [permission]} and the game servers the notice.
    /// </summary>
    public bool ExecuteAndReply()
    {
        int nResult = 0;
        OpenVSRO.BSLib.DB.DBTable? table = Services.Db.GetTable(ShardTableSlot.SiegeFortress);
        if (table != null && QueryTarget == 0)
            nResult = Fortress.Update(table, GroupIntroduction);
        else if (table != null && QueryTarget == 1)
            nResult = Fortress.Update(table, GroupIntroPermission);
        if ((nResult & ~1) != 0)
        {
            Result = AdminQueryResults.Failed;
            return false;
        }
        Result = AdminQueryResults.Ok;
        Response?.WriteByte(1).WriteByte(QueryTarget);
        if (QueryTarget == 0)
        {
            Services.Main.BroadcastToGameServers(BuildIntroduction(FortressID, Introduction), 0);
        }
        else if (QueryTarget == 1)
        {
            Response?.WriteByte(IntroPermission);
            Services.Main.BroadcastToGameServers(BuildIntroPermission(FortressID, IntroPermission), 0);
        }
        return true;
    }

}
