using System.Globalization;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Protocol;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Commands.Gm;

/// <summary>
/// How a GM command ends (the labels of sub_51DE90): the answer is sent; sent unless the command
/// cleared <see cref="GmCommandContext.Answer"/>; not sent; or the handler returns at once (no
/// skip of the request, no log).
/// </summary>
public enum GmEnd
{
    /// <summary>GM_END_SEND: the answer goes to the client.</summary>
    Send,
    /// <summary>GM_END_CHECK: the answer goes unless the command relayed itself instead.</summary>
    Check,
    /// <summary>GM_END_RELEASE: no answer.</summary>
    Release,
    /// <summary>GM_END_ABORT: no answer, the request is not skipped, nothing is logged.</summary>
    Abort,
}

/// <summary>
/// One GM command of a player (the locals of CGObjPC::OnGMCommandReq): the game, the GM, the
/// request after the command WORD, the answer 0xB010, the command, how it ends and its log text.
/// </summary>
public sealed class GmCommandContext
{
    internal GmCommandContext(Game game, PlayerCharacter player, Msg request, Msg ack, ushort wCommand)
    {
        Game = game;
        Player = player;
        Request = request;
        Ack = ack;
        Command = wCommand;
    }

    /// <summary>The game.</summary>
    public Game Game { get; }
    /// <summary>The GM who sent the command.</summary>
    public PlayerCharacter Player { get; }
    /// <summary>The request, read past the command WORD.</summary>
    public Msg Request { get; }
    /// <summary>The answer 0xB010 (AllocMsgForPeer).</summary>
    public Msg Ack { get; }
    /// <summary>The command (the WORD of the request).</summary>
    public ushort Command { get; }
    /// <summary>bAnswer: cleared when the command goes to the shard manager instead of answering.</summary>
    public bool Answer { get; set; } = true;
    /// <summary>nEnd: how the command ends.</summary>
    public GmEnd End { get; set; } = GmEnd.Send;
    /// <summary>szLog: the text of CGObjPC::LogGMCommand (nothing for an empty one), 511 characters at most.</summary>
    public string Log { get; set; } = string.Empty;

    /// <summary>WriteResult: {result BYTE, value WORD} into the answer.</summary>
    public void WriteResult(byte byResult, ushort wValue) => Ack.WriteByte(byResult).WriteUInt16(wValue);

    /// <summary>
    /// NewGMRelay: the command for the shard manager, 0x7808 {0x7010, JID, command}; the caller adds
    /// the arguments and sends it (<see cref="Game.ShardManagerSender"/>).
    /// </summary>
    public Msg NewRelay()
    {
        Msg relay = new(GameOpcodes.ShardRelay);
        relay.WriteUInt16(GmCommands.GmRelayKind).WriteUInt32(Player.JID).WriteUInt16(Command);
        return relay;
    }

    /// <summary>RelayGMCommandByName: the command with the name of a player who is not here goes to the shard manager.</summary>
    public void RelayByName(string name)
    {
        Msg relay = NewRelay();
        relay.WriteString(name);
        Game.ShardManagerSender(relay);
    }
}

/// <summary>
/// The GM command request of a player, 0x7010 (CGObjPC::OnGMCommandReq, 0x51DE90,
/// Object\GObjPC_MsgHandler_SpecialCommand.cpp): {WORD command, its arguments}; the answer 0xB010
/// {1 | 2, WORD command or error, ...}. The commands are a table by their ID; the files of this
/// folder hold them by theme.
/// </summary>
/// <remarks>
/// The commands the shard manager passes back (0x780B, CGame::OnGMCommand) are not part of this
/// request.
/// </remarks>
public static partial class GmCommands
{
    /// <summary>The GM command request.</summary>
    public const ushort MsgGmCommandRequest = 0x7010;
    /// <summary>MSG_GM_COMMAND_ACK: the answer.</summary>
    public const ushort MsgGmCommandAck = 0xB010;
    /// <summary>GM_RELAY_KIND: the inner opcode of a command relayed in 0x7808 {0x7010, JID, command, ...}.</summary>
    public const ushort GmRelayKind = 0x7010;
    /// <summary>The kind of the GM command log in 0x7808 {0x302C, JID, text} (CGObjPC::LogGMCommand).</summary>
    public const ushort GmLogKind = 0x302C;

    /// <summary>GM_ERROR_STATE: an unknown command that has a level.</summary>
    public const ushort ErrorState = 5;
    /// <summary>GM_ERROR_MOVE: the move failed.</summary>
    public const ushort ErrorMove = 0x1402;
    /// <summary>GM_ERROR_NOT_ALLOWED: the GM's level does not reach the command's.</summary>
    public const ushort ErrorNotAllowed = 0x1403;
    /// <summary>GM_ERROR_NO_PLAYER: no player of the name.</summary>
    public const ushort ErrorNoPlayer = 0x1404;
    /// <summary>GM_ERROR_BODY_MODE: the body mode cannot change.</summary>
    public const ushort ErrorBodyMode = 0x1405;
    /// <summary>GM_ERROR_NO_GUILD: no guild of the name.</summary>
    public const ushort ErrorNoGuild = 0x1406;

    /// <summary>GM_LOG_SIZE: the size of the log text buffer (511 characters and the end).</summary>
    public const int LogSize = 0x200;

    // The source file the CLAMP log names (GM_SOURCE_FILE).
    private const string SourceFile = "D:\\WORK2005\\Source\\SilkroadOnline\\Server\\SR_GameServer\\Object\\GObjPC_MsgHandler_SpecialCommand.cpp";

    private delegate void GmCommandHandler(GmCommandContext ctx);

    // The commands by their ID (the cases of the switch of OnGMCommandReq).
    private static readonly GmCommandHandler?[] s_handlers = BuildTable();

    private static GmCommandHandler?[] BuildTable()
    {
        GmCommandHandler?[] table = new GmCommandHandler?[56];
        // Information (GmCommands.Info.cs).
        table[1] = OnFindPlayer;
        table[4] = OnShowMeStatistics;
        table[5] = OnShowMeCharData;
        table[25] = OnWho;
        table[26] = OnWho;
        // Movement and recall (GmCommands.Movement.cs).
        table[2] = OnMoveToTown;
        table[3] = OnMoveTargetToTown;
        table[8] = OnMoveToPlayer;
        table[16] = OnMoveTo;
        table[17] = OnRecallUser;
        table[18] = OnRecallGuild;
        table[19] = OnInstanceWorld;
        table[31] = OnMoveToNpc;
        // Monsters and items (GmCommands.Spawn.cs).
        table[6] = OnSummonMonster;
        table[12] = OnSummonMonster;
        table[7] = OnDropItem;
        table[20] = OnKillMob;
        table[38] = OnDropRentItem;
        // Moderation (GmCommands.Moderation.cs).
        table[13] = OnBanPlayer;
        table[14] = OnSetBodyMode;
        table[15] = OnSetBodyMode;
        // Quests (GmCommands.Quests.cs).
        table[27] = OnQuestCommand;
        table[28] = OnQuestCommand;
        table[29] = OnQuestCommand;
        table[30] = OnQuestCommand;
        // World and shard (GmCommands.World.cs).
        table[10] = OnSetGameTime;
        table[21] = OnEventDaemonRegister;
        table[22] = OnEventDaemonUnregister;
        table[32] = OnSiegeJob;
        table[33] = OnShardByte;
        table[42] = OnShard34BB;
        table[43] = OnShard34BB;
        table[48] = OnShard74B0;
        table[50] = OnShard74D0;
        table[55] = OnRunTrigger;
        return table;
    }

    /// <summary>Registers 0x7010 in the player table.</summary>
    public static void Register(PlayerCommandTable table) => table.RegisterPlayer(MsgGmCommandRequest, OnGmCommandRequest);

    /// <summary>
    /// CGObjPC::OnGMCommandReq (0x51DE90): the command WORD; a GM whose level does not reach the
    /// command's (CGObjPC::vf397, <see cref="ServerCommon.Shard.GMLevelManager.HasCommandLevel"/>
    /// with the security level of the login) gets {2, 0x1403} and the request is skipped. Otherwise
    /// the command runs on the answer 0xB010; a command without a case gets {2, 5} (and the empty
    /// answer after it, as the original sends it). Then the answer is sent or dropped
    /// (<see cref="GmEnd"/>), the request skipped and the log text goes to the shard manager
    /// (<see cref="LogGmCommand"/>).
    /// </summary>
    public static void OnGmCommandRequest(Game game, PlayerCharacter player, Msg msg)
    {
        ushort wCommand = msg.ReadUInt16();
        if (!HasGmPermission(game, player, wCommand))
        {
            player.SendError(MsgGmCommandAck, ErrorNotAllowed);
            msg.SkipRemaining();
            return;
        }
        Msg ack = player.AllocClientMsg(MsgGmCommandAck) ?? new Msg(MsgGmCommandAck);
        GmCommandContext ctx = new(game, player, msg, ack, wCommand);
        GmCommandHandler? handler = wCommand < s_handlers.Length ? s_handlers[wCommand] : null;
        if (handler != null)
            handler(ctx);
        else
            player.SendError(MsgGmCommandAck, ErrorState);
        if (ctx.End == GmEnd.Abort)
            return;

        if (ctx.End == GmEnd.Check && ctx.Answer)
            ctx.End = GmEnd.Send;
        if (ctx.End == GmEnd.Send)
            player.SendClientMsg(ack);
        msg.SkipRemaining();
        LogGmCommand(game, player, ctx.Log);
    }

    /// <summary>
    /// CGObjPC::vf397 (0x4E5960; CCmdSrcNet::HasGMPermission): the GM levels of the game
    /// (<see cref="GameServices.GMLevels"/>) for the security level of the player's login; false
    /// without a login.
    /// </summary>
    public static bool HasGmPermission(Game game, PlayerCharacter player, ushort wCommand) =>
        player.UserInfo is { } info && game.Services.GMLevels.HasCommandLevel(wCommand, info.SecLevel);

    /// <summary>
    /// CGObjPC::LogGMCommand (sub_513F20): the text of a GM command goes to the log of the shard
    /// manager, 0x7808 {0x302C, JID, text}; nothing for an empty text.
    /// </summary>
    public static void LogGmCommand(Game game, PlayerCharacter player, string text)
    {
        if (text.Length == 0)
            return;
        Msg msg = new(GameOpcodes.ShardRelay);
        msg.WriteUInt16(GmLogKind).WriteUInt32(player.JID).WriteString(text);
        game.ShardManagerSender(msg);
    }

    // GMFormat (StringCchPrintfA into the 0x200 buffer): the text, cut to 511 characters (the
    // original asserts on most of the cut texts).
    private static string Fit(string text) => text.Length < LogSize ? text : text[..(LogSize - 1)];

    // The printf formats of the texts in the invariant culture: %.2f, %f.
    private static string F2(float f) => ((double)f).ToString("F2", CultureInfo.InvariantCulture);
    private static string F6(float f) => ((double)f).ToString("F6", CultureInfo.InvariantCulture);

    // LogClamp: the CLAMP of the item count to 1 .. nMax (the original logs a maximum below the minimum).
    private static void LogClamp(int nMax, int nLine) =>
        NetEngineLog.Write(LogFlags.FatalToFile, string.Create(CultureInfo.InvariantCulture,
            $"CLAMP() ==> min({1.0:F3}) exceeded max({(double)nMax:F3}) value), File: {SourceFile}, Line: {nLine}"));

    // The "Not ported yet" line of a part of a command, once.
    private static void Note(ref int nNoted, string text)
    {
        if (Interlocked.Exchange(ref nNoted, 1) == 0)
            Diagnostics.Log(LogFlags.Notify, "Not ported yet: " + text);
    }
}
