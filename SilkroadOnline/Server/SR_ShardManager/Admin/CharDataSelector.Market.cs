using OpenVSRO.BSLib.DB;
using OpenVSRO.ServerCommon.Db;
using OpenVSRO.ServerCommon.Records;

namespace OpenVSRO.ShardManager.Admin;

/// <summary>The open market rows of an account or of a date range (targets 22 and 23).</summary>
public sealed partial class CharDataSelectorQuery
{
    /// <summary>
    /// AQ_CharDataSelector_WriteOpenMarketRows (0x46d3f0): per _OpenMarket row {JID, PersnalID,
    /// name, BYTE Status, RefItemID, TidGroupID, BYTE ItemClass, QWORD ItemID, SellCnt, RegDate,
    /// EndDate (16 bytes each), QWORD Price, QWORD Deposit, UseCash, QWORD Serial64}.
    /// </summary>
    public static void WriteOpenMarketRows(MassiveMsg msg, IReadOnlyList<InstanceOpenMarket> rows)
    {
        foreach (InstanceOpenMarket row in rows)
        {
            msg.WriteInt32(row.JID);
            msg.WriteInt32(row.PersnalID);
            msg.WriteString(row.CharName16);
            msg.WriteByte(row.Status);
            msg.WriteInt32(row.RefItemID);
            msg.WriteInt32(row.TidGroupID);
            msg.WriteByte(row.ItemClass);
            WriteInt64(msg, row.ItemID);
            msg.WriteInt32(row.SellCnt);
            AdminQueryText.WriteTimestamp(msg, row.RegDate);
            AdminQueryText.WriteTimestamp(msg, row.EndDate);
            WriteInt64(msg, row.Price);
            WriteInt64(msg, row.Deposit);
            msg.WriteInt32(row.UseCash);
            WriteInt64(msg, row.Serial64);
        }
    }

    /// <summary>
    /// QueryOpenMarketByChar (0x46d530, target 22): <see cref="DBLoaders.LoadOpenMarket"/> of the
    /// name as {1, target, DWORD count, <see cref="WriteOpenMarketRows"/>}.
    /// </summary>
    private bool QueryOpenMarketByChar()
    {
        List<InstanceOpenMarket> rows = [];
        Result = DBLoaders.LoadOpenMarket(Services.Db, rows, Name);
        if (Result != AdminQueryResults.Ok)
            return false;
        WriteOkHead();
        Response!.WriteUInt32((uint)rows.Count);
        WriteOpenMarketRows(Response, rows);
        Table(ShardTableSlot.OpenMarket)?.FreeRecords(rows);
        return true;
    }

    /// <summary>
    /// The statement of target 23: the rows of a status and TidGroupID (and ItemClass, when not 0)
    /// registered in the range; the two dates go in with their quotes doubled (the original puts
    /// them in as they are).
    /// </summary>
    public static string BuildOpenMarketByDateSql(byte byStatus, uint dwTidGroupID, byte byItemClass, string from, string before)
    {
        string escFrom = AdminQueryText.EscapeSqlQuotes(from);
        string escBefore = AdminQueryText.EscapeSqlQuotes(before);
        int nTidGroupID = (int)dwTidGroupID;
        if (byItemClass != 0)
        {
            return "SELECT OM.* FROM [dbo].[_OpenMarket] OM WITH(NOLOCK) JOIN [dbo].[_RefObjCommon] " +
                $"COM WITH(NOLOCK) \t\t\t\t\t\t\tON OM.RefItemID=COM.ID WHERE OM.Status={byStatus} AND " +
                $"OM.TidGroupID={nTidGroupID} AND OM.ItemClass={byItemClass} AND (OM.RegDate >= '{escFrom}' AND OM.RegDate < " +
                $"'{escBefore}')";
        }
        return "SELECT OM.* FROM [dbo].[_OpenMarket] OM WITH(NOLOCK) JOIN [dbo].[_RefObjCommon] " +
            $"COM WITH(NOLOCK) \t\t\t   ON OM.RefItemID=COM.ID WHERE OM.Status={byStatus} AND " +
            $"OM.TidGroupID={nTidGroupID} AND (OM.RegDate >= '{escFrom}' AND OM.RegDate < '{escBefore}')";
    }

    /// <summary>
    /// QueryOpenMarketByDate (0x46d680, target 23): <see cref="BuildOpenMarketByDateSql"/>
    /// (connection 4) as {1, target, DWORD count, <see cref="WriteOpenMarketRows"/>}; a failed
    /// select keeps result 2.
    /// </summary>
    private bool QueryOpenMarketByDate()
    {
        DBTable? table = Table(ShardTableSlot.OpenMarket);
        if (table == null)
        {
            Diagnostics.AssertFail("AQ_CharDataSelector::QueryOpenMarketByDate: no table");
            Result = AdminQueryResults.Failed;
            return false;
        }
        List<InstanceOpenMarket> rows = [];
        string query = BuildOpenMarketByDateSql(Status, TidGroupID, ItemClass, RegDateFrom, RegDateBefore);
        if (table.SelectCustom(query, DBLoaders.Connection, rows, 0) == 0)
        {
            table.FreeRecords(rows);
            return false;
        }
        WriteOkHead();
        Response!.WriteUInt32((uint)rows.Count);
        WriteOpenMarketRows(Response, rows);
        table.FreeRecords(rows);
        return true;
    }
}
