using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Npc;

namespace JmxVsro.GameServer.Commands;

/// <summary>
/// The quest requests of a player (PC_MSG_TABLE_INIT, GObjPC_MsgHandler.cpp): the talk menu choice
/// 0x70D4, the quest requests 0x70D8 / 0x70D9 / 0x70DB, the event guide 0x70EA and the reward
/// choice 0x7515.
/// </summary>
public static class QuestCommands
{
    /// <summary>The talk menu choice: {BYTE choice}.</summary>
    public const ushort MsgTalkMenuSelect = 0x70D4;
    /// <summary>The quest requests: {quest ID}.</summary>
    public const ushort MsgRequestD8 = 0x70D8, MsgRequestD9 = 0x70D9, MsgRequestDB = 0x70DB;
    /// <summary>The event guide bits: {QWORD}.</summary>
    public const ushort MsgEventGuide = 0x70EA;
    /// <summary>The reward choice: {ID, count, count x item ID}.</summary>
    public const ushort MsgRewardSelect = 0x7515;
    /// <summary>The answer of the reward choice.</summary>
    public const ushort MsgRewardSelectAck = 0xB515;
    /// <summary>The first choice of a talk menu that selects an item of the NPC's talk menu.</summary>
    public const uint FirstTalkMenuChoice = 5;
    /// <summary>The IDs from this one are event rewards, the ones below quest rewards.</summary>
    public const uint FirstEventRewardID = 10000;

    /// <summary>Registers the quest requests in the player table.</summary>
    public static void Register(PlayerCommandTable table)
    {
        table.RegisterPlayer(MsgTalkMenuSelect, OnTalkMenuSelect);
        table.RegisterPlayer(MsgRequestD8, static (game, player, msg) => player.Quests.RequestB0D8(game, msg.ReadUInt32()));
        table.RegisterPlayer(MsgRequestD9, static (game, player, msg) => player.Quests.RequestB0D9(game, msg.ReadUInt32()));
        table.RegisterPlayer(MsgRequestDB, static (game, player, msg) => player.Quests.RequestB0DB(game, msg.ReadUInt32()));
        table.RegisterPlayer(MsgEventGuide, static (game, player, msg) => player.OnEventGuideRequest(game, msg.ReadUInt64()));
        table.RegisterPlayer(MsgRewardSelect, OnRewardSelect);
    }

    /// <summary>
    /// CGObjPC::OnTalkMenuSelectReq (sub_516670): the choice goes into the menu context's answer.
    /// With a menu event the selected NPC raises it (2, player); otherwise the choices from 5 on raise
    /// the event of the NPC's talk menu item they select (0, player). Without a town NPC selected,
    /// outside a talk or menu (states 5 / 6, the GS-4132 fix of the C++) or for a choice out of range
    /// the menu ends.
    /// </summary>
    private static void OnTalkMenuSelect(Game game, PlayerCharacter player, Msg msg)
    {
        uint dwChoice = msg.ReadByte();
        player.Menu.Response = dwChoice;
        GameObject? target = player.Relations.FirstTarget;
        byte byState = player.StallState;
        if (target is not NpcNpcObject || byState is not (NpcTalk.StateTalk or NpcTalk.StateMenu))
        {
            player.TerminateMenuReq(game);
            return;
        }
        if (player.Menu.Event is { } menuEvent)
        {
            target.RaiseEventSingle(menuEvent, 2, player);
            return;
        }
        int nCount = player.TalkMenu.Count;
        if (nCount == 0 || dwChoice - FirstTalkMenuChoice > (uint)(nCount - 1))
        {
            player.TerminateMenuReq(game);
            return;
        }
        target.RaiseEventSingle(player.TalkMenu[(int)(dwChoice - FirstTalkMenuChoice)].Handler, 0, player);
    }

    /// <summary>
    /// CGObjPC::OnRewardSelectReq (sub_51B370): the reward items chosen for the quest (ID below 10000)
    /// or event reward of the ID go to the NPC of the player's talk (state 5): event 60 (ID, item,
    /// player) per item, then the menu event (2, player) or event 1 (2, player). The menu ends;
    /// 0xB515 {1}, or {2, 1} for an unknown ID and {2, 2} for a count other than the reward's.
    /// </summary>
    private static void OnRewardSelect(Game game, PlayerCharacter player, Msg msg)
    {
        uint dwID = msg.ReadUInt32();
        byte byCount = msg.ReadByte();
        byte? byRewardCount = dwID < FirstEventRewardID
            ? game.Services.RefData.FindQuestReward(dwID)?.B05
            : game.Services.RefData.FindEventReward(dwID)?.B05;
        byte byError = 0;
        if (byRewardCount == null)
        {
            byError = 1;
        }
        else if (byCount != byRewardCount)
        {
            byError = 2;
        }
        else if (player.Relations.FirstTarget is { } npc && player.StallState == NpcTalk.StateTalk)
        {
            for (int i = byCount; i != 0; --i)
                npc.RaiseEvent(dwID, 60, msg.ReadUInt32(), player);
            if (player.Menu.Event is { } menuEvent)
                npc.RaiseEventSingle(menuEvent, 2, player);
            else
                npc.RaiseEvent2(1, 2, player);
        }
        player.TerminateMenuReq(game);
        if (player.AllocClientMsg(MsgRewardSelectAck) is not { } ack)
            return;
        if (byError != 0)
            ack.WriteByte(2).WriteByte(byError);
        else
            ack.WriteByte(1);
        player.SendClientMsg(ack);
    }
}
