using OpenVSRO.BSLib.DB;
using OpenVSRO.BSNet;
using OpenVSRO.ServerCommon.Guilds;
using OpenVSRO.ServerCommon.Parties;
using OpenVSRO.ServerCommon.Records;
using OpenVSRO.ServerCommon.Shard;
using OpenVSRO.ServerCommon.TrainingCamp;
using OpenVSRO.ServerCommon.Util;

namespace OpenVSRO.Tests;

// The shared types of ServerCommon: shard info, game world, string helpers, GM levels, party,
// guild and training camp message layouts and calculations.
internal static partial class ServerCommonTests
{
    private static string Hex(Msg msg) => Convert.ToHexString(msg.PayloadSpan);

    public static void CommonStringUtil()
    {
        Check(StringUtil.Trim(" \t a b \n") == "a b", "trim");
        Check(StringUtil.Trim("x\r") == "x\r", "carriage return is not white space");
        Check(StringUtil.TrimLeft("  ") == string.Empty && StringUtil.TrimRight(" \t\n") == string.Empty, "trim all");
        List<string> tokens = [];
        StringUtil.Split(",, a ,b,,c d ,", ",", tokens);
        Check(tokens.Count == 3 && tokens[0] == "a" && tokens[1] == "b" && tokens[2] == "c d", "split");
        tokens.Clear();
        StringUtil.Split("a; ;b", ";", tokens);
        Check(tokens.Count == 3 && tokens[1] == string.Empty, "white space token");
        tokens.Clear();
        StringUtil.Split(";;;", ";", tokens);
        Check(tokens.Count == 0, "only delimiters");
        tokens.Clear();
        StringUtil.Split("abc", string.Empty, tokens);
        Check(tokens.Count == 1 && tokens[0] == "abc", "no delimiters");
    }

    public static void CommonGMLevels()
    {
        Dictionary<string, uint> settings = new() { ["SR_GM_Lvl1"] = 11, ["SR_GM_Lvl3"] = 33, ["SR_GM_Lvl6"] = 66 };
        // group 0x05 contains the values 11 and 33, group 0x07 the value 66
        HashSet<(byte, uint)> groups = [(5, 11), (5, 33), (7, 66)];
        GMLevelManager manager = new(name => settings.GetValueOrDefault(name), (group, ip) => groups.Contains((group, ip)));
        manager.Init();
        Check(manager.IPGroups[0] == 11 && manager.IPGroups[1] == 0 && manager.IPGroups[5] == 66, "ip groups");
        Check(manager.CommandLevels.Count == 37 && manager.CommandLevels[38] == 1 && manager.CommandLevels[7] == 5, "command levels");
        Check(manager.FindGMLevelByIP(0x0A000005) == 3, "highest level of group 5");
        Check(manager.FindGMLevelByIP(0x07) == 6, "level 6");
        Check(!manager.HasGMLevelForIP(0x01), "no level");
    }

    public static void CommonShardInfo()
    {
        ShardInfo info = new();
        Check(info.Locale == -1 && info.MeterRateFirstHour == 3 && info.MeterRateSecondHour == 5, "defaults");
        info.Locale = (int)ShardLocale.English;
        info.CrestFtpUrl = "ftp";
        info.SiegeBegin = new SystemTime { Year = 2011, Month = 8, Day = 1 };
        info.FlagEvent = 1;
        info.BattleArenaFlags = 0x000F;
        info.ServerEventSystem = 1;
        Msg msg = new(0x3C06);
        info.Write(msg);
        // 4 + 1 + 1 + (2+3) + 3 + 5*16 + 2 + 2 + 4 + 4 + 3 + 2 + 1
        Check(msg.PayloadSize == 112, "shard info size " + msg.PayloadSize);
        Check(msg.ReadInt32() == 5 && msg.ReadByte() == 0 && msg.ReadByte() == 0 && msg.ReadString() == "ftp", "head");
        msg.ReadPos += 3 + SystemTime.Size;
        SystemTime siegeBegin = SystemTime.Read(msg);
        Check(siegeBegin.Year == 2011 && siegeBegin.Month == 8 && siegeBegin.Day == 1, "siege begin");
        msg.ReadPos += 3 * SystemTime.Size;
        Check(msg.ReadString() == string.Empty && msg.ReadByte() == 3 && msg.ReadByte() == 5 && msg.ReadInt32() == 1, "meter rate and flag event");
        msg.ReadPos += 7;
        Check(msg.ReadUInt16() == 0x000F && msg.ReadByte() == 1 && msg.UnreadSize == 0, "tail");
    }

    public static void CommonGameWorld()
    {
        GameWorldCreateParam param = new() { Dw0 = 1, Dw8 = 2, B12 = 3, B13 = 4, Duration = 5, EmptyRemainTime = 6, B24 = 9 };
        param.Params.AddRange([7u, 8u]);
        Msg msg = new(0x7C14);
        param.WriteToMsg(msg);
        Check(Hex(msg) == "0100000001020000000304050000000600000002000700000008000000", "create param layout " + Hex(msg));
        GameWorldCreateParam read = new();
        read.ReadFromMsg(msg);
        Check(read.Duration == 5 && read.B4 == 1 && read.Params.Count == 2 && read.Params[1] == 8 && read.B24 == 0, "create param read");

        GameWorldContext context = new() { WorldID = 2, LayerID = 3, RegionID = 0x6A, X = 1.5f, Y = -2f, Z = 0f };
        msg = new Msg(0x7000);
        context.Write(msg);
        Check(Hex(msg) == "020003006A000000C03F000000C000000000", "context layout " + Hex(msg));
        GameWorldContext back = new();
        back.Read(msg);
        Check(back.WorldID == 2 && back.LayerID == 3 && back.RegionID == 0x6A && back.X == 1.5f && back.Y == -2f, "context read");
        uint packed = GameWorldContext.PackTime(0, DBTimestamps.Of(2011, 8, 15, 13, 45, 30));
        Check((packed & 0x3F) == ((2011 - 16) & 0x3F) && ((packed >> 6) & 0xF) == 8 && ((packed >> 10) & 0x1F) == 15 &&
              ((packed >> 15) & 0x1F) == 13 && ((packed >> 20) & 0x3F) == 45 && (packed >> 26) == 30, "packed time");
    }

    public static void CommonParty()
    {
        PartyMemberInfo member = new()
        {
            ID = 0x11, Name = "ab", RefObjID = 0x22, Level = 0x33, HPMP = 0x44, Region = 0x6A, X = 0x10055, Y = 2, Z = 3,
            Angle = 0x99, GuildName = "g", PartyType = 0x77, Mastery1 = 0x101, Mastery2 = 0x102,
        };
        Msg msg = new(0x7060);
        member.Write(msg, PartyMemberFields.All);
        Check(Hex(msg) == "FF" + "11000000" + "02006162" + "22000000" + "33" + "44" + "6A00" + "5500" + "0200" + "0300" +
              "99000000" + "010067" + "77" + "01010000" + "02010000", "member layout " + Hex(msg));
        PartyMemberInfo read = new();
        Check(read.Read(msg) == PartyMemberFields.All && read.X == 0x55 && read.Name == "ab" && read.Mastery2 == 0x102 &&
              msg.UnreadSize == 0, "member read");

        member.Region = -1;
        msg = new Msg(0x7060);
        member.Write(msg, PartyMemberFields.Position);
        Check(Hex(msg) == "20FFFF" + "55000100" + "02000000" + "03000000" + "99000000", "dungeon position " + Hex(msg));

        PartyInfo party = new() { PartyID = 1 };
        Check(party.Setting == 4, "party setting");
        party.Member.GuildName = "keep";
        party.Member.Name = "x";
        party.Reset();
        Check(party.Member.GuildName == "keep" && party.Member.Name.Length == 0, "reset keeps guild name");
        msg = new Msg(0x7060);
        party.Write(msg);
        Check(msg.PayloadSize == 13 + 1 + 4 + 2 + 4 + 1 + 1 + 2 + 6 + 4 + 2 + 4 + 1 + 8, "party info size " + msg.PayloadSize);

        PartyMatchEntryData entry = new() { ID = 1, PartyID = 2, PartyType = 3, Purpose = 4, MinLevel = 5, MaxLevel = 6, Title = "t" };
        msg = new Msg(0x7069);
        entry.WriteToMsg(msg);
        Check(Hex(msg) == "0100000002000000030405060100" + "74", "match entry " + Hex(msg));
        Check(PartyMatch.IsJoinAllowed(1, 2) && !PartyMatch.IsJoinAllowed(1, 3) && PartyMatch.IsJoinAllowed(2, 3) &&
              PartyMatch.IsJoinAllowed(4, 1) && !PartyMatch.IsJoinAllowed(4, 2), "join rules");
    }

    public static void CommonGuildMessages()
    {
        GuildJobData job = new() { B00 = 1, B01 = 2, Dw04 = 3, Dw08 = 4 };
        Msg msg = new(0x7250);
        job.Write(msg);
        Check(Hex(msg) == "0103000000" + "0204000000", "guild job layout " + Hex(msg));

        msg = new Msg(0x7250);
        msg.WriteByte(9).WriteUInt32(0x7FFFFFFF).WriteByte(3).WriteUInt32(1000);
        GuildWarRequest request = GuildWarRequest.ReadFromMsg(msg);
        Check(request.B00 == 9 && request.Duration == 0x7FFFFFFF && request.VictoryPointIndex == 3 && request.LodgedGold == 1000, "war request");
        Check(GuildConstants.MemberLimit[4] == 50 && GuildConstants.GuildWarVictoryPoint[7] == 300000, "guild tables");

        InstanceGuildMember master = new() { GuildID = 7, CharID = 100, CharName = "m", MemberClass = 0, CharLevel = 60, Permission = 8, RefObjID = 1907 };
        InstanceGuildMember other = new() { GuildID = 7, CharID = 50, CharName = "o", MemberClass = 1, CharLevel = 41, SiegeAuthority = 2 };
        msg = new Msg(0x3101);
        master.WriteToMsg(msg);
        Check(msg.PayloadSize == 4 + 3 + 1 + 1 + 4 * 5 + 2 + 4 + 1, "guild member layout " + msg.PayloadSize);

        TestGuild guild = new();
        guild.Record = new InstanceGuild { ID = 7, Name = "guild", Lvl = 1 };
        guild.MasterRecord = master;
        Check(guild.AddMember(1, master, null) == 60, "average of one");
        Check(guild.AddMember(2, other, null) == 50 && guild.MaxLevel == 60, "average and max");
        Check(guild.IsMemberMaster(100) && !guild.IsMemberMaster(50) && !guild.IsMemberMaster(0), "master");
        Check(guild.MemberHasPermission8(100) && !guild.MemberHasPermission8(50), "permission 8");
        Check(guild.CountMembersWithSiegeAuthority(2) == 1 && guild.GetMemberSiegeAuthority(50) == 2, "siege authority");
        Check(!guild.IsMemberCountFull(), "not full");

        msg = new Msg(0x3101);
        guild.WriteInfo(msg, 0x0F);
        Check(Hex(msg) == "07000000" + "05006775696C64" + "01" + "01006D" + "73070000" + "02", "guild info " + Hex(msg));
        msg = new Msg(0x3101);
        guild.WriteToMsg(msg, 0x05);
        // ID, level, count, then the members in CharID order: 50 first
        Check(msg.ReadInt32() == 7 && msg.ReadByte() == 1 && msg.ReadByte() == 2 && msg.ReadInt32() == 50, "member order");

        InstanceGuildWar war = new() { ID = 3 };
        war.SetGuild(0, 9);
        war.SetGuild(1, 7);
        Check(guild.AddHostileGuild(war) && guild.FindHostileEntry(9)?.Side == 1 && guild.IsHostileGuild(9), "hostile entry");
        Check(guild.RemoveHostileGuild(war) && !guild.IsHostileGuild(9), "hostile removed");

        guild.PushCandidate(new TestVote(1, 11));
        guild.PushCandidate(new TestVote(2, 12));
        Check(guild.HasMasterCandidate(2) && !guild.HasMasterCandidate(3), "candidate kind");
        guild.RemoveMasterCandidate(12);
        Check(!guild.HasMasterCandidate(2) && guild.Candidates.Count == 1, "candidate removed");

        InstanceAlliedClan clan = new() { ID = 5 };
        clan.SetAlly(0, 7);
        clan.SetAlly(1, 9);
        TestGuildManager manager = new();
        Alliance alliance = manager.AddAlliance(clan);
        Check(manager.FindAlliance(5) == alliance && manager.FindAlliance(0) == null, "find alliance");
        Check(alliance.CountGuilds() == 2 && alliance.FindEmptySlot() == 2 && alliance.GetMasterGuildID() == 7, "alliance slots");
        Check(manager.AllianceHasGuild(5, 9) && !manager.AllianceHasGuild(5, 8) && !manager.AllianceHasGuild(6, 9), "alliance has guild");
        Check(manager.AddGuildWar(war) && !manager.AddGuildWar(war) && manager.HostileLinks == 1 && manager.FindGuildWar(3) == war, "guild wars");
    }

    public static void CommonTrainingCamp()
    {
        TrainingCampRegInfo reg = new() { ID = 1, Dw04 = 2, Flags = 3, Text = "hi" };
        Msg msg = new(0x7470);
        reg.WriteToMsg(msg);
        Check(Hex(msg) == "0100000002000000030200" + "6869", "reg info " + Hex(msg));
        TrainingCampRegInfo back = new();
        back.ReadFromMsg(msg);
        Check(back.Text == "hi" && back.Flags == 3, "reg info read");

        InstanceTrainingCamp camp = new() { ID = 4, Rank = 2, CommentTitle = "t", Comment = "c", CreationDate = DBTimestamps.Of(2011, 8, 1) };
        msg = new Msg(0x7470);
        TrainingCampRecords.WriteCamp(0x0F, camp, msg);
        Check(Hex(msg) == "04000000" + "DB07" + "0800" + "0100" + "000000000000" + "00000000" + "02" + "010074" + "010063", "camp layout " + Hex(msg));

        TrainingCampCommon common = new(null) { Camp = camp };
        InstanceTrainingCampMember leader = new() { CampID = 4, CharID = 10, CharName = "l", MemberClass = TrainingCampClass.Leader, CharJoinedLevel = 50 };
        InstanceTrainingCampMember trainee = new() { CampID = 4, CharID = 5, CharName = "t", MemberClass = TrainingCampClass.Trainee, CharJoinedLevel = 25 };
        InstanceTrainingCampMember mentor = new() { CampID = 4, CharID = 7, CharName = "m", MemberClass = TrainingCampClass.Mentor, CharJoinedLevel = 31 };
        InstanceTrainingCampBuffStatus buff = new() { BuffType = 4 };
        common.AddMember(1, leader, null, [buff]);
        common.AddMember(1, trainee, null, []);
        common.AddMember(1, mentor, null, []);
        TrainingCampMember l = common.FindMember(10)!;
        Check(l.Buffs.Count == 6 && l.Buffs[0].Record == buff && l.BuffType4Count == 1, "leader buff slots");
        Check(common.FindMember(5)!.Buffs.Count == 2 && common.FindMember(7)!.Buffs.Count == 0, "buff slots by class");
        Check(common.FindMember(5)!.GetGraduateHonor() == 15 && l.GetGraduateHonor() == 0, "graduate honor");
        Check(common.IsMemberLeader(10) && !common.IsMemberLeader(5) && common.CountMentors() == 1 && common.CountTrainees() == 1, "counts");
        Check(!common.IsMentorFull() && !common.IsTraineeFull() && common.GetID() == 4, "not full");
        msg = new Msg(0x7470);
        common.WriteMembersToMsg(msg);
        // count, then the first member (CharID 5): CampID, CharID
        Check(msg.ReadByte() == 3 && msg.ReadInt32() == 4 && msg.ReadInt32() == 5, "member order");
        l.Release();
        Check(!l.InUse && l.Record == null && l.Status == uint.MaxValue, "member released");
    }

    private sealed class TestGuild : GuildCommon
    {
        public override bool Initialize(InstanceGuild record) => true;
        public override void Clear() { }
        public override void PopGPHistory(byte bCount) { }
    }

    private sealed record TestVote(byte Kind, uint ID) : IGuildVote;

    private sealed class TestGuildManager : GuildMgrCommon
    {
        public int HostileLinks;
        public override bool Load() => true;
        public override void Clear() { }
        public override GuildCommon? CreateGuild(InstanceGuild record) => null;
        public override bool AddHostileGuilds(InstanceGuildWar war) => ++HostileLinks > 0;
        public override bool RemoveHostileGuilds(InstanceGuildWar war) => true;
        public override ushort OnCombatResult(InstanceGuildWar war, GuildMember? killer, GuildMember? victim, int nPoint,
                                              string killerName, string victimName) => 0;
        public override void RemoveAlliance(uint dwAllianceID) => Alliances.Remove(dwAllianceID);
        public override bool RemoveGuildWar(InstanceGuildWar war) => GuildWars.Remove((uint)war.ID);
    }
}
