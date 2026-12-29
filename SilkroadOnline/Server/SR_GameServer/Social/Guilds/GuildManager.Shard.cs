using JmxVsro.BSLib.DB;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Guilds;
using JmxVsro.ServerCommon.Records;

namespace JmxVsro.GameServer.Social.Guilds;

// CGuildManager (Guild.cpp, "GuildManagerMsg.cpp"): the shard manager's guild notices 0x38F5.
public sealed partial class GuildManager
{
    /// <summary>
    /// CGuildManager::OnShardMsg (sub_5C9BD0): 0x38F5 {kind, ...} by kind; an unknown kind
    /// asserts. The rest of the message is skipped.
    /// </summary>
    public void OnShardMsg(Msg msg)
    {
        byte byKind = msg.ReadByte();
        switch (byKind)
        {
            case 0: OnGuildCreated(msg); break;
            case 1: OnGuildDisbanded(msg); break;
            case 2: OnMemberJoined(msg); break;
            case 3: OnMemberLeft(msg); break;
            case 6: FindGuild(msg.ReadUInt32())?.OnMemberValueChanged(_game, msg); break;
            case 7: OnChat(msg); break;
            case 8: OnDonateGP(msg); break;
            case 9:
            case 10: FindGuild(msg.ReadUInt32())?.OnInfoChanged(_game, msg); break;
            case 11: OnAllianceCreated(msg); break;
            case 13: OnAllianceGuildJoined(msg); break;
            case 18: OnAllianceChanged(msg); break;
            case 19: OnMasterChanged(msg); break;
            case 20: OnPermissionsChanged(msg); break;
            case 25: OnGuildWarBegun(msg); break;
            case 26: OnGuildWarSurrendered(msg); break;
            case 28: OnGuildWarWon(msg); break;
            case 29: OnGuildWarKill(msg); break;
            case 30: OnBootyPaid(msg); break;
            case 31: NotifyWarRemainingTimes(msg.ReadUInt32()); break;
            case 32:
                if (Reset())
                    Diagnostics.Log(LogFlags.Notify, "Guild Information Reloaded!!");
                break;
            case 33: OnGuildRenamed(msg); break;
            case 34: OnMemberNameUpdated(msg); break;
            case 36: OnLockChanged(msg); break;
            case 37: OnMemberNicknameChanged(msg); break;
            case 38:
            case 39: OnGuildCrestChanged(msg); break;
            case 40:
            case 41: OnAllianceCrestChanged(msg); break;
            case 43: OnMercenaryAttrChanged(msg); break;
            case 44: OnGatheredSPChanged(msg); break;
            case 46: OnSiegeAuthorityChanged(msg); break;
            case 47: OnSiegeAuthoritiesReset(msg); break;
            case 53: OnGPHistoryAdded(msg); break;
            case 54: OnGPHistoryPopped(msg); break;
            default:
                Diagnostics.AssertFail("CGuildManager::OnShardMsg: kind " + byKind);
                break;
        }
        msg.SkipRemaining();
    }

    // sub_5CC330: {guild, crest revision}: 0x3257 {1, guild, name, revision} to the member regions.
    private void OnGuildCrestChanged(Msg msg)
    {
        uint dwGuildID = msg.ReadUInt32();
        int nCrestRev = msg.ReadInt32();
        if (FindGuild(dwGuildID) is not { } guild)
        {
            Diagnostics.AssertFail("CGuildManager::OnGuildCrestChanged: guild");
            return;
        }
        guild.SetCurCrestRev(nCrestRev);
        Msg notice = new(GuildOpcodes.CrestChangedRegion);
        notice.WriteByte(1);
        notice.WriteUInt32(dwGuildID);
        notice.WriteString(guild.Name);
        notice.WriteInt32(nCrestRev);
        guild.BroadcastToMemberRegions(notice);
    }

    // sub_5CC4B0: {alliance, crest revision}: 0x3257 {2, alliance, guild names, revision} to the member regions of the alliance.
    private void OnAllianceCrestChanged(Msg msg)
    {
        uint dwAllianceID = msg.ReadUInt32();
        int nCrestRev = msg.ReadInt32();
        if (FindGuildAlliance(dwAllianceID) is not { } alliance)
        {
            Diagnostics.AssertFail("CGuildManager::OnAllianceCrestChanged: alliance");
            return;
        }
        alliance.SetCurCrestRev(nCrestRev);
        Msg notice = new(GuildOpcodes.CrestChangedRegion);
        notice.WriteByte(2);
        notice.WriteUInt32(dwAllianceID);
        alliance.WriteGuildNames(_game, notice);
        notice.WriteInt32(nCrestRev);
        alliance.BroadcastToMemberRegions(_game, notice);
    }

    // sub_5CA040: {guild, type, name, text}: type 11 to the alliance, else to the guild.
    private void OnChat(Msg msg)
    {
        if (FindGuild(msg.ReadUInt32()) is not { } guild)
            return;
        byte byType = msg.ReadByte();
        string name = msg.ReadString();
        string text = msg.ReadString();
        if (byType == PlayerGuild.ChatAlliance)
        {
            if (FindGuildAlliance(guild.AllianceIDChecked) is { } alliance)
                alliance.SendChatToLocal(_game, PlayerGuild.ChatAlliance, name, text);
        }
        else
        {
            guild.SendChatToLocal(_game, text, name, byType);
        }
    }

    // sub_5CA1B0: {guild}: the guild is disbanded and goes (the name hash entry asserted).
    private void OnGuildDisbanded(Msg msg)
    {
        uint dwGuildID = msg.ReadUInt32();
        if (FindGuild(dwGuildID) is not { } guild)
            return;
        string name = guild.Name;
        guild.OnDisbanded(_game);
        if (!_guildsByName.Remove(name))
            Diagnostics.AssertFail("CGuildManager::OnGuildDisbanded: name");
        guild.Clear();
        Guilds.Remove(dwGuildID);
    }

    // sub_5CA3F0: {guild, member record}: the new member (table 0x0C).
    private void OnMemberJoined(Msg msg)
    {
        if (FindGuild(msg.ReadUInt32()) is not { } guild)
            return;
        InstanceGuildMember record = Store.CreateRecord<InstanceGuildMember>(ShardTableSlot.GuildMember);
        GuildRecords.ReadMember(record, msg);
        guild.AddMemberAndNotify(_game, record);
    }

    // sub_5CA500: {guild, CharID, GP}.
    private void OnDonateGP(Msg msg)
    {
        uint dwGuildID = msg.ReadUInt32();
        uint dwCharID = msg.ReadUInt32();
        uint dwGP = msg.ReadUInt32();
        FindGuild(dwGuildID)?.OnDonateGP(_game, unchecked((int)dwGP), dwCharID);
    }

    // sub_5CA5A0: {alliance, guild 1, guild 2}: a new alliance (table 0x0D) of the two guilds.
    private void OnAllianceCreated(Msg msg)
    {
        uint dwAllianceID = msg.ReadUInt32();
        uint dwGuildID1 = msg.ReadUInt32();
        uint dwGuildID2 = msg.ReadUInt32();
        InstanceAlliedClan record = Store.CreateRecord<InstanceAlliedClan>(ShardTableSlot.AlliedClan);
        record.InitData();
        record.ID = unchecked((int)dwAllianceID);
        Guild? guild1 = FindGuild(dwGuildID1);
        Guild? guild2 = FindGuild(dwGuildID2);
        if (guild1 == null || guild2 == null)
        {
            Diagnostics.AssertFail("CGuildManager::OnAllianceCreated: guild");
            record.Owner?.FreeRecord(record);
            return;
        }
        GuildAlliance alliance = (GuildAlliance)AddAlliance(record);
        alliance.SetGuild(dwGuildID1, 0);
        alliance.SetGuild(dwGuildID2, 1);
        guild1.SetAlliance(_game, alliance);
        guild2.SetAlliance(_game, alliance);
    }

    // sub_5CA740: {alliance, guild, slot}.
    private void OnAllianceGuildJoined(Msg msg)
    {
        uint dwAllianceID = msg.ReadUInt32();
        uint dwGuildID = msg.ReadUInt32();
        byte bySlot = msg.ReadByte();
        if (FindGuildAlliance(dwAllianceID) is not { } alliance)
        {
            Diagnostics.AssertFail("CGuildManager::OnAllianceGuildJoined: alliance");
            Diagnostics.Log(LogFlags.Warning, $"Alliance Update handling error!! alliance is not exists!! ID[{(int)dwAllianceID}]");
            return;
        }
        if (FindGuild(dwGuildID) is not { } guild)
        {
            Diagnostics.Log(LogFlags.Warning, $"No Guild!! ID[{(int)dwGuildID}]");
            return;
        }
        alliance.SetGuild(dwGuildID, bySlot);
        guild.SetAlliance(_game, alliance);
        alliance.NotifyGuildJoined(_game, guild);
    }

    // sub_5CA850: {kind, alliance, [guild]}: 3 disbands the alliance, another kind removes the guild with that reason.
    private void OnAllianceChanged(Msg msg)
    {
        byte byKind = msg.ReadByte();
        uint dwAllianceID = msg.ReadUInt32();
        if (byKind == 3)
        {
            // sub_5CD400 DisbandAlliance
            if (FindGuildAlliance(dwAllianceID) is not { } disbanded)
            {
                Diagnostics.AssertFail("CGuildManager::DisbandAlliance: alliance");
                return;
            }
            disbanded.Disband(_game);
            RemoveAlliance(dwAllianceID);
            return;
        }
        uint dwGuildID = msg.ReadUInt32();
        // sub_5CD3B0 RemoveAllianceGuild
        if (FindGuildAlliance(dwAllianceID) is not { } alliance)
        {
            Diagnostics.AssertFail("CGuildManager::RemoveAllianceGuild: alliance");
            return;
        }
        alliance.RemoveGuild(_game, dwGuildID, byKind);
    }

    // sub_5CA910: {guild, new master, old master}; the alliance hears of the master (4).
    private void OnMasterChanged(Msg msg)
    {
        uint dwGuildID = msg.ReadUInt32();
        uint dwNewMasterID = msg.ReadUInt32();
        uint dwOldMasterID = msg.ReadUInt32();
        if (FindGuild(dwGuildID) is not { } guild)
            return;
        guild.ChangeMaster(_game, dwNewMasterID, dwOldMasterID);
        if (guild.AllianceIDChecked == 0)
            return;
        if (FindGuildAlliance(guild.AllianceIDChecked) is { } alliance)
        {
            alliance.NotifyGuildInfo(_game, guild, 4);
        }
        else
        {
            Diagnostics.AssertFail("CGuildManager::OnMasterChanged: alliance");
            Diagnostics.Log(LogFlags.FatalToFile, $"Ooops!! Alliance is invalid!!! GUILD[{(int)guild.GetID()}], ALLIANCE[{(int)guild.AllianceIDChecked}]");
        }
    }

    // sub_5CAA20: {guild, count, (CharID, permission)...}: applied, then {20, count, pairs} to the members.
    private void OnPermissionsChanged(Msg msg)
    {
        uint dwGuildID = msg.ReadUInt32();
        byte byCount = msg.ReadByte();
        if (FindGuild(dwGuildID) is not { } guild)
            return;
        List<(uint, uint)> changes = [];
        for (int i = 0; i < byCount; ++i)
            changes.Add((msg.ReadUInt32(), msg.ReadUInt32()));
        guild.ApplyPermissions(changes);
        Msg notify = Guild.NewNotify(GuildNotify.Permissions);
        notify.WriteByte(byCount);
        foreach ((uint dwCharID, uint dwPermission) in changes)
            notify.WriteUInt32(dwCharID).WriteUInt32(dwPermission);
        guild.BroadcastToLocalMember(_game, notify, 0);
    }

    // SendWarValue: {kind, war ID, [DWORD value]} to the members of the guild.
    private void SendWarValue(Guild guild, byte byKind, uint dwWarID, int? nValue)
    {
        Msg msg = Guild.NewNotify(byKind);
        msg.WriteUInt32(dwWarID);
        if (nValue is { } value)
            msg.WriteInt32(value);
        guild.BroadcastToLocalMember(_game, msg, 0);
    }

    // The war log text (log 75 / 76 / 77; the original passes the war record).
    private static string WarGuilds(InstanceGuildWar war) => $"GuildWar Guild[{war.GetGuild(0)},{war.GetGuild(1)}]";

    /// <summary>
    /// sub_5CAC40: {war, surrendering guild}: {26, war} to it, {27, war} to the other; the log 76
    /// of both masters.
    /// </summary>
    /// <remarks>
    /// Deviation: the log row's first data is the war record in the original (formatted by
    /// FillCharLog); the port writes the war ID and the formatted text "GuildWar Guild[%d,%d]
    /// Surrendered Guild[%d]".
    /// </remarks>
    private void OnGuildWarSurrendered(Msg msg)
    {
        uint dwWarID = msg.ReadUInt32();
        uint dwGuildID = msg.ReadUInt32();
        if (FindGuildWar(dwWarID) is not { } war)
        {
            Diagnostics.AssertFail("CGuildManager::OnGuildWarSurrendered: war");
            return;
        }
        Guild? guild = FindGuild(dwGuildID);
        uint dwOtherID = unchecked((uint)war.GetGuild(0));
        if (dwOtherID == dwGuildID)
            dwOtherID = unchecked((uint)war.GetGuild(1));
        Guild? other = FindGuild(dwOtherID);
        if (other == null || guild == null)
        {
            Diagnostics.AssertFail("CGuildManager::OnGuildWarSurrendered: guild");
            return;
        }
        SendWarValue(guild, GuildNotify.WarSurrendered, dwWarID, null);
        SendWarValue(other, GuildNotify.WarWon, dwWarID, null);
        string desc = $"{WarGuilds(war)} Surrendered Guild[{(int)guild.GetID()}]";
        _game.Services.Log.LogCharByID(desc, unchecked((uint)guild.MasterRecord!.CharID), 76, dwWarID, guild.GetID());
        _game.Services.Log.LogCharByID(desc, unchecked((uint)other.MasterRecord!.CharID), 76, dwWarID, guild.GetID());
    }

    /// <summary>
    /// sub_5CADE0: {war record, packed now}: the war (table 0x0E) joins; {25, war (seconds left,
    /// 0x7FFFFFFF without an end date), the other guild's name} to both guilds; the log 75 of the
    /// online masters.
    /// </summary>
    /// <remarks>Deviation: the log 75 carries the war ID and the text "GuildWar Guild[%d,%d] Due[...] Lodged[%d] VPoint[%d]".</remarks>
    private void OnGuildWarBegun(Msg msg)
    {
        InstanceGuildWar war = Store.CreateRecord<InstanceGuildWar>(ShardTableSlot.GuildWar);
        war.InitData();
        GuildRecords.ReadWar(war, msg);
        uint dwPackedNow = msg.ReadUInt32();
        Guild? guild1 = FindGuild(unchecked((uint)war.GetGuild(0)));
        Guild? guild2 = FindGuild(unchecked((uint)war.GetGuild(1)));
        if (guild1 == guild2)
            Diagnostics.AssertFail("CGuildManager::OnGuildWarBegun: same guild");
        if (guild1 == null || guild2 == null)
        {
            Diagnostics.AssertFail("CGuildManager::OnGuildWarBegun: guild");
            war.Owner?.FreeRecord(war);
            return;
        }
        if (!AddGuildWar(war))
        {
            Diagnostics.AssertFail("CGuildManager::OnGuildWarBegun: AddGuildWar");
            Diagnostics.Log(LogFlags.FatalToFile, $"OnGuildWarBegun can't AddGuildWar Failed!!! WARID[{war.ID}]");
            war.Owner?.FreeRecord(war);
            return;
        }
        PlayerCharacter? master1 = _game.FindPlayerByName(guild1.MasterRecord!.CharName);
        PlayerCharacter? master2 = _game.FindPlayerByName(guild2.MasterRecord!.CharName);
        int nSecondsLeft = 0x7FFFFFFF;
        DBTimestamp end = war.WarEndTime;
        if (end.Year != 0 || end.Month != 0 || end.Day != 0)
            nSecondsLeft = GuildRecords.SecondsUntil(end, dwPackedNow);
        Msg notify1 = Guild.NewNotify(GuildNotify.WarBegun);
        GuildRecords.WriteWar(war, notify1, nSecondsLeft);
        notify1.WriteString(guild2.Name);
        guild1.BroadcastToLocalMember(_game, notify1, 0);
        Msg notify2 = Guild.NewNotify(GuildNotify.WarBegun);
        GuildRecords.WriteWar(war, notify2, nSecondsLeft);
        notify2.WriteString(guild1.Name);
        guild2.BroadcastToLocalMember(_game, notify2, 0);
        string desc = $"{WarGuilds(war)} Due[{end.Year}-{end.Month}-{end.Day} {end.Hour}:{end.Minute}:{end.Second}] " +
                      $"Lodged[{war.LodgedGold}] VPoint[{WarVictoryPoint(war)}]";
        if (master1 != null)
            _game.Services.Log.LogCharByID(desc, master1.CharID, 75, unchecked((uint)war.ID), 0);
        if (master2 != null)
            _game.Services.Log.LogCharByID(desc, master2.CharID, 75, unchecked((uint)war.ID), 0);
    }

    // The victory points of the war's index (GuildConstants.GuildWarVictoryPoint; 0 out of range).
    private static uint WarVictoryPoint(InstanceGuildWar war)
    {
        ReadOnlySpan<uint> points = GuildConstants.GuildWarVictoryPoint;
        return war.VictoryPointIndex < points.Length ? points[war.VictoryPointIndex] : 0;
    }

    // WriteWarKillName: an extra empty string before a name from the packet (the client reads and skips it), else the member's name.
    private static void WriteWarKillName(Msg msg, string name, GuildMember member)
    {
        if (name.Length != 0)
        {
            msg.WriteString(string.Empty);
            msg.WriteString(name);
        }
        else
        {
            msg.WriteString(member.CharName ?? string.Empty);
        }
    }

    /// <summary>
    /// sub_5CB430: {war, point, killer guild, killer CharID, killer name, victim guild, victim
    /// CharID, victim name}: the point gain of the killer's side, the killer's contribution and
    /// kills, the victim's deaths; {29, 1, war, point, killer CharID, victim name} to the killer's
    /// guild, {29, 2, war, point, victim CharID, killer name} to the victim's (the names after an
    /// extra empty string, which the client reads and skips).
    /// </summary>
    private void OnGuildWarKill(Msg msg)
    {
        uint dwWarID = msg.ReadUInt32();
        int nPoint = msg.ReadInt32();
        uint dwKillerGuildID = msg.ReadUInt32();
        uint dwKillerCharID = msg.ReadUInt32();
        string killerName = msg.ReadString();
        uint dwVictimGuildID = msg.ReadUInt32();
        uint dwVictimCharID = msg.ReadUInt32();
        string victimName = msg.ReadString();
        if (FindGuildWar(dwWarID) is not { } war)
        {
            Diagnostics.AssertFail("CGuildManager::OnGuildWarKill: war");
            return;
        }
        Guild? killerGuild = FindGuild(dwKillerGuildID);
        Guild? victimGuild = FindGuild(dwVictimGuildID);
        if (killerGuild == null || victimGuild == null)
        {
            Diagnostics.AssertFail("CGuildManager::OnGuildWarKill: guild");
            return;
        }
        GuildMember? killer = killerGuild.FindMember(dwKillerCharID);
        GuildMember? victim = victimGuild.FindMember(dwVictimCharID);
        if (killer == null || victim == null)
        {
            Diagnostics.AssertFail("CGuildManager::OnGuildWarKill: member");
            return;
        }
        int nSide = war.GetGuild(0) != unchecked((int)dwKillerGuildID) ? 1 : 0;
        war.SetPointGain((uint)nSide, nPoint + war.GetPointGain(nSide));
        killer.Record!.Contribution += nPoint;
        killer.Record.GuildWarKill += 1;
        victim.Record!.GuildWarKilled += 1;

        Msg killerMsg = Guild.NewNotify(GuildNotify.WarKill);
        killerMsg.WriteByte(1);
        killerMsg.WriteUInt32(dwWarID).WriteInt32(nPoint).WriteUInt32(dwKillerCharID);
        WriteWarKillName(killerMsg, victimName, victim);
        killerGuild.BroadcastToLocalMember(_game, killerMsg, 0);

        Msg victimMsg = Guild.NewNotify(GuildNotify.WarKill);
        victimMsg.WriteByte(2);
        victimMsg.WriteUInt32(dwWarID).WriteInt32(nPoint).WriteUInt32(dwVictimCharID);
        WriteWarKillName(victimMsg, killerName, killer);
        victimGuild.BroadcastToLocalMember(_game, victimMsg, 0);
    }

    // sub_5CB9A0: {guild, amount}: the booty goes to the online master's gold (reason 11).
    private void OnBootyPaid(Msg msg)
    {
        uint dwGuildID = msg.ReadUInt32();
        uint dwAmount = msg.ReadUInt32();
        if (FindGuild(dwGuildID) is not { } guild)
        {
            Diagnostics.AssertFail("CGuildManager::OnBootyPaid: guild");
            return;
        }
        guild.SubBooty(unchecked((int)dwAmount));
        GuildMember? master = guild.FindMember(unchecked((uint)guild.MasterRecord!.CharID));
        MemberPC(master)?.OffsetGold(_game.Services.Log, dwAmount, 11, 1, 0);
    }

    /// <summary>
    /// CGuildManager::NotifyWarRemainingTimes (sub_5C7D10): every war with an end date still ahead
    /// of the packed now sends {31, war, seconds left} to both its loaded guilds.
    /// </summary>
    public void NotifyWarRemainingTimes(uint dwPackedNow)
    {
        foreach (InstanceGuildWar war in GuildWars.Values)
        {
            if (GuildRecords.IsZero(war.WarEndTime))
                continue;
            int nSecondsLeft = GuildRecords.SecondsUntil(war.WarEndTime, dwPackedNow);
            if (nSecondsLeft <= 0)
                continue;
            Guild? guild1 = FindGuild(unchecked((uint)war.GetGuild(0)));
            Guild? guild2 = FindGuild(unchecked((uint)war.GetGuild(1)));
            if (guild1 == null || guild2 == null)
                continue;
            SendWarValue(guild1, GuildNotify.WarTimeLeft, unchecked((uint)war.ID), nSecondsLeft);
            SendWarValue(guild2, GuildNotify.WarTimeLeft, unchecked((uint)war.ID), nSecondsLeft);
        }
    }

    // sub_5CBFD0: {guild, CharID, kind}.
    private void OnLockChanged(Msg msg)
    {
        uint dwGuildID = msg.ReadUInt32();
        uint dwCharID = msg.ReadUInt32();
        byte byKind = msg.ReadByte();
        if (FindGuild(dwGuildID) is { } guild)
            guild.OnLockChanged(byKind, dwCharID);
        else
            Diagnostics.AssertFail("CGuildManager::OnLockChanged: guild");
    }

    // sub_5CC590: {guild, BYTE attribute, DWORD GP}.
    private void OnMercenaryAttrChanged(Msg msg)
    {
        uint dwGuildID = msg.ReadUInt32();
        byte byAttr = msg.ReadByte();
        uint dwGP = msg.ReadUInt32();
        if (FindGuild(dwGuildID) is { } guild)
            guild.SetMercenaryAttr(_game, unchecked((int)dwGP), byAttr);
        else
            Diagnostics.AssertFail("CGuildManager::OnMercenaryAttrChanged: guild");
    }

    // sub_5CC630: {guild, GP}.
    private void OnGatheredSPChanged(Msg msg)
    {
        uint dwGuildID = msg.ReadUInt32();
        uint dwGP = msg.ReadUInt32();
        if (FindGuild(dwGuildID) is { } guild)
            guild.SetGatheredSP(_game, unchecked((int)dwGP));
        else
            Diagnostics.AssertFail("CGuildManager::OnGatheredSPChanged: guild");
    }

    // sub_5CC6B0: {guild, CharID, authority}.
    private void OnSiegeAuthorityChanged(Msg msg)
    {
        uint dwGuildID = msg.ReadUInt32();
        uint dwCharID = msg.ReadUInt32();
        byte byAuthority = msg.ReadByte();
        if (FindGuild(dwGuildID) is { } guild)
            guild.SetSiegeAuthority(_game, dwCharID, byAuthority);
        else
            Diagnostics.AssertFail("CGuildManager::OnSiegeAuthorityChanged: guild");
    }

    // sub_5CC7A0: {GP history record} (table 0x0F) to the front of its guild's history; a guild not loaded frees it and asserts.
    private void OnGPHistoryAdded(Msg msg)
    {
        if (msg.UnreadSpan.Length == 0)
        {
            Diagnostics.AssertFail("CGuildManager::OnGPHistoryAdded: empty");
            return;
        }
        InstanceGPHistory record = Store.CreateRecord<InstanceGPHistory>(ShardTableSlot.GPHistory);
        GuildRecords.ReadGPHistory(record, msg);
        if (FindGuild(unchecked((uint)record.GuildID)) is { } guild)
        {
            guild.AddGPHistory(record, 1);
            return;
        }
        record.Owner?.FreeRecord(record);
        Diagnostics.AssertFail("CGuildManager::OnGPHistoryAdded: guild");
    }

    // sub_5CC750: {guild}.
    private void OnSiegeAuthoritiesReset(Msg msg)
    {
        if (FindGuild(msg.ReadUInt32()) is { } guild)
            guild.ResetSiegeAuthorities(_game);
        else
            Diagnostics.AssertFail("CGuildManager::OnSiegeAuthoritiesReset: guild");
    }

    // sub_5CC840: {guild, count}.
    private void OnGPHistoryPopped(Msg msg)
    {
        uint dwGuildID = msg.ReadUInt32();
        byte byCount = msg.ReadByte();
        FindGuild(dwGuildID)?.PopGPHistory(byCount);
    }

    // sub_5CA3B0: {guild}: loaded from the shard DB and created ("LoadGuild Data Failed!! GUILDID[%d]", 0x2000001).
    private void OnGuildCreated(Msg msg)
    {
        uint dwGuildID = msg.ReadUInt32();
        if (LoadGuildById(dwGuildID) is { } record)
            CreateGuild(record);
        else
            Diagnostics.Log(LogFlags.FatalToFile, $"LoadGuild Data Failed!! GUILDID[{(int)dwGuildID}]");
    }

    // sub_5CA360: {guild, CharID, reason}.
    private void OnMemberLeft(Msg msg)
    {
        uint dwGuildID = msg.ReadUInt32();
        uint dwCharID = msg.ReadUInt32();
        byte byReason = msg.ReadByte();
        FindGuild(dwGuildID)?.RemoveMember(_game, dwCharID, byReason);
    }

    /// <summary>
    /// sub_5CB1E0: {war, winner}: the lodged gold goes to the winner's booty; {28, war, winner}
    /// to each loaded guild of the war with the log 77 of its master; the war goes.
    /// </summary>
    /// <remarks>Deviation: the log 77 carries the war ID and the text "GuildWar Guild[%d,%d] Winner[%s]".</remarks>
    private void OnGuildWarWon(Msg msg)
    {
        uint dwWarID = msg.ReadUInt32();
        uint dwWinnerID = msg.ReadUInt32();
        if (FindGuildWar(dwWarID) is not { } war)
        {
            Diagnostics.AssertFail("CGuildManager::OnGuildWarWon: war");
            Diagnostics.Log(LogFlags.FatalToFile, $"GAME-SERVER HAS NO INFORMATION ABOUT GUILDWAR!![{(int)dwWarID}]");
            return;
        }
        if (FindGuild(dwWinnerID) is not { } winner)
        {
            Diagnostics.AssertFail("CGuildManager::OnGuildWarWon: winner");
            Diagnostics.Log(LogFlags.FatalToFile, $"WINNER GUILD IS NOT EXISTS!!! WARID[{(int)dwWarID}] GUILDID[{(int)dwWinnerID}]");
            return;
        }
        winner.AddBooty(war.LodgedGold);
        string winnerName = winner.Name;
        string desc = $"{WarGuilds(war)} Winner[{winnerName}]";
        for (int i = 0; i < 2; ++i)
        {
            uint dwGuildID = unchecked((uint)war.GetGuild(i));
            Guild? guild = dwGuildID == dwWinnerID ? winner : FindGuild(dwGuildID);
            if (guild == null)
                continue;
            Msg notify = Guild.NewNotify(GuildNotify.WarWonResult);
            notify.WriteUInt32(dwWarID).WriteUInt32(dwWinnerID);
            guild.BroadcastToLocalMember(_game, notify, 0);
            _game.Services.Log.LogCharByID(desc, unchecked((uint)guild.MasterRecord!.CharID), 77, dwWarID, 0);
        }
        RemoveGuildWar(war);
    }

    // sub_5CBB00: {guild, name}: a name with SQL injection is skipped; the name hash follows the new name.
    private void OnGuildRenamed(Msg msg)
    {
        uint dwGuildID = msg.ReadUInt32();
        string name = msg.ReadString();
        if (ShardDb.CheckSqlInjection(name, out _) == 1)
            return;
        if (FindGuild(dwGuildID) is not { } guild)
        {
            Diagnostics.AssertFail("CGuildManager::OnGuildRenamed: guild");
            return;
        }
        if (!_guildsByName.Remove(guild.Name))
            Diagnostics.AssertFail("CGuildManager::OnGuildRenamed: name");
        _guildsByName.TryAdd(name, guild);
        guild.Rename(_game, name);
    }

    // sub_5CBDD0: {guild, CharID, name}: a name with SQL injection is skipped.
    private void OnMemberNameUpdated(Msg msg)
    {
        uint dwGuildID = msg.ReadUInt32();
        uint dwCharID = msg.ReadUInt32();
        string name = msg.ReadString();
        if (ShardDb.CheckSqlInjection(name, out _) == 1)
            return;
        if (FindGuild(dwGuildID) is not { } guild)
        {
            Diagnostics.AssertFail("CGuildManager::OnMemberNameUpdated: guild");
            return;
        }
        guild.SetMemberName(_game, dwCharID, name);
    }

    // sub_5CC070: {guild, CharID, nickname}: 0x3256 {guild, member name, nickname} to the members and the region of the online member.
    private void OnMemberNicknameChanged(Msg msg)
    {
        uint dwGuildID = msg.ReadUInt32();
        uint dwCharID = msg.ReadUInt32();
        string nickname = msg.ReadString();
        if (ShardDb.CheckSqlInjection(nickname, out _) == 1)
            return;
        if (FindGuild(dwGuildID) is not { } guild)
        {
            Diagnostics.AssertFail("CGuildManager::OnMemberNicknameChanged: guild");
            return;
        }
        guild.SetMemberNickname(dwCharID, nickname);
        if (guild.FindMember(dwCharID) is not { } member)
        {
            Diagnostics.AssertFail("CGuildManager::OnMemberNicknameChanged: member");
            return;
        }
        guild.BroadcastToLocalMember(_game, NicknameNotice(dwGuildID, member, nickname), 0);
        if (MemberPC(member) is { } pc)
            pc.SendToBlock(NicknameNotice(dwGuildID, member, nickname));
    }

    private static Msg NicknameNotice(uint dwGuildID, GuildMember member, string nickname)
    {
        Msg msg = new(GuildOpcodes.NicknameNotify);
        msg.WriteUInt32(dwGuildID);
        msg.WriteString(member.CharName ?? string.Empty);
        msg.WriteString(nickname);
        return msg;
    }
}
