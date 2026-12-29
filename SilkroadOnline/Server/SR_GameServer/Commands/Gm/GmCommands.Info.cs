using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Params;

namespace JmxVsro.GameServer.Commands.Gm;

// The information commands of OnGMCommandReq: 1 FindPlayer, 4 ShowMeStatistics, 5 ShowMeCharData,
// 25 / 26 Who (sub_521050).
public static partial class GmCommands
{
    /// <summary>GMWho: the nick name answer of a player without one.</summary>
    public const string NoNickName = "##DONT_HAVE_NICKNAME##";

    /// <summary>
    /// Command 1, FindPlayer {name}: {1, 1, "Pos of NAME: AREA (x, y, z)"} with the area name of
    /// the player's region (CGObjPC::GetBlock128Name: the reference region's AreaName); a player
    /// without a region ends the command at once (no answer, no skip, no log); a player who is not
    /// here: the command goes to the shard manager (no answer).
    /// </summary>
    private static void OnFindPlayer(GmCommandContext ctx)
    {
        string name = ctx.Request.ReadString();
        PlayerCharacter? target = ctx.Game.FindPlayerByName(name);
        if (target != null)
        {
            if (target.Region is not { } region)
            {
                ctx.End = GmEnd.Abort;
                return;
            }
            Vector3Text(target, out string x, out string y, out string z);
            string text = Fit($"Pos of {target.Name}: {region.Ref?.AreaName ?? string.Empty} ({x}, {y}, {z})");
            ctx.WriteResult(1, ctx.Command);
            ctx.Ack.WriteString(text);
            ctx.Log = Fit("FindPlayer: " + text);
        }
        else
        {
            ctx.RelayByName(name);
            ctx.Answer = false;
        }
        ctx.End = GmEnd.Check;
    }

    private static void Vector3Text(PlayerCharacter pc, out string x, out string y, out string z)
    {
        x = F2(pc.Place.Position.X);
        y = F2(pc.Place.Position.Y);
        z = F2(pc.Place.Position.Z);
    }

    /// <summary>
    /// Command 4, ShowMeStatistics: {1, 4, DWORD players, DWORD other characters, DWORD 0 items}.
    /// </summary>
    /// <remarks>
    /// The other characters are the original's CClassLink&lt;CGObjChar&gt; count less the players;
    /// the port counts the NPCs and monsters of the game (<see cref="Game.Npcs"/>).
    /// </remarks>
    private static void OnShowMeStatistics(GmCommandContext ctx)
    {
        uint dwPCs = unchecked((uint)ctx.Game.PlayerCount);
        uint dwNPCs = unchecked((uint)ctx.Game.Npcs.Count);
        uint dwItems = 0;
        ctx.WriteResult(1, ctx.Command);
        ctx.Ack.WriteUInt32(dwPCs).WriteUInt32(dwNPCs).WriteUInt32(dwItems);
        ctx.Log = Fit($"ShowMeStatistics: [PC: {(int)dwPCs}, NPC: {(int)dwNPCs}, ItemOnGrd: {(int)dwItems}");
    }

    /// <summary>
    /// Command 5, ShowMeCharData {name}: {1, 5, "Stat of NAME >> Level: .., Str: .., Int: .., HP:
    /// cur/max MP: cur/max"}; nothing is written for a player who is not here (the empty answer
    /// goes).
    /// </summary>
    private static void OnShowMeCharData(GmCommandContext ctx)
    {
        string name = ctx.Request.ReadString();
        PlayerCharacter? target = ctx.Game.FindPlayerByName(name);
        if (target == null)
            return;
        int nInt = (int)target.GetParam(ParamID.Intellect);
        int nStr = (int)target.GetParam(ParamID.Strength);
        string text = Fit($"Stat of {name} >> Level: {target.Level}, Str: {nStr}, Int: {nInt}, HP: {target.CurHP}/{target.MaxHP} MP: {target.CurMP}/{target.MaxMP}");
        ctx.WriteResult(1, ctx.Command);
        ctx.Ack.WriteString(text);
        ctx.Log = Fit("ShowMeCharData: " + text);
    }

    /// <summary>
    /// GMWho (sub_521050): 25 the character name of the player of the name in the second name map
    /// ("Who1"), 26 the nick name of the player of the name ("Who2", <see cref="NoNickName"/>
    /// without one): {1, command, the name}; {2, command, the name, 0x1404} without a player or
    /// with an empty character name.
    /// </summary>
    private static void OnWho(GmCommandContext ctx)
    {
        string name = ctx.Request.ReadString();
        string found = string.Empty;
        string kind = string.Empty;
        bool bFound = false;
        if (ctx.Command == 25)
        {
            if (ctx.Game.FindPlayerByName2(name) is { } target)
            {
                found = target.Name;
                kind = "Who1";
                bFound = true;
            }
        }
        else if (ctx.Game.FindPlayerByName(name) is { } target)
        {
            found = target.NickName;
            if (found.Length == 0)
                found = NoNickName;
            kind = "Who2";
            bFound = true;
        }
        if (bFound && found.Length != 0)
        {
            ctx.Ack.WriteByte(1).WriteUInt16(ctx.Command).WriteString(found);
            ctx.Log = Fit($"{kind}: {name}");
            return;
        }
        ctx.Ack.WriteByte(2).WriteUInt16(ctx.Command).WriteString(name).WriteUInt16(ErrorNoPlayer);
    }
}
