using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Billing;
using JmxVsro.ServerFramework;

namespace JmxVsro.GameServer.Objects;

/// <summary>
/// AQ_GDBSelector (AsyncQuery_GDBSelector.cpp; job type 9): the silk of a player read from the
/// billing pages of the multi farm manager (billing_silkdatacall.asp,
/// <see cref="CgiCallForMultiFarmManager.GetSilkData"/>) when the player enters the world; the
/// answer sets the three amounts (<see cref="PlayerCharacter.SetSilk"/>, sent as 0x3153).
/// </summary>
/// <remarks>The original keeps the job in a class pool; the port makes one per player entry.</remarks>
public sealed class SilkSelectJob(Game game) : OverlapJobLocal
{
    /// <summary>AQ_TYPE_GDB_SELECTOR.</summary>
    public const int QueryType = 9;

    private static int s_nNoKeyNoted;

    /// <summary>+28 m_dwJID: the player.</summary>
    public uint JID { get; private set; }
    /// <summary>+2C m_nSilk: the first value of the billing answer.</summary>
    public int Silk { get; private set; }
    /// <summary>+30 m_nSilkGift: the second.</summary>
    public int SilkGift { get; private set; }
    /// <summary>+34 m_nSilkPoint: the third.</summary>
    public int SilkPoint { get; private set; }

    /// <summary>
    /// sub_4501E0 (Init): false for JID 0 (asserted) or when the billing server is not ready
    /// (<see cref="CgiCallForMultiFarmManager.CheckBillingServerState"/>); otherwise the owner task
    /// and the JID.
    /// </summary>
    /// <remarks>
    /// Deviation: without a SilkDataHashKey every answer fails its MD5 check, and the failed job
    /// disconnects the player (OnQueryFailed); so without the key the job is not made (false,
    /// logged once) and the player keeps the silk of 0 the constructor gives.
    /// </remarks>
    public bool Init(uint dwJID)
    {
        if (dwJID == 0)
        {
            Diagnostics.AssertFail("AQ_GDBSelector::Init: no JID");
            return false;
        }
        CgiCallForMultiFarmManager billing = game.Services.Billing;
        if (billing.SilkDataHashKey.Length == 0)
        {
            if (Interlocked.Exchange(ref s_nNoKeyNoted, 1) == 0)
                Diagnostics.Log(LogFlags.Fatal, "SilkDataHashKey is not set in Server.cfg: the silk of the players is not loaded");
            return false;
        }
        if (!billing.CheckBillingServerState())
            return false;
        Init(game.Services.HasMain ? game.Services.Main.MainTask : null);
        JID = dwJID;
        Silk = 0;
        SilkGift = 0;
        SilkPoint = 0;
        AcquireId();
        return true;
    }

    /// <inheritdoc/>
    public override bool Prepare() => true;

    /// <summary>AQ_GDBSelector::vf06 (0x450290, Execute): the silk of the JID; false without a JID or when the billing call fails.</summary>
    public override bool Execute()
    {
        if (JID == 0)
            return false;
        game.CountQuery();
        if (!game.Services.Billing.GetSilkData(JID, out int nSilk, out int nSilkGift, out int nSilkPoint))
            return false;
        Silk = nSilk;
        SilkGift = nSilkGift;
        SilkPoint = nSilkPoint;
        return true;
    }

    /// <summary>
    /// sub_450320 (OnComplete): the player of the JID gets the amounts (OnSilkSelected, GObjPC.cpp:976:
    /// SetSilk, sent). True.
    /// </summary>
    public override bool OnComplete()
    {
        game.FindPlayerByJID(JID)?.SetSilk(Silk, SilkGift, SilkPoint, 1);
        return true;
    }

    /// <summary>
    /// AQ_GDBSelector::vf08 (0x450350, OnFail): "Silk Data Loading Failed [JID: %d]", then the player
    /// of the JID fails the query (OnQueryFailed, no case of type 9: "AQ Failed! Log out!! [AQType:
    /// 9]" and a disconnect, 4). True.
    /// </summary>
    public override bool OnFail()
    {
        Diagnostics.Log(LogFlags.Warning, $"Silk Data Loading Failed [JID: {unchecked((int)JID)}]");
        if (game.FindPlayerByJID(JID) is { } pc)
        {
            Diagnostics.Log(LogFlags.Warning, $"AQ Failed! Log out!! [AQType: {QueryType}]");
            game.DisconnectPlayer(pc, 4);
        }
        return true;
    }

    /// <summary>
    /// The post of CGObjPC::OnTownGuardCreated (GObjPC.cpp:2899): the job on the first overlap task;
    /// a job that is not made or not posted goes back. False then.
    /// </summary>
    public static bool Post(Game game, uint dwJID)
    {
        SilkSelectJob job = new(game);
        if (job.Init(dwJID) && game.Services.HasMain
            && game.Services.Main.OverlapTasks[0] is { } task && game.Services.Main.PostJobToTask(job, task))
        {
            return true;
        }
        job.ReturnToPool();
        return false;
    }

    /// <summary>AQ_GDBSelector::ReleaseId (vf02, 0x450270): the JID and the amounts are cleared.</summary>
    public override void ReturnToPool()
    {
        JID = 0;
        Silk = 0;
        SilkGift = 0;
        SilkPoint = 0;
        base.ReturnToPool();
    }
}
