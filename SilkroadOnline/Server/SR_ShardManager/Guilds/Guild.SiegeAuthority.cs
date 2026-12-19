using OpenVSRO.ServerCommon.Db;
using OpenVSRO.ServerCommon.Guilds;

namespace OpenVSRO.ShardManager.Guilds;

// The siege authorities of the members (GuildSiegeAuthority.cpp): set by the guild master
// through the game server (0x78F7 subtype 46), reset when the guild takes a fortress
// (CSiegeFortressMgr::OnMsg_385F).
public sealed partial class Guild
{
    /// <summary>
    /// CGuild::ResetSiegeAuthority (0x437b00): _Guild_ResetSiegeAuthority (a failure or -1 logs
    /// "GUILD[name] SIEGE AUTHORITY RESET FAILED!"), then the authorities above 2 become 0 in the
    /// records without being marked for the next update.
    /// </summary>
    public bool ResetSiegeAuthority()
    {
        if (Record == null)
        {
            Diagnostics.AssertFail("CGuild::ResetSiegeAuthority: no record");
            return false;
        }
        int nStatus = Sql.ExecDirectWithReturnValue(GuildSql.ResetSiegeAuthority(GetID()), true, out long value);
        if ((nStatus & ~1) != 0 || (int)value == -1)
        {
            Log.Printf(LogFlags.Fatal, $"GUILD[{Record.Name}] SIEGE AUTHORITY RESET FAILED!");
            return false;
        }
        // The procedure cleared the authorities in the table already.
        foreach (GuildMember member in Members.Values)
        {
            if (member.GetSiegeAuthority() > 2)
            {
                member.SetSiegeAuthority(GuildSiegeAuthorities.None);
                member.Record!.ClearDirty(GuildSiegeAuthorities.UpdateGroup);
            }
        }
        return true;
    }

    /// <summary>
    /// CGuild::SetMemberSiegeAuthority (0x437cb0): checks the change (the commander cannot be
    /// set or removed, a member holds at most one authority, the limits of
    /// <see cref="GuildSiegeAuthorities.Limit"/>), sets the record and saves it (group 10); a
    /// failed save restores the authority.
    /// </summary>
    public ushort SetMemberSiegeAuthority(uint dwCharID, byte byAuthority)
    {
        if (Record == null)
            return GuildResults.Failed;
        GuildMember? member = FindMember(dwCharID);
        byte byCurrent = member != null ? member.GetSiegeAuthority() : (byte)0xFF;
        if (byCurrent == 0xFF)
            return GuildResults.SiegeAuthNotMember;

        ushort wCheck = CheckSiegeAuthorityChange(byCurrent, byAuthority, CountMembersWithSiegeAuthority(byAuthority));
        if (wCheck != GuildResults.Ok)
            return wCheck;
        if (Table(ShardTableSlot.GuildMember) == null)
            return GuildResults.Failed;

        member!.SetSiegeAuthority(byAuthority);
        if (Sql.ExecRecordUpdate(member.Record!, GuildSiegeAuthorities.UpdateGroup) != 1)
        {
            member.SetSiegeAuthority(byCurrent);
            return GuildResults.Failed;
        }
        return GuildResults.Ok;
    }

    /// <summary>
    /// The checks of CGuild::SetMemberSiegeAuthority before the DB: removing (0) needs an
    /// authority other than the commander; setting needs none yet, not the commander, and a free
    /// place (<paramref name="dwHolders"/> members hold it already).
    /// </summary>
    public static ushort CheckSiegeAuthorityChange(byte byCurrent, byte byAuthority, uint dwHolders)
    {
        if (byAuthority == GuildSiegeAuthorities.None)
        {
            if (byCurrent == GuildSiegeAuthorities.Commander)
                return GuildResults.SiegeAuthCommander;
            if (byCurrent == GuildSiegeAuthorities.None)
                return GuildResults.SiegeAuthHasNone;
            return GuildResults.Ok;
        }
        if (byCurrent != GuildSiegeAuthorities.None)
            return GuildResults.SiegeAuthHasOne;
        if (byAuthority == GuildSiegeAuthorities.Commander)
            return GuildResults.SiegeAuthCommander;
        if (dwHolders >= GuildSiegeAuthorities.Limit(byAuthority))
            return GuildResults.SiegeAuthFull;
        return GuildResults.Ok;
    }
}
