using System.Globalization;
using JmxVsro.BSNet;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Cos;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Logging;

/// <summary>
/// The builder of the log database rows (CLogBuilder, Transaction.cpp): it fills a row from the
/// game objects and posts its write (<see cref="LogWriteJob"/>): character rows to the third overlap
/// task, item rows to the fourth.
/// </summary>
/// <remarks>
/// The character log (each feature passes its operation; the login's are
/// <see cref="CharLogOperation"/>) and the item log (LogBuilder.Items.cs, LogBuilder.Trade.cs).
/// </remarks>
/// <param name="queries">The log database (read when a job is made).</param>
public sealed partial class LogBuilder(Func<ILogQueries> queries)
{
    /// <summary>
    /// CMainProcess::PostJobToTask to m_apOverlapTask[2]: posts the job; false without the task (the
    /// job then goes back to its pool). Null: nothing is posted.
    /// </summary>
    public Func<LogWriteJob, bool>? Poster { get; set; }
    /// <summary>The owner task of the jobs (AQ_Base::InitOwner: the main task), read when a job is made.</summary>
    public Func<ProcessTask?>? Owner { get; set; }
    /// <summary>InterlockedIncrement(&amp;g_lQueryCount) per write.</summary>
    public Action? CountQuery { get; set; }

    /// <summary>CLogBuilder::LogChar: a character row of the player (nothing without one).</summary>
    public bool LogChar(string? desc, PlayerCharacter? player, byte byOperation, uint dwData1, uint dwData2)
    {
        if (player == null)
            return false;
        CharLogEntry entry = new() { CharID = player.CharID, Operation = byOperation, Data1 = dwData1, Data2 = dwData2 };
        FillCharLog(entry, desc, player);
        return PostCharLog(entry);
    }

    /// <summary>
    /// CLogBuilder::LogChar of operation 19 (FillCharLog case 19): a player's kill of
    /// <paramref name="other"/>; kind 5 (a guild war) is "[my guild vs his guild(victim: name)]",
    /// another "[My: job, murder state, team] [His(name): job, murder state, team]", with the place.
    /// </summary>
    /// <remarks>
    /// Deviation: the original's first data is the other player's pointer (written to the row as
    /// it is); the port writes its game ID. A player without a guild is "unknown guild".
    /// </remarks>
    public bool LogCharVersus(PlayerCharacter player, PlayerCharacter other, byte byOperation, uint dwKind)
    {
        CharLogEntry entry = new() { CharID = player.CharID, Operation = byOperation, Data1 = other.GameID, Data2 = dwKind };
        entry.Description = dwKind == 5
            ? $"[{GuildNameOr(player)} vs {GuildNameOr(other)}(victim: {other.Name})]"
            : VersusText(player, other);
        entry.Position = FormatPosition(player);
        return PostCharLog(entry);
    }

    // CGObjPC::GetGuildName leaves the default "unknown guild" of FillCharLog without a guild.
    private static string GuildNameOr(PlayerCharacter pc) => pc.Guild?.Name ?? "unknown guild";

    /// <summary>CLogBuilder::GetJobName: the name of the trade job state.</summary>
    public static string JobName(CharacterObject chr) => chr.GetJobState() switch
    {
        1 => "Trader",
        2 => "Robber",
        3 => "Hunter",
        _ => "no job",
    };

    /// <summary>CLogBuilder::GetMurderStateName: the name of the PK state.</summary>
    public static string MurderStateName(byte byState) => byState switch
    {
        0 => "Neutral",
        1 => "Assaulter",
        2 => "Murderer",
        _ => "Unknown",
    };

    /// <summary>CLogBuilder::GetFreeBattleTeamName: the name of the free battle team.</summary>
    public static string FreeBattleTeamName(PlayerCharacter? player) => player?.FreeBattleTeam switch
    {
        1 => "JuJak",
        2 => "HyeonMu",
        3 => "CheongRyong",
        4 => "BackHo",
        5 => "Kirin",
        _ => "no freebattle team",
    };

    /// <summary>CLogBuilder::LogCharByID: a character row of the character ID (nothing for 0).</summary>
    public bool LogCharByID(string? desc, uint dwCharID, byte byOperation, uint dwData1, uint dwData2)
    {
        if (dwCharID == 0)
            return false;
        CharLogEntry entry = new() { CharID = dwCharID, Operation = byOperation, Data1 = dwData1, Data2 = dwData2 };
        FillCharLog(entry, desc, null);
        return PostCharLog(entry);
    }

    /// <summary>
    /// CLogBuilder::FillCharLog (Transaction.cpp): the text and the place of a character row by its
    /// operation; then a row still without text takes <paramref name="desc"/>.
    /// </summary>
    /// <remarks>
    /// <list type="bullet">
    /// <item>9 the gold of the record and the place; 11 the gold.</item>
    /// <item>20 / 101 the killer (Data1, a game ID): "By Unknown Object", a player's
    /// "[My: ...] [His(name): ...]", a monster's "[My: job, murder state, team] vs [Monster: name]",
    /// a mercenary's "[His(owner) guild:[guild]"; with the place.</item>
    /// <item>21 with Data1 3 and a resurrecter (Data2): its name, "Unknown(^^;)" when it is gone.</item>
    /// <item>60 / 61 / 103 / 104 the text (asserted without); 67 / 107 the text, else "unknown".</item>
    /// <item>82 "Mercenary Count[%d]"; 96 "Trijob Reward Received: %u gold"; 97 "Trader Contributed
    /// to hunter guild: %u gold"; 100 the place; 106 "CampID : %d".</item>
    /// <item>211 / 212 "name,%d" ("##Nonamed##" without a name); 215 a gold pet's death
    /// (both data cleared, nothing for a silk pet); 235 / 236 "FortressName : %s, ItemName : %s";
    /// 243 the text and the place.</item>
    /// </list>
    /// Operation 19 is <see cref="LogCharVersus"/>; 73 and 75 .. 77 come with their text from the
    /// callers. Deviation: the original's 75 .. 77 and 215 data are pointers (a war record, the pet);
    /// the port passes the IDs.
    /// </remarks>
    private void FillCharLog(CharLogEntry entry, string? desc, PlayerCharacter? player)
    {
        bool bHasDesc = !string.IsNullOrEmpty(desc);
        switch (entry.Operation)
        {
            case CharLogOperation.EnterWorld when player != null:
                entry.Description = player.Record.RemainGold.ToString(CultureInfo.InvariantCulture);
                entry.Position = FormatPosition(player);
                break;
            case CharLogOperation.Gold when player != null:
                entry.Description = player.Record.RemainGold.ToString(CultureInfo.InvariantCulture);
                break;
            case 20 or 101 when player != null:
                entry.Description = KillerText(player, FindObject?.Invoke(entry.Data1) as CharacterObject);
                entry.Position = FormatPosition(player);
                break;
            case 21:
                if (entry.Data1 == 3 && entry.Data2 != 0)
                    entry.Description = FindObject?.Invoke(entry.Data2) is CharacterObject resurrecter
                        ? resurrecter.GetCharName() : "Unknown(^^;)";
                break;
            case 60 or 61 or 103 or 104:
                if (bHasDesc)
                    entry.Description = desc!;
                else
                    Util.Diagnostics.AssertFail("CLogBuilder::FillCharLog: no text for " + entry.Operation);
                break;
            case 67 or 107:
                if (bHasDesc)
                {
                    entry.Description = desc!;
                }
                else
                {
                    entry.Description = "unknown";
                    Util.Diagnostics.AssertFail("CLogBuilder::FillCharLog: no text for " + entry.Operation);
                }
                break;
            case 82:
                entry.Description = string.Create(CultureInfo.InvariantCulture, $"Mercenary Count[{(int)entry.Data2}]");
                break;
            case 93 or 94 or 95:
                if (desc == null)
                    Util.Diagnostics.AssertFail("CLogBuilder::FillCharLog: no text for " + entry.Operation);
                break;
            case 96:
                entry.Description = string.Create(CultureInfo.InvariantCulture, $"Trijob Reward Received: {entry.Data1} gold");
                break;
            case 97:
                entry.Description = string.Create(CultureInfo.InvariantCulture, $"Trader Contributed to hunter guild: {entry.Data1} gold");
                break;
            case 100 when player != null:
                entry.Position = FormatPosition(player);
                break;
            case 106:   // the training camp: joined
                entry.Description = string.Create(CultureInfo.InvariantCulture, $"CampID : {(int)entry.Data1}");
                break;
            case 211 or 212:
                entry.Description = string.Create(CultureInfo.InvariantCulture, $"{(bHasDesc ? desc : "##Nonamed##")},{(int)entry.Data1}");
                break;
            case 215:
                if (!FillPetDeath(entry, player))
                    return;
                break;
            case 235 or 236:
            {
                RefSiegeFortress? fortress = null;
                foreach (RefSiegeFortress row in RefData?.SiegeFortresses ?? [])
                {
                    if (row.FortressID == (int)entry.Data1)
                    {
                        fortress = row;
                        break;
                    }
                }
                if (fortress == null)
                {
                    Util.Diagnostics.AssertFail("CLogBuilder::FillCharLog: fortress " + (int)entry.Data1);
                    string name = entry.Operation == 235 ? "LOG_CHAREVENT_SIEGE_FORTRESS_REWARD_ADD_SUCCESS_ITEM" : "LOG_CHAREVENT_SIEGE_FORTRESS_REWARD_ADD_FAILED_ITEM";
                    Util.Diagnostics.Log(LogFlags.FatalToFile, $"[{name}] Not found SiegeFortress information!!. FortressID : {(int)entry.Data1}");
                    break;
                }
                entry.Description = $"FortressName : {fortress.CodeName128}, ItemName : {desc ?? "(null)"}";
                break;
            }
            case 243:
                if (bHasDesc)
                    entry.Description = desc!;
                else
                    Util.Diagnostics.AssertFail("CLogBuilder::FillCharLog: no text for 243");
                if (player != null)
                    entry.Position = FormatPosition(player);
                break;
            // 80, 85, 210, 214, 216 .. 219 and 237 take the text below.
        }
        if (entry.Description.Length == 0 && bHasDesc)
            entry.Description = desc!;
    }

    // FillCharLog cases 20 / 101: the text of the object that killed the player (or its COS).
    private static string KillerText(PlayerCharacter player, CharacterObject? killer)
    {
        if (killer == null || !killer.IsChar)
            return "By Unknown Object";
        if (killer is PlayerCharacter his)
            return VersusText(player, his);
        if (!killer.IsMercenary)
            return $"[My: {MineText(player, ", ")}] vs [Monster: {killer.GetCharName()}]";
        string strName = "Unknown";
        string strGuild = "Unknown";
        if (CosObject.OwnerOf(killer) is { } owner)
        {
            strName = owner.Name;
            strGuild = owner.Guild?.Name ?? strGuild;
        }
        return $"[His({strName}) guild:[{strGuild}]";
    }

    // FillCharLog case 215: a gold pet (Data2) killed by Data1; false (no text, no place) for a
    // missing or silk pet and for one that is not a gold pet ("who are you ? -_-+").
    private bool FillPetDeath(CharLogEntry entry, PlayerCharacter? player)
    {
        CharacterObject? pet = FindObject?.Invoke(entry.Data2) as CharacterObject;
        CharacterObject? killer = FindObject?.Invoke(entry.Data1) as CharacterObject;
        entry.Data2 = 0;
        entry.Data1 = 0;
        if (pet == null || pet.IsSilkPet)
            return false;
        if (!pet.IsGoldPet || pet is not CosObject cos)
        {
            Util.Diagnostics.Log(LogFlags.Fatal, "who are you ? -_-+");
            return false;
        }
        int nHGP = (ushort)cos.Record.HGP;
        string text = string.Empty;
        if (nHGP == 0)
        {
            text = "Starvation";
        }
        else if (killer == null || !killer.IsChar)
        {
            text = string.Create(CultureInfo.InvariantCulture, $"By Unknown Obj[HP: {pet.CurHP}, HGP: {nHGP}]");
        }
        else if (killer is PlayerCharacter his)
        {
            if (player != null)
                text = $"{MineText(player, ",")},{pet.GetCharName()} vs {his.Name}(PC),{MineText(his, ",")}";
        }
        else if (killer.IsPet)
        {
            if (CosObject.OwnerOf(killer) is { } owner && player != null)
                text = $"{MineText(player, ",")},{pet.GetCharName()} vs {killer.GetCharName()}(PET),{MineText(owner, ",")}";
        }
        else if (killer.IsMonster)
        {
            if (player != null)
                text = $"{MineText(player, ",")} vs {killer.GetCharName()}";
        }
        else
        {
            text = string.Create(CultureInfo.InvariantCulture, $"By Unknown Obj[RefID: {killer.Ref?.ID ?? 0}]");
        }
        entry.Description = text;
        if (player != null)
            entry.Position = FormatPosition(player);
        return true;
    }

    // LOG_CHAR_TEXTS::Fill: the job, murder state and free battle team names of a player.
    private static string MineText(PlayerCharacter pc, string separator) =>
        string.Join(separator, JobName(pc), MurderStateName(pc.PKState), FreeBattleTeamName(pc));

    // FormatPlayerVsPlayer: "[My: job, murder state, team] [His(name): job, murder state, team]".
    private static string VersusText(PlayerCharacter mine, PlayerCharacter his) =>
        $"[My: {MineText(mine, ", ")}] [His({his.Name}): {MineText(his, ", ")}]";

    /// <summary>
    /// CLogBuilder::FormatPosition: "area name(0xregion) (x, z)" of the object's region (the
    /// coordinates truncated); empty outside a region.
    /// </summary>
    public static string FormatPosition(GameObject obj)
    {
        if (obj.Region?.Ref is not { } refRegion)
            return string.Empty;
        var place = obj.Place;
        return string.Create(CultureInfo.InvariantCulture,
            $"{refRegion.AreaName}(0x{place.Region.Value:x}) ({(int)place.Position.X}, {(int)place.Position.Z})");
    }

    /// <summary>CLogBuilder::PostCharLog: the write job to the third overlap task; false when it is not posted.</summary>
    private bool PostCharLog(CharLogEntry entry)
    {
        LogWriteJob? job = LogWriteJob.Create(Owner?.Invoke(), queries(), entry, CountQuery);
        if (job == null)
            return false;
        if (Poster != null && Poster(job))
            return true;
        job.ReturnToPool();
        return false;
    }
}
