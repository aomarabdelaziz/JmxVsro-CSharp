using System.Numerics;
using System.Text;
using JmxVsro.BSLib.DB;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;
using JmxVsro.GameServer.World;
using JmxVsro.ServerCommon.Reference;
using JmxVsro.ServerCommon.Shard;

namespace JmxVsro.GameServer.Commands.Gm;

// The movement commands of OnGMCommandReq: 2 MoveToTown, 3 MoveTargetToTown, 8 MoveToPlayer,
// 16 MoveTo, 17 Recall User, 18 Recall Guild, 19 the instance worlds, 31 the move to an NPC
// (sub_520350, CGObjPC::OnCommandMoveToNpc).
public static partial class GmCommands
{
    /// <summary>The longest name (in bytes) command 17 recalls is below this.</summary>
    public const int RecallNameLimit = 0x14;

    /// <summary>The size of the statement buffer of command 31 (szQuery).</summary>
    public const int NpcQuerySize = 0xC00;

    // The function name of the logs of command 31.
    private const string MoveToNpcFunc = "CGObjPC::OnCommandMoveToNpc";

    /// <summary>Command 2, MoveToTown: the GM returns to town (ReturnToTown 0); {1, 2}.</summary>
    private static void OnMoveToTown(GmCommandContext ctx)
    {
        ctx.Player.ReturnToTown(ctx.Game, 0);
        ctx.WriteResult(1, ctx.Command);
        ctx.Log = Fit("MoveToTown: " + ctx.Player.Name);
    }

    /// <summary>
    /// Command 3, MoveTargetToTown {name}: the player of the name returns to town, {1, 3}; one who
    /// is not here: the command goes to the shard manager (no answer).
    /// </summary>
    private static void OnMoveTargetToTown(GmCommandContext ctx)
    {
        string name = ctx.Request.ReadString();
        if (ctx.Game.FindPlayerByName(name) is { } target)
        {
            target.ReturnToTown(ctx.Game, 0);
            ctx.WriteResult(1, ctx.Command);
            ctx.Log = Fit("MoveTargetToTown: " + target.Name);
        }
        else
        {
            ctx.RelayByName(name);
            ctx.Answer = false;
        }
        ctx.End = GmEnd.Check;
    }

    /// <summary>
    /// Command 8, MoveToPlayer {name}: the GM moves to the world, layer and place of the player
    /// (a server move, mode 2): {1, 8}, or {2, 0x1402} when the move fails; a player who is not
    /// here: the command goes to the shard manager (no answer).
    /// </summary>
    private static void OnMoveToPlayer(GmCommandContext ctx)
    {
        string name = ctx.Request.ReadString();
        if (ctx.Game.FindPlayerByName(name) is { } target)
        {
            ushort wRegion = target.Place.Region.Value;
            Vector3 pos = target.Place.Position;
            if (ctx.Game.MovePlayer(ctx.Player, target.WorldID, target.LayerID, wRegion, pos, 2))
            {
                ctx.WriteResult(1, ctx.Command);
                ctx.Log = Fit($"MoveToPlayer: {target.Name} [{wRegion}, ({F6(pos.X)}, {F6(pos.Y)}, {F6(pos.Z)})]");
            }
            else
            {
                ctx.WriteResult(2, ErrorMove);
            }
        }
        else
        {
            ctx.RelayByName(name);
            ctx.Answer = false;
        }
        ctx.End = GmEnd.Check;
    }

    /// <summary>
    /// Command 16, MoveTo {WORD region, float x, y, z, WORD world}: a world one cannot return to
    /// (CGameWorldMgr::CanReturnTo) or a failed move {2, 0x1402}; else the GM moves to layer 1 of
    /// the world (mode 2), {1, 16}.
    /// </summary>
    private static void OnMoveTo(GmCommandContext ctx)
    {
        Msg req = ctx.Request;
        ushort wRegion = req.ReadUInt16();
        Vector3 pos = ReadPosition(req);
        ushort wWorld = req.ReadUInt16();
        if (!ctx.Game.Worlds.CanReturnTo(wWorld))
        {
            ctx.WriteResult(2, ErrorMove);
            return;
        }
        if (ctx.Game.MovePlayer(ctx.Player, wWorld, 1, wRegion, pos, 2))
        {
            ctx.WriteResult(1, ctx.Command);
            ctx.Log = Fit($"MoveTo: [{wRegion}, ({F6(pos.X)}, {F6(pos.Y)}, {F6(pos.Z)})]");
        }
        else
        {
            ctx.WriteResult(2, ErrorMove);
        }
    }

    // GM_POS (sub_4240A0): the 12 bytes of a position.
    private static Vector3 ReadPosition(Msg msg)
    {
        float x = BitConverter.UInt32BitsToSingle(msg.ReadUInt32());
        float y = BitConverter.UInt32BitsToSingle(msg.ReadUInt32());
        float z = BitConverter.UInt32BitsToSingle(msg.ReadUInt32());
        return new Vector3(x, y, z);
    }

    /// <summary>
    /// Command 17, Recall User {name (1 .. 19 bytes), [WORD region, float x, y, z, WORD world]}:
    /// 0x7808 {0x7010, JID, 17, name, WORD region, x, y, z, DWORD world / layer} to the shard
    /// manager with the GM's place and world / layer, or the place of the request in layer 1 of
    /// its world; a name out of range sends nothing. No answer; the log names the user either way.
    /// </summary>
    private static void OnRecallUser(GmCommandContext ctx)
    {
        Msg req = ctx.Request;
        string name = req.ReadString();
        int nBytes = Ansi.Encoding.GetByteCount(name);
        if (nBytes != 0 && (ushort)nBytes < RecallNameLimit)
        {
            ushort wRegion = ctx.Player.Place.Region.Value;
            Vector3 pos = ctx.Player.Place.Position;
            uint dwWorldLayer = GameWorldManager.MakeKey(1, 1);
            if (req.UnreadSize != 0)
            {
                wRegion = req.ReadUInt16();
                pos = ReadPosition(req);
                dwWorldLayer = (dwWorldLayer & 0xFFFF0000) | req.ReadUInt16();
            }
            else
            {
                dwWorldLayer = GameWorldManager.MakeKey(ctx.Player.WorldID, ctx.Player.LayerID);
            }
            Msg relay = ctx.NewRelay();
            relay.WriteString(name).WriteUInt16(wRegion)
                 .WriteSingle(pos.X).WriteSingle(pos.Y).WriteSingle(pos.Z).WriteUInt32(dwWorldLayer);
            ctx.Game.ShardManagerSender(relay);
        }
        ctx.Log = Fit("Recall User: " + name);
        ctx.End = GmEnd.Release;
    }

    /// <summary>
    /// Command 18, Recall Guild {name}: the guild of the name is recalled to the GM's place by the
    /// shard manager, 0x7808 {0x7010, JID, 18, DWORD guild ID, WORD region, x, y, z} (no answer);
    /// an unknown guild {2, 0x1406}.
    /// </summary>
    private static void OnRecallGuild(GmCommandContext ctx)
    {
        string name = ctx.Request.ReadString();
        if (ctx.Game.Guilds.FindGuildByName(name) is { } guild)
        {
            ctx.Answer = false;
            Msg relay = ctx.NewRelay();
            relay.WriteUInt32(guild.GetID()).WriteUInt16(ctx.Player.Place.Region.Value)
                 .WriteSingle(ctx.Player.Place.Position.X).WriteSingle(ctx.Player.Place.Position.Y).WriteSingle(ctx.Player.Place.Position.Z);
            ctx.Game.ShardManagerSender(relay);
            ctx.Log = Fit("Recall Guild: " + name);
        }
        else
        {
            ctx.WriteResult(2, ErrorNoGuild);
        }
        ctx.End = GmEnd.Check;
    }

    /// <summary>
    /// Command 19 {WORD world, WORD instance}: instance 0 creates an instance world of the GM
    /// (CGameWorldMgr::CreateInstanceWorld with {JID, b4 2, b12 1}), another one is entered
    /// (CGameWorldMgr::Sub5F7520, <see cref="GameWorldManager.EnterRelay"/>): {1 | 2, 19}.
    /// </summary>
    private static void OnInstanceWorld(GmCommandContext ctx)
    {
        ushort wWorld = ctx.Request.ReadUInt16();
        ushort wInstance = ctx.Request.ReadUInt16();
        GameWorldCreateParam param = new() { Dw0 = ctx.Player.JID, B12 = 1, B4 = 2 };
        uint dwKey = GameWorldManager.MakeKey(wWorld, wInstance);
        ushort wResult = wInstance == 0
            ? ctx.Game.Worlds.CreateInstanceWorld(ctx.Game, ctx.Player, dwKey, param)
            : ctx.Game.Worlds.EnterRelay(ctx.Game, ctx.Player, dwKey);
        ctx.WriteResult(wResult == 1 ? (byte)1 : (byte)2, ctx.Command);
    }

    /// <summary>
    /// GMMoveToNPC (sub_520350, CGObjPC::OnCommandMoveToNpc), command 31 {code name}: the GM moves
    /// to the NPC of the code name. No code name or reference object: {2, 31}. An NPC of rarity 3 /
    /// 8 is looked up in the game (<see cref="Game.FindObjectByCodeName"/>; unknown here: the
    /// command goes to the shard manager, no answer); the others through
    /// _GetNPCPosByCodename (the code name in the statement with its quotes doubled). Not into a
    /// world whose reference Type is set ({2, 31}); else {1, 31} and the move to layer 1 of the
    /// world (mode 2).
    /// </summary>
    /// <remarks>
    /// The statement runs on the game thread on connection 1, as in the original
    /// (CDatabase::ExecDirectWithParams). Deviation: an unknown world answers {2, 31} (the original
    /// does not test it).
    /// </remarks>
    private static void OnMoveToNpc(GmCommandContext ctx)
    {
        Game game = ctx.Game;
        string codeName = ctx.Request.ReadString();
        ctx.End = GmEnd.Check;
        if (codeName.Length == 0)
        {
            ctx.WriteResult(2, ctx.Command);
            return;
        }
        Vector3 pos = ctx.Player.Place.Position;
        RefObjCommon? refObj = game.Services.RefData.FindRefObjByCodeName(codeName);
        if (refObj == null)
        {
            ctx.WriteResult(2, ctx.Command);
            return;
        }
        ushort wWorldID;
        uint dwRegion;
        if (refObj.Rarity == 3 || refObj.Rarity == 8)
        {
            if (game.FindObjectByCodeName(codeName) is not { } npc)
            {
                ctx.RelayByName(codeName);
                ctx.Answer = false;
                return;
            }
            pos = npc.Place.Position;
            wWorldID = npc.WorldID;
            dwRegion = npc.Place.Region.Value;
        }
        else if (!QueryNpcPosition(game, codeName, out wWorldID, out dwRegion, out pos))
        {
            ctx.WriteResult(2, ctx.Command);
            return;
        }
        if (game.Worlds.FindWorld(wWorldID) is not { } world || world.Ref.Type != 0)
        {
            ctx.WriteResult(2, ctx.Command);
            return;
        }
        ctx.WriteResult(1, ctx.Command);
        game.MovePlayer(ctx.Player, wWorldID, 1, unchecked((ushort)dwRegion), pos, 2);
    }

    // The _GetNPCPosByCodename part of GMMoveToNPC: {CALL _GetNPCPosByCodename ('name', ?, ?, ?,
    // ?, ? )} with the outputs world, region (int) and x, y, z (real). A statement that does not
    // fit logs "Query Statement copy Failed", a failed one "DB Query Error(%d): %s" (false).
    private static bool QueryNpcPosition(Game game, string codeName, out ushort wWorldID, out uint dwRegion, out Vector3 pos)
    {
        wWorldID = 0;
        dwRegion = 0;
        pos = default;
        StringBuilder sqlName = new(codeName.Length + 4);
        foreach (char c in codeName)
        {
            if (c == '\'')
                sqlName.Append('\'');
            sqlName.Append(c);
        }
        string query = $"{{CALL _GetNPCPosByCodename ('{sqlName}', ?, ?, ?, ?, ? )}}";
        if (Ansi.Encoding.GetByteCount(query) >= NpcQuerySize)
        {
            Diagnostics.Log(LogFlags.Fatal, $"[{MoveToNpcFunc}] Query Statement copy Failed");
            return false;
        }
        DBParam[] parameters =
        [
            new() { Type = DBParamType.Integer, IOType = DBParamIO.Output },
            new() { Type = DBParamType.Integer, IOType = DBParamIO.Output },
            new() { Type = DBParamType.Real, IOType = DBParamIO.Output },
            new() { Type = DBParamType.Real, IOType = DBParamIO.Output },
            new() { Type = DBParamType.Real, IOType = DBParamIO.Output },
        ];
        int nResult = game.Services.Queries.ExecuteWithParams(1, query, parameters);
        if ((nResult & ~1) != 0)
        {
            Diagnostics.Log(LogFlags.Fatal, $"[{MoveToNpcFunc}] DB Query Error({nResult}): {query}");
            return false;
        }
        wWorldID = unchecked((ushort)parameters[0].Value);
        dwRegion = unchecked((uint)parameters[1].Value);
        pos = new Vector3((float)parameters[2].RealValue, (float)parameters[3].RealValue, (float)parameters[4].RealValue);
        return true;
    }
}
