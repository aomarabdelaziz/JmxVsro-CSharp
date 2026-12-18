using OpenVSRO.BSLib.DB;

namespace OpenVSRO.GlobalManager.Users;

/// <summary>The franchise (PC bang) addresses of the account DB.</summary>
public static class FranchiseAddressQuery
{
    /// <summary>"select ip, capacity from SK_gamebang_ip"; null when the query fails.</summary>
    public static List<(uint IP, short Capacity)>? Load(DBSessionMgr? accountDb)
    {
        List<(uint IP, short Capacity)> rows = [];
        DBQuery query = new(accountDb, 1, 6)
        {
            Query = "select ip, capacity from SK_gamebang_ip",
            Trigger = q =>
            {
                if (!q.RowFetched)
                {
                    Array.Clear(q.Buffer);
                    return true;
                }
                DBRowReader row = q.Row();
                rows.Add((row.ReadUInt32(), row.ReadInt16()));
                return true;
            },
        };
        return query.ExecuteSingleSelect() < 0 ? null : rows;
    }
}
