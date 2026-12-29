using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Util;

namespace JmxVsro.ServerCommon.Guilds;

/// <summary>
/// An alliance (union) of up to eight guilds (CAlliance, ServerCommon\GuildCommon.h; ctor 0x433f70):
/// the _ALLIEDCLANS record with the guild IDs in the slots Ally1..Ally8 (slot 0: the master
/// guild). The alliances live in <see cref="GuildMgrCommon.Alliances"/>.
/// </summary>
/// <remarks>
/// The DB functions of the original are the shard manager's (SR_ShardManager\Guild.cpp:
/// RemoveGuildSlot 0x434040, DBRemove 0x4341e0, SetCrestRev 0x434380, AddGuild 0x43bca0); the
/// shard manager adds them in a subclass that its guild manager creates through
/// <see cref="GuildMgrCommon.CreateAlliance"/>. The game server's members
/// (SR_GameServer\AssociationReputationMgr.cpp) are SR_GameServer\Social\Guilds\GuildAlliance.cs.
/// </remarks>
public class Alliance
{
    /// <summary>+4 m_pRecord.</summary>
    public InstanceAlliedClan? Record { get; set; }

    /// <summary>The guild ID of slot <paramref name="nSlot"/> (0..7) of the record.</summary>
    public int GetSlot(int nSlot) => GuildRecordColumns.GetAlly(Record!, nSlot);

    /// <summary>CAlliance_HasGuild (0x4342e0): one of the eight slots holds the guild.</summary>
    public bool HasGuild(uint dwGuildID)
    {
        for (int i = 0; i < 8; ++i)
        {
            if (GetSlot(i) == (int)dwGuildID)
                return true;
        }
        return false;
    }

    /// <summary>CAlliance_CountGuilds (0x434300, misnamed): the first empty slot, 0 when all eight are used.</summary>
    public byte FindEmptySlot()
    {
        for (byte i = 0; i < 8; ++i)
        {
            if (GetSlot(i) == 0)
                return i;
        }
        return 0;
    }

    /// <summary>CAlliance::CountGuilds (0x434320): the used slots.</summary>
    public byte CountGuilds()
    {
        byte n = 0;
        for (int i = 0; i < 8; ++i)
        {
            if (GetSlot(i) != 0)
                ++n;
        }
        return n;
    }

    /// <summary>CAlliance_GetMasterGuildID (0x434340): slot 0 (0 asserts).</summary>
    public uint GetMasterGuildID()
    {
        uint dwGuildID = (uint)GetSlot(0);
        if (dwGuildID == 0)
            ServerCommonDiagnostics.AssertFail("CAlliance::GetMasterGuildID: no master guild");
        return dwGuildID;
    }

    /// <summary>CAlliance_GetCrestField3C (0x434360): LastCrestRev of the record.</summary>
    public int GetLastCrestRev() => Record!.LastCrestRev;

    /// <summary>CAlliance_GetCrestField40 (0x434370): CurCrestRev of the record.</summary>
    public int GetCurCrestRev() => Record!.CurCrestRev;

    /// <summary>
    /// CAlliance::ReleaseRecord (SR_ShardManager 0x433fc0): the record back to its table (the
    /// _ALLIEDCLANS table of the shard DB; here the record's owner table); nothing without one.
    /// </summary>
    public virtual void ReleaseRecord()
    {
        if (Record == null)
            return;
        Record.Owner?.FreeRecord(Record);
        Record = null;
    }
}
