using System.Globalization;

namespace OpenVSRO.Certification.Data;

// One database of Certification.xml: the ADO.NET string, the ODBC driver, and a connection opened
// on first use and reopened once after a failure.
public sealed class SqlDatabase(string connectionString, string? driver) : IDisposable
{
    private readonly object _sync = new();
    private OdbcClient? _client;

    public string ConnectionString => connectionString;
    public string Name => ConnectionStrings.DatabaseName(connectionString);
    public string Server => ConnectionStrings.ServerName(connectionString);
    public string Driver => string.IsNullOrWhiteSpace(driver) ? ConnectionStrings.PickDriver() : driver.Trim();

    // Runs the action on the open connection; on a failure the connection is reopened and the action
    // tried once more.
    public T Use<T>(Func<OdbcClient, T> action)
    {
        lock (_sync)
        {
            for (int attempt = 0; ; ++attempt)
            {
                _client ??= Open();
                try
                {
                    return action(_client);
                }
                catch (OdbcException) when (attempt == 0)
                {
                    _client.Dispose();
                    _client = null;
                }
            }
        }
    }

    private OdbcClient Open()
    {
        (string odbc, int timeout) = ConnectionStrings.ToOdbc(connectionString, driver);
        return OdbcClient.Open(odbc, timeout);
    }

    // Opens a fresh connection and closes it (the portal's connection test).
    public string Test()
    {
        using OdbcClient c = Open();
        List<ResultSet> r = c.Query("SELECT @@VERSION");
        string version = r.FirstOrDefault()?.Rows.FirstOrDefault()?[0] ?? "";
        return version.Split('\n')[0].Trim();
    }

    public void Dispose()
    {
        lock (_sync)
        {
            _client?.Dispose();
            _client = null;
        }
    }
}

// The queries of Replace.Certification:
//  * SRO_CERTIFICATION, read at start-up: SELECT ... FROM Module / Content / Division / Farm /
//    FarmContent / Shard / ServerMachine / ServerBody / ServerCord;
//  * SRO_CERTIFICATION, on a shard update relayed by the GlobalManager (0x6310):
//    UPDATE Shard SET Name = ? WHERE ID = ?, UPDATE Shard SET MaxUser = ? WHERE ID = ?;
//  * account DB (billing): EXEC @ReturnValue = _GetSilkDataForGameServer <JID>, @SilkOwn OUTPUT,
//    @SilkGift OUTPUT, @Mileage OUTPUT and the four values selected.
public static class CertificationDb
{
    public static readonly (string Table, string Sql)[] TableQueries =
    [
        ("Module", "SELECT ID, Name FROM Module"),
        ("Content", "SELECT ID, Name FROM Content"),
        ("Division", "SELECT ID, Name, DBConfig FROM Division"),
        ("Farm", "SELECT ID, DivisionID, Name, DBConfig FROM Farm"),
        ("FarmContent", "SELECT FarmID, ContentID FROM FarmContent"),
        ("Shard", "SELECT ID, FarmID, ContentID, Name, DBConfig, LogDBConfig, MaxUser, ShardManagerID FROM Shard"),
        ("ServerMachine", "SELECT ID, DivisionID, Name, PublicIP, PrivateIP FROM ServerMachine"),
        ("ServerBody", "SELECT ID, DivisionID, FarmID, ShardID, MachineID, ModuleID, ModuleType, CertifierID, BindPort FROM ServerBody"),
        ("ServerCord", "SELECT ID, ChildID, ParentID, BindType FROM ServerCord"),
    ];

    // Reads the nine certification tables (read-only).
    public static Topology LoadTopology(SqlDatabase db, string certModule) =>
        db.Use(c => FromTables(TableQueries.ToDictionary(q => q.Table, q => Rows(c, q.Table, q.Sql)), certModule));

    private static List<string?[]> Rows(OdbcClient c, string table, string sql)
    {
        try
        {
            return c.Query(sql).FirstOrDefault()?.Rows ?? [];
        }
        catch (OdbcException e)
        {
            throw new OdbcException($"{table}: {e.Message}");
        }
    }

    // Builds the topology from the rows of each table (columns in the order of TableQueries).
    public static Topology FromTables(Dictionary<string, List<string?[]>> t, string certModule)
    {
        Topology topo = new() { CertModuleName = certModule };
        foreach (string?[] r in t["Module"])
            topo.Modules.Add(new Module(U8(r, 0, "Module"), Str(r, 1)));
        foreach (string?[] r in t["Content"])
            topo.Contents.Add(new Content(U8(r, 0, "Content"), Str(r, 1)));
        foreach (string?[] r in t["Division"])
            topo.Divisions.Add(new Division { Id = U8(r, 0, "Division"), Name = Str(r, 1), DBConfig = Str(r, 2) });
        foreach (string?[] r in t["Farm"])
            topo.Farms.Add(new Farm(U8(r, 0, "Farm"), U8(r, 1, "Farm"), Str(r, 2), Str(r, 3)));
        foreach (string?[] r in t["FarmContent"])
            topo.FarmContents.Add(new FarmContent(U8(r, 0, "FarmContent"), U8(r, 1, "FarmContent")));
        foreach (string?[] r in t["Shard"])
        {
            topo.Shards.Add(new Shard
            {
                Id = U16(r, 0, "Shard"), FarmId = U8(r, 1, "Shard"), ContentId = U8(r, 2, "Shard"), Name = Str(r, 3),
                DBConfig = Str(r, 4), LogDBConfig = Str(r, 5), MaxUser = U16(r, 6, "Shard"), ShardManagerId = U16(r, 7, "Shard"),
            });
        }
        foreach (string?[] r in t["ServerMachine"])
        {
            topo.Machines.Add(new ServerMachine
            {
                Id = U32(r, 0, "ServerMachine"), DivisionId = U8(r, 1, "ServerMachine"), Name = Str(r, 2),
                PublicIP = Str(r, 3), PrivateIP = Str(r, 4),
            });
        }
        foreach (string?[] r in t["ServerBody"])
        {
            topo.Bodies.Add(new ServerBody
            {
                Id = U16(r, 0, "ServerBody"), DivisionId = U8(r, 1, "ServerBody"), FarmId = U8(r, 2, "ServerBody"),
                ShardId = U16(r, 3, "ServerBody"), MachineId = U32(r, 4, "ServerBody"), ModuleId = U8(r, 5, "ServerBody"),
                ModuleType = U8(r, 6, "ServerBody"), CertifierId = U16(r, 7, "ServerBody"), BindPort = U16(r, 8, "ServerBody"),
            });
        }
        foreach (string?[] r in t["ServerCord"])
        {
            topo.Cords.Add(new ServerCord
            {
                Id = U32(r, 0, "ServerCord"), ChildId = U16(r, 1, "ServerCord"), ParentId = U16(r, 2, "ServerCord"),
                BindType = U8(r, 3, "ServerCord"),
            });
        }
        return topo;
    }

    // NULL reads as 0: the stock tables leave DivisionID, FarmID, ShardID and CertifierID NULL where
    // they do not apply (the certification machine and body, the division-level bodies).
    private static long Int(string?[] r, int i, string table)
    {
        string? v = i < r.Length ? r[i] : null;
        if (v == null)
            return 0;
        v = v.Trim();
        if (long.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out long n))
            return n;
        if (decimal.TryParse(v, NumberStyles.Number, CultureInfo.InvariantCulture, out decimal d))
            return (long)decimal.Truncate(d);
        if (bool.TryParse(v, out bool b))
            return b ? 1 : 0;
        throw new OdbcException($"{table}: column {i} is not a number ('{v}')");
    }

    private static byte U8(string?[] r, int i, string t) => unchecked((byte)Int(r, i, t));
    private static ushort U16(string?[] r, int i, string t) => unchecked((ushort)Int(r, i, t));
    private static uint U32(string?[] r, int i, string t) => unchecked((uint)Int(r, i, t));
    private static string Str(string?[] r, int i) => (i < r.Length ? r[i] : null)?.TrimEnd() ?? "";

    public static long UpdateShardName(SqlDatabase db, ushort shard, string name) =>
        db.Use(c => c.Execute("UPDATE Shard SET Name = ? WHERE ID = ?", name, (int)(short)shard));

    public static long UpdateShardMaxUser(SqlDatabase db, ushort shard, short maxUser) =>
        db.Use(c => c.Execute("UPDATE Shard SET MaxUser = ? WHERE ID = ?", (int)maxUser, (int)(short)shard));

    // Result of _GetSilkDataForGameServer: return value, SilkOwn, SilkGift, Mileage.
    public static int[] GetSilkData(SqlDatabase db, int jid) => db.Use(c =>
    {
        List<ResultSet> sets = c.Query(
            "SET NOCOUNT ON; DECLARE @ReturnValue int, @SilkOwn int, @SilkGift int, @Mileage int; " +
            "EXEC @ReturnValue = _GetSilkDataForGameServer ?, @SilkOwn OUTPUT, @SilkGift OUTPUT, @Mileage OUTPUT; " +
            "SELECT @ReturnValue, @SilkOwn, @SilkGift, @Mileage", jid);
        // The last result set is the SELECT of the four values (the procedure may add its own).
        string?[] row = sets.LastOrDefault(s => s.Rows.Count > 0)?.Rows[^1]
                        ?? throw new OdbcException("no result row");
        if (row.Length < 4)
            throw new OdbcException("result row has fewer than 4 columns");
        int[] values = new int[4];
        for (int i = 0; i < 4; ++i)
            values[i] = int.TryParse(row[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : 0;
        return values;
    });

    // Every row of a table, for the portal's table view.
    public static ResultSet ReadTable(SqlDatabase db, string sql) =>
        db.Use(c => c.Query(sql).FirstOrDefault() ?? new ResultSet());
}
