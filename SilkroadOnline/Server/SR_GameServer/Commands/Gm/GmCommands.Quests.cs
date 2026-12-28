namespace JmxVsro.GameServer.Commands.Gm;

// The quest commands of OnGMCommandReq: 27 .. 30 (GMQuestCommand, s_aQuestCommand) for the GM's
// own character.
public static partial class GmCommands
{
    // s_aQuestCommand: the statement start of the commands 27 .. 30 and whether the request names
    // a quest.
    private static readonly (string Call, bool WithQuest)[] s_questCommands =
    [
        ("{CALL _InsertQuestinCharByName ( '", true),       // 27
        ("{CALL _ResetQuestByCharName ( '", false),         // 28
        ("{CALL _InsertEndQuestinCharByName ( '", true),    // 29
        ("{CALL _RemoveQuestByCharName ( '", true),         // 30
    ];

    /// <summary>
    /// GMQuestCommand, the commands 27 .. 30 [{quest code name}]: "{CALL _InsertQuestinCharByName
    /// ( 'NAME', 'QUEST' )}" (27), "{CALL _ResetQuestByCharName ( 'NAME' )}" (28),
    /// _InsertEndQuestinCharByName (29), _RemoveQuestByCharName (30) for the GM's character goes to
    /// the database (AQ_BrutalQuery::Post, <see cref="Game.PostTimedJobBrutalQuery"/>), {1,
    /// command}, and the GM moves to the same place again (mode 2: the character, its quests
    /// included, loads again). Nothing (the empty answer) without a quest name.
    /// </summary>
    /// <remarks>The names go into the statement as they are, as in the original.</remarks>
    private static void OnQuestCommand(GmCommandContext ctx)
    {
        (string call, bool bWithQuest) = s_questCommands[ctx.Command - 27];
        string quest = string.Empty;
        if (bWithQuest)
            quest = ctx.Request.ReadString();
        if (bWithQuest && quest.Length == 0)
            return;
        string query = call + ctx.Player.Name;
        if (bWithQuest)
            query += "', '" + quest;
        query += "' )}";
        ctx.Game.PostTimedJobBrutalQuery(query);
        ctx.WriteResult(1, ctx.Command);
        MoveToOwnPlace(ctx);
    }

    // MoveToOwnPlace: the GM moves to the own place in the own world / layer again (mode 2).
    private static void MoveToOwnPlace(GmCommandContext ctx)
    {
        Objects.PlayerCharacter pc = ctx.Player;
        ctx.Game.MovePlayer(pc, pc.WorldID, pc.LayerID, pc.Place.Region.Value, pc.Place.Position, 2);
    }
}
