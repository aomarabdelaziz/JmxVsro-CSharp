using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Social.Messenger;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Db;

namespace JmxVsro.GameServer.Commands;

/// <summary>
/// The messenger and whisper block requests of a player (GObjPC_MsgHandler.cpp: OnMessengerReqB302
/// 0x7302 .. OnWhisperBlockReq 0x730D).
/// </summary>
public static class MessengerCommands
{
    /// <summary>GUILD_MAIL_MEMBERS: a guild mail to the listed names that are members (guild level 3).</summary>
    public const byte GuildMailMembers = 1;
    /// <summary>GUILD_MAIL_ANY: a guild mail to every listed name (guild level 4).</summary>
    public const byte GuildMailAny = 2;


    /// <summary>Registers the handlers of this file in the player's table.</summary>
    public static void Register(PlayerCommandTable table)
    {
        table.RegisterPlayer(MessengerOpcodes.AddFriendReq, OnAddFriendRequest);
        table.RegisterPlayer(MessengerOpcodes.FriendAnswerReq, OnFriendAnswerRequest);
        table.RegisterPlayer(MessengerOpcodes.RemoveFriendReq, OnRemoveFriendRequest);
        table.RegisterPlayer(MessengerOpcodes.MemoListReq, OnMemoListRequest);
        table.RegisterPlayer(MessengerOpcodes.SendMemoReq, OnSendMemoRequest);
        table.RegisterPlayer(MessengerOpcodes.ReadMemoReq, OnReadMemoRequest);
        table.RegisterPlayer(MessengerOpcodes.DeleteMemoReq, OnDeleteMemoRequest);
        table.RegisterPlayer(MessengerOpcodes.GuildMailReq, OnGuildMailRequest);
        table.RegisterPlayer(MessengerOpcodes.WhisperBlockReq, OnWhisperBlockRequest);
    }

    /// <summary>
    /// CGObjPC::OnMessengerReqB302 (0x517F90; 0x7302 {name}): the friend request
    /// (<see cref="MessengerManager.RequestAddFriend"/>); a refusal answers 0xB302 {2, error}.
    /// </summary>
    public static void OnAddFriendRequest(Game game, PlayerCharacter player, Msg msg)
    {
        string name = msg.ReadString();
        ushort wResult = game.Messengers.RequestAddFriend(player, name);
        if (wResult != 1)
            player.SendError(MessengerOpcodes.AddFriendAck, wResult);
    }

    /// <summary>
    /// CGObjPC::OnMessengerRelayReq (0x518080; 0x7303): the request goes to the shard manager as
    /// 0xBC00 (GameMsg_SendBC00).
    /// </summary>
    /// <remarks>BUG(GS-878), kept: the relay carries the opcode 0xB302 (the answer of 0x7302), not 0xB303.</remarks>
    public static void OnFriendAnswerRequest(Game game, PlayerCharacter player, Msg msg) =>
        game.Parties.SendBC00(msg, MessengerOpcodes.AddFriendAck);

    /// <summary>
    /// CGObjPC::OnMessengerReqB304 (0x5180B0; 0x7304 {CharID}): the friend removal
    /// (<see cref="MessengerManager.RequestRemoveFriend"/>); a refusal answers 0xB304 {2, error}.
    /// </summary>
    public static void OnRemoveFriendRequest(Game game, PlayerCharacter player, Msg msg)
    {
        uint dwCharID = msg.ReadUInt32();
        ushort wResult = game.Messengers.RequestRemoveFriend(player, dwCharID);
        if (wResult != 1)
            player.SendError(MessengerOpcodes.RemoveFriendAck, wResult);
    }

    /// <summary>
    /// CGObjPC::OnMemoListReq (0x5180F0; 0x730B): the memo list of the player
    /// (<see cref="MessengerManager.SendMemoList"/>); a refusal answers 0xB30B {2, error}.
    /// </summary>
    public static void OnMemoListRequest(Game game, PlayerCharacter player, Msg msg)
    {
        ushort wResult = MessengerManager.SendMemoList(player);
        if (wResult != 1)
            player.SendError(MessengerOpcodes.MemoListAck, wResult);
    }

    /// <summary>
    /// CGObjPC::OnMessengerReqB309 (0x518120; 0x7309 {receiver, text}): a blocked chat skips the
    /// request; a receiver CheckSqlInjection refuses answers 0xB309 {2, 2}, such a text {2, 0x6410};
    /// else the memo job (<see cref="MessengerManager.RequestSendMemo"/>), a refusal {2, error}.
    /// </summary>
    public static void OnSendMemoRequest(Game game, PlayerCharacter player, Msg msg)
    {
        if (player.NotifyIfBlocked(0))
        {
            msg.SkipRemaining();
            return;
        }
        string to = msg.ReadString();
        string text = msg.ReadString();
        if (ShardDb.CheckSqlInjection(to, out _) == 1)
        {
            player.SendError(MessengerOpcodes.SendMemoAck, MessengerError.Failed);
            return;
        }
        if (ShardDb.CheckSqlInjection(text, out _) == 1)
        {
            player.SendError(MessengerOpcodes.SendMemoAck, MessengerError.TextLength);
            return;
        }
        ushort wResult = game.Messengers.RequestSendMemo(player, to, text);
        if (wResult != 1)
            player.SendError(MessengerOpcodes.SendMemoAck, wResult);
    }

    /// <summary>
    /// CGObjPC::OnMessengerReqB308 (0x518780; 0x7308 {index}): the memo is read
    /// (<see cref="MessengerManager.ReadMemo"/>); a refusal answers 0xB308 {2, error}.
    /// </summary>
    public static void OnReadMemoRequest(Game game, PlayerCharacter player, Msg msg)
    {
        byte byIndex = msg.ReadByte();
        ushort wResult = game.Messengers.ReadMemo(player, byIndex);
        if (wResult != 1)
            player.SendError(MessengerOpcodes.ReadMemoAck, wResult);
    }

    /// <summary>
    /// CGObjPC::OnMessengerReqB30A (0x5187D0; 0x730A {index}): the memo is deleted
    /// (<see cref="MessengerManager.DeleteMemo"/>); a refusal answers 0xB30A {2, error}.
    /// </summary>
    public static void OnDeleteMemoRequest(Game game, PlayerCharacter player, Msg msg)
    {
        byte byIndex = msg.ReadByte();
        ushort wResult = game.Messengers.DeleteMemo(player, byIndex);
        if (wResult != 1)
            player.SendError(MessengerOpcodes.DeleteMemoAck, wResult);
    }

    /// <summary>
    /// CGObjPC::OnGuildMailReq (0x518330; 0x730C {kind, count, names, text}): a blocked chat skips
    /// the request; a player without a guild is refused 0xB30C {2, 0x6416} (the rest skipped);
    /// a member's mail goes on in <see cref="RequestGuildMail"/> with the guild's level
    /// (CGuild::GetLevelChecked) and member list (CGuild::FindMemberByName).
    /// </summary>
    public static void OnGuildMailRequest(Game game, PlayerCharacter player, Msg msg)
    {
        if (player.NotifyIfBlocked(0))
        {
            msg.SkipRemaining();
            return;
        }
        if (player.Guild is not { } guild)
        {
            ExchangeCommands.SendRefused(player, msg, MessengerOpcodes.GroupMemoAck, MessengerError.NoGuild);
            return;
        }
        RequestGuildMail(game, player, msg, guild.LevelChecked, name => guild.FindMemberByName(name) != null);
    }

    /// <summary>
    /// The part of CGObjPC::OnGuildMailReq after the guild check: the kind (1 the listed members,
    /// guild level 3; 2 every listed name, guild level 4; else refused 5) with the guild's level
    /// (a low level refused 0x6415, the rest skipped); the names (a name CheckSqlInjection refuses
    /// skips the rest of the request, no answer; kind 1 keeps the members only); the text (refused:
    /// no answer); then <see cref="MessengerManager.SendGuildMail"/>, a refusal 0xB30C {2, error}.
    /// </summary>
    /// <param name="nGuildLevel">CGuild::GetLevelChecked of the player's guild.</param>
    /// <param name="isMember">CGuild::FindMemberByName of the player's guild.</param>
    public static void RequestGuildMail(Game game, PlayerCharacter player, Msg msg, int nGuildLevel, Func<string, bool> isMember)
    {
        byte byKind = msg.ReadByte();
        if (byKind == GuildMailMembers)
        {
            if (nGuildLevel < 3)
            {
                ExchangeCommands.SendRefused(player, msg, MessengerOpcodes.GroupMemoAck, MessengerError.GuildLevel);
                return;
            }
        }
        else if (byKind == GuildMailAny)
        {
            if (nGuildLevel < 4)
            {
                ExchangeCommands.SendRefused(player, msg, MessengerOpcodes.GroupMemoAck, MessengerError.GuildLevel);
                return;
            }
        }
        else
        {
            ExchangeCommands.SendRefused(player, msg, MessengerOpcodes.GroupMemoAck, 5);
            return;
        }
        byte byCount = msg.ReadByte();
        List<string> names = new(byCount);
        for (int i = 0; i < byCount; ++i)
        {
            string name = msg.ReadString();
            if (ShardDb.CheckSqlInjection(name, out _) == 1)
            {
                msg.SkipRemaining();
                return;
            }
            if (byKind != GuildMailMembers || isMember(name))
                names.Add(name);
        }
        string text = msg.ReadString();
        if (ShardDb.CheckSqlInjection(text, out _) == 1)
            return;
        ushort wResult = game.Messengers.SendGuildMail(names, player, text);
        if (wResult != 1)
            player.SendError(MessengerOpcodes.GroupMemoAck, wResult);
    }

    /// <summary>
    /// CGObjPC::OnWhisperBlockReq (0x518DB0; 0x730D {kind, name}): kind 1 adds the name
    /// (<see cref="WhisperManager.AddBlock"/>), 2 removes it (<see cref="WhisperManager.DelBlock"/>);
    /// a posted job answers later (0xB30D from its answer). Otherwise 0xB30D {kind, result}: for
    /// kind 1 the list's 1 / 2 / 3 become 3 / 1 / 2, anything else 4; for kind 2 a 3 becomes 2,
    /// anything else 4; another kind asserts and answers 4.
    /// </summary>
    public static void OnWhisperBlockRequest(Game game, PlayerCharacter player, Msg msg)
    {
        byte byResult = 4;
        byte byKind = msg.ReadByte();
        string name = msg.ReadString();
        if (byKind == WhisperManager.KindAdd)
        {
            switch (WhisperManager.AddBlock(game, player, name))
            {
                case WhisperManager.Done:
                    return;
                case WhisperManager.Full:
                    byResult = 3;
                    break;
                case WhisperManager.Blocked:
                    byResult = 1;
                    break;
                case WhisperManager.NotBlocked:
                    byResult = 2;
                    break;
                default:
                    byResult = 4;
                    break;
            }
        }
        else if (byKind == WhisperManager.KindRemove)
        {
            int nResult = WhisperManager.DelBlock(game, player, name);
            if (nResult == WhisperManager.Done)
                return;
            byResult = (byte)(2 * (nResult != WhisperManager.NotBlocked ? 1 : 0) + 2);
        }
        else
        {
            Diagnostics.AssertFail("CGObjPC::OnWhisperBlockReq: kind " + byKind);
        }
        if (player.AllocClientMsg(MessengerOpcodes.WhisperBlockAck) is not { } ack)
            return;
        ack.WriteByte(byKind).WriteByte(byResult);
        player.SendClientMsg(ack);
    }
}
