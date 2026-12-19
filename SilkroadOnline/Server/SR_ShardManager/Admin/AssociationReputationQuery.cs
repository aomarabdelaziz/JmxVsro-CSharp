using OpenVSRO.BSLib.DB;

namespace OpenVSRO.ShardManager.Admin;

/// <summary>
/// AQ_AssociationReputation (AdminQueryJobs.cpp; 0x6C bytes): runs the statement of
/// <see cref="Temples.AssociationReputationManager.QueueDBUpdate"/> on the shard DB (connection 0).
/// No answer to the console: OnComplete and OnFail are the shared "return true" (0x69bb10).
/// </summary>
public sealed class AssociationReputationQuery : AdminQueryJob
{
    /// <summary>+50 m_strQuery.</summary>
    public string Query { get; set; } = string.Empty;

    /// <summary>DB_UpdateAssociationReputation: "exec _UpdateAssociationReputation anubis hunter, robber, haroeris hunter, robber".</summary>
    public static string BuildQuery(int nAnubisHunter, int nAnubisRobber, int nHaroerisHunter, int nHaroerisRobber) =>
        $"exec _UpdateAssociationReputation {nAnubisHunter}, {nAnubisRobber}, {nHaroerisHunter}, {nHaroerisRobber}";

    /// <summary>0x465690: the statement through a DBQuery on connection 0; false when it fails.</summary>
    public override bool Execute()
    {
        DBQuery query = new(Services.Db.Session, 0, 4);
        return query.ExecuteFormat(Query) >= 0;
    }

    /// <summary>0x69bb10: nothing to answer.</summary>
    public override bool OnComplete() => true;

    /// <summary>0x69bb10: nothing to answer.</summary>
    public override bool OnFail() => true;
}
