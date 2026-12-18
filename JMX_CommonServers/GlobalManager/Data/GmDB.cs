using OpenVSRO.BSLib.DB;

namespace OpenVSRO.GlobalManager;

/// <summary>The three database connections of the GlobalManager, opened after the certification.</summary>
public static class GmDB
{
    // The division's DB (connection string of the certification data).
    public static DBSessionMgr? Default;
    // Server.cfg "AccountDBConfig", else the default DB.
    public static DBSessionMgr? Account;
    // Server.cfg "SilkDBConfig", else the account DB.
    public static DBSessionMgr? Silk;
}
