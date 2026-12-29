using System.Globalization;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Items;

/// <summary>
/// AQ_ItemQuotation (AsyncQuery_ItemQuotation.cpp; job type 27): the quotations of the trade goods
/// an NPC deals in (_ITEMQUOTATION, table 9), for the 0x74D4 request. The answer is 0xB4D4
/// (OnItemQuotationLoaded, GObjPC.cpp:1565).
/// </summary>
public sealed class ItemQuotationJob(Game game) : OverlapJobLocal
{
    /// <summary>The answer of the request.</summary>
    public const ushort MsgAnswer = 0xB4D4;

    /// <summary>+m_dwJID: the player.</summary>
    public uint JID { get; private set; }
    /// <summary>+m_dwNpcID: the NPC (AssocNPC).</summary>
    public uint NpcID { get; private set; }
    /// <summary>+m_listRecord: the selected quotations.</summary>
    public List<InstanceQuot> Records { get; } = [];

    /// <summary>AQ_ItemQuotation::Init: the type, the JID and the NPC. Always true.</summary>
    public bool Init(uint dwNpcID, uint dwJID)
    {
        Init(game.Services.HasMain ? game.Services.Main.MainTask : null);
        AcquireId();
        JID = dwJID;
        NpcID = dwNpcID;
        return true;
    }

    /// <inheritdoc/>
    public override bool Prepare() => true;

    /// <summary>
    /// AQ_ItemQuotation::Execute: the quotations of the NPC in service ("WHERE AssocNPC=%d and Service
    /// &lt;&gt; 0", table 9); a failed select asserts.
    /// </summary>
    public override bool Execute()
    {
        game.CountQuery();
        string clause = string.Create(CultureInfo.InvariantCulture, $"WHERE AssocNPC={unchecked((int)NpcID)} and Service <> 0");
        if (game.Services.Queries.SelectWhere(ShardTableSlot.Quot, clause, Records))
            return true;
        Diagnostics.AssertFail("AQ_ItemQuotation::Execute");
        return false;
    }

    /// <summary>AQ_ItemQuotation::OnPost: the player is busy.</summary>
    public void OnPost() => game.FindPlayerByJID(JID)?.SetAsyncQueryPending(1);

    /// <summary>AQ_ItemQuotation::OnUnpost (sub_465670): the player is free again.</summary>
    public void OnUnpost() => game.FindPlayerByJID(JID)?.SetAsyncQueryPending(0);

    /// <summary>
    /// AQ_ItemQuotation::OnComplete: CGObjPC::OnAsyncQueryResult (job, TRUE) of the player of the JID;
    /// OnQuerySucceeded (type 27): the answer, then OnUnpost.
    /// </summary>
    public override bool OnComplete()
    {
        if (game.FindPlayerByJID(JID) is { } pc)
        {
            SendQuotations(pc, Records, game.Services.RefData);
            OnUnpost();
        }
        return true;
    }

    /// <summary>
    /// AQ_ItemQuotation::OnFail: CGObjPC::OnAsyncQueryResult (job, FALSE); OnQueryFailed (type 27):
    /// the answer with no quotations, then "AQ Failed! Log out!!" and the player is disconnected.
    /// </summary>
    public override bool OnFail()
    {
        if (game.FindPlayerByJID(JID) is { } pc)
        {
            if (pc.AllocClientMsg(MsgAnswer) is { } msg)
            {
                msg.WriteUInt16(0);
                pc.SendClientMsg(msg);
            }
            Diagnostics.Log(LogFlags.Fatal, "AQ Failed! Log out!! [AQType: 27]");
            game.DisconnectPlayer(pc, 4);
        }
        return true;
    }

    /// <summary>
    /// OnItemQuotationLoaded (GObjPC.cpp:1565): 0xB4D4 with the count and, per quotation, the
    /// RefItemID and its percent (<see cref="CalcPercent"/>; 0, asserted, for an unknown item). No
    /// quotations asserts (the count 0 is sent).
    /// </summary>
    public static void SendQuotations(PlayerCharacter pc, List<InstanceQuot> records, ReferenceData refData)
    {
        if (records.Count == 0)
            Diagnostics.AssertFail("OnItemQuotationLoaded: no records");
        if (pc.AllocClientMsg(MsgAnswer) is not { } msg)
            return;
        msg.WriteUInt16(unchecked((ushort)records.Count));
        foreach (InstanceQuot quot in records)
        {
            ushort wPercent = 0;
            if (refData.FindRefObj(quot.RefItemID) is not { } refItem)
                Diagnostics.AssertFail("OnItemQuotationLoaded: unknown item");
            else
                wPercent = CalcPercent(quot, unchecked((uint)refItem.Price));
            msg.WriteInt32(quot.RefItemID).WriteUInt16(wPercent);
        }
        pc.SendClientMsg(msg);
    }

    /// <summary>
    /// The quotation percent: BaseQuot less the stock change ((Cur - Base) / Fluctuate / 100),
    /// clamped to Quot_LB .. Quot_UB (a lower bound above the upper one is logged and wins), cut to
    /// two decimals and expressed through the price of the item (value * 100 / price), in the
    /// original's float, double and DWORD steps.
    /// </summary>
    /// <remarks>Not in the original (fix): a price of 0 gives 0, where the original divides by zero.</remarks>
    public static ushort CalcPercent(InstanceQuot quot, uint dwPrice)
    {
        float fDelta = (float)((double)unchecked(quot.CurStockAmount - quot.BaseStockAmount) / quot.FluctuateAmount * 0.01);
        float fQuot = quot.BaseQuot - fDelta;
        if (quot.Quot_UB < quot.Quot_LB)
        {
            NetEngineLog.Write(LogFlags.FatalToFile, string.Create(CultureInfo.InvariantCulture,
                $"CLAMP() ==> min({quot.Quot_LB:F3}) exceeded max({quot.Quot_UB:F3}) value), File: D:\\WORK2005\\Source\\SilkroadOnline\\Server\\SR_GameServer\\GObjPC.cpp, Line: 7946"));
            fQuot = quot.Quot_LB;
        }
        if (quot.Quot_LB > fQuot)
            fQuot = quot.Quot_LB;
        else if (!(quot.Quot_UB > fQuot))
            fQuot = quot.Quot_UB;
        if (dwPrice == 0)
            return 0;
        uint dwCents = unchecked((uint)(long)(fQuot * 100.0));
        float fCut = (float)(dwCents / 100.0);
        uint dwValue = unchecked((uint)(long)(fCut * (double)dwPrice));
        return unchecked((ushort)(dwValue * 100 / dwPrice));
    }

    /// <summary>AQ_ItemQuotation::ReleaseId: the JID, the NPC and the records.</summary>
    public override void ReturnToPool()
    {
        base.ReturnToPool();
        JID = 0;
        NpcID = 0;
        Records.Clear();
    }
}
