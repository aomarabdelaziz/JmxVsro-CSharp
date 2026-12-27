using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Protocol;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Commands;

/// <summary>
/// The chat and emotion requests of a character (CGObjChar slots 382 and 384, GObjChar_2.cpp).
/// </summary>
public static class ChatCommands
{
    /// <summary>The longest chat text in bytes; a longer one is cut and gets "..." (ReadChatText).</summary>
    public const int MaxTextBytes = 0x80;

    /// <summary>The chat types of 0x7025.</summary>
    public static class ChatType
    {
        public const byte Region = 1, Whisper = 2, RegionGM = 3, Party = 4, Guild = 5, Notice = 7,
            Stall = 9, Ignored = 10, Alliance = 11, TrainingCamp = 16, Dropped = 17;
    }

    /// <summary>The errors of 0xB025.</summary>
    public static class ChatError
    {
        public const ushort NoStall = 5, NoTarget = 3, NoText = 0x2007, NotGM = 0x2008,
            NoParty = 0x200A, NoGuild = 0x200B, Blocked = 0x200D, NoTrainingCamp = 0x200F;
    }

    /// <summary>Registers the handlers of this file in the character's table.</summary>
    public static void Register(PlayerCommandTable table)
    {
        table.RegisterCharacter(GameOpcodes.ChatReq, OnChatRequest);
        table.RegisterCharacter(0x7091, OnEmotionRequest);
    }

    /// <summary>
    /// CGObjChar::OnChatRequest (slot 382, 0x4B1750; 0x7025): {BYTE type, BYTE index, the texts of
    /// the type}. A player whose chat is blocked by the command source (kind 0) gets 0x3405 and
    /// the request is skipped. Types: 1 / 3 the region (3 for a GM; others go through the chat
    /// limiter), 2 a whisper (to a player of this server, else relayed to the shard manager with
    /// no answer), 4 the party, 5 the guild, 7 a GM notice (relayed to the shard manager), 9 the
    /// stall, 10 nothing, 11 the alliance, 16 the training camp, 17 dropped without an answer; any
    /// other type cuts the player off. The player gets 0xB025 {1, or 2 and the error; type, index}.
    /// </summary>
    public static void OnChatRequest(Game game, PlayerCharacter player, Msg msg)
    {
        if (player.Block == null)
            Diagnostics.AssertFail("CGObjChar::OnChatRequest: no region link");
        if (player.Name.Length == 0)
            Diagnostics.AssertFail("CGObjChar::OnChatRequest: no name");
        if (player.NotifyIfBlocked(0))
        {
            msg.SkipRemaining();
            return;
        }

        bool bAnswer = true;
        ushort wResult = 1;
        byte byType = msg.ReadByte();
        byte byIndex = msg.ReadByte();
        if (byIndex == 0xFF)
            Diagnostics.AssertFail("CGObjChar::OnChatRequest: index 0xFF");

        switch (byType)
        {
            case ChatType.Region:
            case ChatType.RegionGM:
                if (player.IsGM)
                {
                    byType = ChatType.RegionGM;
                }
                else
                {
                    byType = ChatType.Region;
                    int nAllowed = player.CheckChatLimit(game.TickCount);
                    if (nAllowed <= 0)
                    {
                        msg.SkipRemaining();
                        if (nAllowed == 0)
                            SendAnswer(player, ChatError.Blocked, byType, byIndex);
                        return;
                    }
                }
                Msg notice = new(GameOpcodes.ChatNotice);
                notice.WriteByte(byType).WriteUInt32(player.GameID).WriteString(ReadChatText(msg));
                player.SendToBlock(notice);
                break;

            case ChatType.Whisper:
                bAnswer = OnWhisper(game, player, msg, byIndex, ref wResult);
                break;

            case ChatType.Party:
                if (player.Party is not { } party)
                {
                    wResult = ChatError.NoParty;
                    break;
                }
                game.Parties.SendChat(party, player.JobState != 4 ? player.NickName : player.Name, ReadChatText(msg));
                break;

            case ChatType.Guild:
                if (player.Guild is not { } guild)
                {
                    wResult = ChatError.NoGuild;
                    break;
                }
                guild.SendChat(game, ReadChatText(msg), player.Name, ChatType.Guild);
                break;

            case ChatType.Alliance:
                if (player.Guild is not { } allianceGuild)
                {
                    wResult = ChatError.NoGuild;
                    break;
                }
                if (game.Guilds.FindAlliance(allianceGuild.AllianceIDChecked) == null)
                {
                    wResult = Social.Guilds.PlayerGuild.ChatNoAlliance;
                    break;
                }
                if (allianceGuild.MasterRecord is not { } master)
                {
                    wResult = 2;
                    break;
                }
                // The master of the guild, or a member with the permission bit 4.
                if (unchecked((uint)master.CharID) != player.CharID
                    && !Social.Guilds.Guild.HasPermission(player.CharID, allianceGuild, Social.Guilds.PlayerGuild.PermissionLockable))
                {
                    wResult = Social.Guilds.PlayerGuild.ChatNoPermission;
                    break;
                }
                allianceGuild.SendChat(game, ReadChatText(msg), player.Name, ChatType.Alliance);
                break;

            case ChatType.Notice:
                if (!player.IsGM)
                {
                    wResult = ChatError.NotGM;
                    break;
                }
                Msg relay = new(GameOpcodes.ShardRelay);
                relay.WriteUInt16(GameOpcodes.ChatReq).WriteByte(ChatType.Notice).WriteString(ReadChatText(msg));
                game.ShardManagerSender(relay);
                break;

            case ChatType.Stall:
                if (player.Stall is not { } stall)
                {
                    wResult = ChatError.NoStall;
                    break;
                }
                stall.SendChat(player.JobState != 4 ? player.NickName : player.Name, ReadChatText(msg));
                break;

            case ChatType.Ignored:
                break;

            case ChatType.TrainingCamp:
                if (player.TrainingCamp is not { } camp)
                {
                    wResult = ChatError.NoTrainingCamp;
                    break;
                }
                Social.TrainingCamps.TrainingCamp.SendChat(game, ReadChatText(msg), player.Name, camp);
                break;

            case ChatType.Dropped:
                msg.SkipRemaining();
                return;

            default:
                // 0, 6, 8, 12 .. 15 and above 17.
                msg.SkipRemaining();
                game.DisconnectPlayer(player, 4);
                return;
        }

        msg.SkipRemaining();
        if (bAnswer)
            SendAnswer(player, wResult, byType, byIndex);
    }

    // The whisper of OnChatRequest: {target, text}. No target: 3; no text: 0x2007. To itself, or
    // to a player who blocks the sender, it only answers success; a player not on this server
    // gets it through the shard manager (0x7808 {0x7025, 2, JID, index, target, name, text}) and
    // the sender no answer. False when no answer goes.
    private static bool OnWhisper(Game game, PlayerCharacter player, Msg msg, byte byIndex, ref ushort wResult)
    {
        string target = msg.ReadString();
        string text = ReadChatText(msg);
        if (target.Length == 0)
        {
            wResult = ChatError.NoTarget;
            return true;
        }
        if (text.Length == 0)
        {
            wResult = ChatError.NoText;
            return true;
        }
        PlayerCharacter? to = game.FindPlayerByName(target);
        if (to == player)
            return true;
        if (to != null)
        {
            // Blocked by the target: the sender is told it went through.
            if (Social.Messenger.WhisperManager.Find(to, player.Name) != Social.Messenger.WhisperManager.Blocked && to.AllocClientMsg(GameOpcodes.ChatNotice) is { } whisper)
            {
                whisper.WriteByte(ChatType.Whisper).WriteString(player.Name).WriteString(text);
                to.SendClientMsg(whisper);
            }
            return true;
        }
        Msg relay = new(GameOpcodes.ShardRelay);
        relay.WriteUInt16(GameOpcodes.ChatReq).WriteByte(ChatType.Whisper).WriteUInt32(player.JID).WriteByte(byIndex)
             .WriteString(target).WriteString(player.Name).WriteString(text);
        game.ShardManagerSender(relay);
        return false;
    }

    // 0xB025 {1 | 2 and the error WORD; type, index}.
    private static void SendAnswer(PlayerCharacter player, ushort wResult, byte byType, byte byIndex)
    {
        if (player.AllocClientMsg(GameOpcodes.ChatAck) is not { } answer)
            return;
        if (wResult == 1)
            answer.WriteByte(1);
        else
            answer.WriteByte(2).WriteUInt16(wResult);
        answer.WriteByte(byType).WriteByte(byIndex);
        player.SendClientMsg(answer);
    }

    /// <summary>
    /// CGObjChar::ReadChatText (sub_4B16A0): the text of a chat request; more than 0x80 bytes are
    /// cut to 0x80 and get "...".
    /// </summary>
    public static string ReadChatText(Msg msg)
    {
        string text = msg.ReadString();
        if (Ansi.Encoding.GetByteCount(text) <= MaxTextBytes)
            return text;
        byte[] bytes = Ansi.Encoding.GetBytes(text);
        return Ansi.Encoding.GetString(bytes, 0, MaxTextBytes) + "...";
    }

    /// <summary>
    /// CGObjChar::OnEmotionRequest (slot 384, 0x4B1630; 0x7091): the emotion BYTE goes to the
    /// region as 0x3091 {game ID, emotion}.
    /// </summary>
    public static void OnEmotionRequest(Game game, PlayerCharacter player, Msg msg)
    {
        byte byEmotion = msg.ReadByte();
        Msg notice = new(GameOpcodes.EmotionNotice);
        notice.WriteUInt32(player.GameID).WriteByte(byEmotion);
        player.SendToBlock(notice);
    }
}
