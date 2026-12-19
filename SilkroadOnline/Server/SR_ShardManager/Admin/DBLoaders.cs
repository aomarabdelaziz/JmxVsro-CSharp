using OpenVSRO.BSLib.DB;
using OpenVSRO.ServerCommon.Db;

namespace OpenVSRO.ShardManager.Admin;

/// <summary>
/// The shard DB readers of the admin queries (AQDBLoaders.cpp): the gold of an account or a
/// guild, the IDs of a name and (in the other parts of this class) the record lists of the
/// character data queries. They run on the overlap task (connection 4) and return a result code:
/// 1 ok, 2 bad argument / statement text, 3 more than one match, 4 no match, 7 select failed,
/// 13 the item rows do not match the slot rows. On a failed select the list is freed.
/// </summary>
public static partial class DBLoaders
{
    /// <summary>The connection of the loaders.</summary>
    public const int Connection = 4;

    /// <summary>The statement of <see cref="GetUserGold"/>.</summary>
    public static string BuildGetUserGold(int nJID) => $"{{CALL _GET_USER_GOLD ({nJID}, ?)}}";
    /// <summary>The statement of <see cref="GetGuildGold"/>.</summary>
    public static string BuildGetGuildGold(int nGuildID) => $"{{CALL _GET_GUILD_GOLD ({nGuildID}, ?)}}";
    /// <summary>The statement of <see cref="GetCharIDByName"/> (the quotes of the name doubled).</summary>
    public static string BuildGetCharIDByName(string name) => $"{{?=CALL _GETCHARIDBYNAME ('{AdminQueryText.EscapeSqlQuotes(name)}')}}";
    /// <summary>The statement of <see cref="GetGuildIDByName"/>.</summary>
    public static string BuildGetGuildIDByName(string name) => $"{{?=CALL _GETGUILDID_BY_GUILDNAME ('{AdminQueryText.EscapeSqlQuotes(name)}')}}";
    /// <summary>The statement of <see cref="GetJIDByCharName"/>.</summary>
    public static string BuildGetJIDByCharName(string name) => $"{{?=CALL _GETJID_BY_CHARNAME ('{AdminQueryText.EscapeSqlQuotes(name)}')}}";
    /// <summary>The statement of <see cref="GetEngagedCOSID"/>.</summary>
    public static string BuildGetEngagedCOSID(string name) => $"{{?=CALL _GETENGAGEDCOSID ('{AdminQueryText.EscapeSqlQuotes(name)}')}}";

    /// <summary>AQ_DB_GetUserGold (0x484c70): the gold of the account; false for JID 0, a failed call or a negative amount.</summary>
    public static bool GetUserGold(ShardDb db, int nJID, out long gold) => GetGold(db, nJID, BuildGetUserGold(nJID), out gold);

    /// <summary>AQ_DB_GetGuildGold (0x484d40): the gold of the guild; false for ID 0, a failed call or a negative amount.</summary>
    public static bool GetGuildGold(ShardDb db, int nGuildID, out long gold) => GetGold(db, nGuildID, BuildGetGuildGold(nGuildID), out gold);

    /// <summary>AQ_DB_GetCharIDByName (0x484e10): 0 for an empty name, a failed call or a negative value.</summary>
    public static int GetCharIDByName(ShardDb db, string name) => GetIDByName(db, name, BuildGetCharIDByName);
    /// <summary>AQ_DB_GetGuildIDByName (0x485070).</summary>
    public static int GetGuildIDByName(ShardDb db, string name) => GetIDByName(db, name, BuildGetGuildIDByName);
    /// <summary>AQ_DB_GetJIDByCharName (0x485150).</summary>
    public static int GetJIDByCharName(ShardDb db, string name) => GetIDByName(db, name, BuildGetJIDByCharName);
    /// <summary>AQ_DB_GetEngagedCOSID (0x485230).</summary>
    public static int GetEngagedCOSID(ShardDb db, string name) => GetIDByName(db, name, BuildGetEngagedCOSID);

    /// <summary>GetGold: {CALL proc (id, ?)} with a BIGINT output parameter (mode 5).</summary>
    private static bool GetGold(ShardDb db, int nID, string sql, out long gold)
    {
        gold = 0;
        if (nID == 0)
            return false;
        if ((Database.ExecDirectWithReturnValue(db.Session, Connection, sql, true, true, out long value) & ~1) != 0)
            return false;
        if (value < 0)
            return false;
        gold = value;
        return true;
    }

    /// <summary>GetIDByName: {?=CALL proc ('name')} with an INT return value (mode 3).</summary>
    private static int GetIDByName(ShardDb db, string name, Func<string, string> build)
    {
        if (name.Length == 0)
            return 0;
        if ((Database.ExecDirectWithReturnValue(db.Session, Connection, build(name), true, false, out long value) & ~1) != 0)
            return 0;
        int nValue = (int)value;
        return nValue < 0 ? 0 : nValue;
    }
}
