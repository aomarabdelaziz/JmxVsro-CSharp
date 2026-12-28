using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Objects;

/// <summary>The talk states of a player (state byte 6, GObjPC_MsgHandler.cpp) and the NPC talk answers.</summary>
public static class NpcTalk
{
    /// <summary>PC_STATE_TALK: a talk with an NPC (interactions 2 and 10).</summary>
    public const byte StateTalk = 5;
    /// <summary>PC_STATE_MENU: a menu of an NPC (the other interactions: shop, chest, ...).</summary>
    public const byte StateMenu = 6;
    /// <summary>MSG_NPC_TALK_ACK.</summary>
    public const ushort MsgTalkAck = 0xB046;
    /// <summary>MSG_NPC_MENU_END: the end of the talk or menu.</summary>
    public const ushort MsgMenuEnd = 0xB04B;
    /// <summary>NPC_TALK_ERR_BUSY: the player is in a state or casting.</summary>
    public const ushort ErrorBusy = 0x1C0B;
    /// <summary>NPC_TALK_ERR_TARGET.</summary>
    public const ushort ErrorTarget = 3;
    /// <summary>NPC_TALK_ERR_NO_INTERACT: the NPC does not offer the interaction.</summary>
    public const ushort ErrorNoInteraction = 5;
    /// <summary>NPC_TALK_ERR_TRIJOB: a job changer refuses the player's job.</summary>
    public const ushort ErrorTrijob = 0x1C26;
    /// <summary>NPC_MENU_ERR_NOT_TALKING / ERROR_NO_INTERACTION: no talk, or the NPC is not the player's selection.</summary>
    public const ushort ErrorNotTalking = 0x1C0D;
    /// <summary>The not-offered interaction of the NPC's requests (chest, gacha: 0x1C0F).</summary>
    public const ushort ErrorNoNpcInteraction = 0x1C0F;
    /// <summary>TARGET_FILTER_NPC / INTERACTION_NPC_TYPE_FILTER: the TypeID filter of the NPC requests (0x146).</summary>
    public const uint NpcTypeFilter = 0x146;
}

public sealed partial class PlayerCharacter
{
    /// <summary>+0x1CA0 m_bTalking: an NPC selection prepared a talk (CGObjChar::WriteAvailableInteractions).</summary>
    public bool Talking { get; internal set; }

    /// <summary>
    /// +0x2028 (m_adw2018[4]): the menu event of a script's menu; 0 without one. The quest
    /// scripts that set it come with Phase 8.
    /// </summary>
    public uint MenuEvent { get; internal set; }

    /// <summary>
    /// +0x2194 (m_lst2194): the talk menu items of the selected NPC (CGObjPC::ShowTalkMenu). The NPC
    /// talk menus of the quest scripts come with Phase 8: the list is always empty.
    /// </summary>
    public int TalkMenuItemCount => 0;

    /// <summary>
    /// CGObjPC::IsFirstTalkMenuEnable (slot 162, 0x4F0730): menus are allowed and the player has
    /// talk menu items (none until the quest scripts, Phase 8).
    /// </summary>
    public bool IsFirstTalkMenuEnable => TalkMenuItemCount != 0;

    /// <summary>CGObjPC::ClearTalkMenu (0x4F0410): the talk menu items go.</summary>
    public void ClearTalkMenu()
    {
    }

    /// <summary>The state byte 6 of the talk (the interaction state; <see cref="StallState"/> reads the same byte).</summary>
    internal void SetTalkState(byte byState) => _state[PlayerStateByte.Stall] = byState;

    /// <summary>
    /// CGObjPC::FindInteractionNPC (sub_4E72A0): the town NPC of the ID within range (the type
    /// filter 0x146) that the player selected (the player's first relation observes it): 1, else
    /// 0x1C0D; otherwise the result of FindTarget. A target that is not a town NPC is asserted (and
    /// refused here, where the original would read past a monster's object).
    /// </summary>
    public ushort FindInteractionNPC(Game game, uint dwTargetID, out NpcNpcObject? npc)
    {
        npc = null;
        ushort wResult = FindTarget(game, dwTargetID, NpcTalk.NpcTypeFilter, out CharacterObject? target);
        if (wResult != FindTargetResult.Ok)
            return wResult;
        if (target is not NpcNpcObject found)
        {
            Diagnostics.AssertFail("CGObjPC::FindInteractionNPC: not a town NPC");
            return NpcTalk.ErrorNotTalking;
        }
        npc = found;
        if (found.Relations.HasObserver(Relations.GetRelation(0)))
            return 1;
        return NpcTalk.ErrorNotTalking;
    }

    /// <summary>SendMenuEnd (GObjPC_MsgHandler.cpp:977): 0xB04B {1}.</summary>
    public void SendMenuEnd()
    {
        if (AllocClientMsg(NpcTalk.MsgMenuEnd) is not { } msg)
            return;
        msg.WriteByte(1);
        SendClientMsg(msg);
    }

    /// <summary>
    /// CGObjPC::TerminateMenuReq (0x5107C0): a talk or menu (states 5 / 6) ends with the NPC (a
    /// town NPC hears event 10), the state goes to 0, the selection leaves and {1} is answered; a
    /// prepared talk in state 0 only clears and answers {1}; any other state answers 0x1C0D. The
    /// talk menu and the menu event are cleared at the end (the GS-4132 fix of the C++).
    /// </summary>
    /// <remarks>
    /// The NPC gets PC_TRIJOB_BLOCK::OnTalkEnd (<see cref="OnTrijobTalkEnd"/>). A town NPC with
    /// quotations and a player whose cart holds trade goods (slot 186) registers the trader:
    /// CGame::AddCaravan, the char log 98 "Trader Registered, TradeRisk: %d" (the trade scale level),
    /// RenewTradeTimedJob. Not ported yet: another town NPC's event 10 (the event handlers of the
    /// quests, Phase 8).
    /// </remarks>
    public void TerminateMenuReq(Game game)
    {
        byte byState = StallState;
        if (byState is NpcTalk.StateMenu or NpcTalk.StateTalk)
        {
            if (Relations.FirstTarget is { } npc)
            {
                OnTrijobTalkEnd(game, npc);
                if (npc is NpcNpcObject { HasQuotations: true } && CosMgr.CartHasTradeItem)
                {
                    game.AddCaravan(GameID);
                    string desc = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Trader Registered, TradeRisk: {GetTradeScaleLevel(game)}");
                    game.Services.Log.LogChar(desc, this, 98, 0, 0);
                    RenewTradeTimedJob(game);
                }
                else if (npc is NpcNpcObject)
                {
                    NoteNpcPart("the NPC's talk end event 10 (TerminateMenuReq; the quest event handlers, Phase 8)");
                }
            }
            if (StallState == NpcTalk.StateTalk)
                Talking = false;
            SetTalkState(0);
            Relations.DetachFirst(0);
            SendMenuEnd();
        }
        else if (byState == 0 && Talking)
        {
            Talking = false;
            SendMenuEnd();
        }
        else
        {
            SendError(NpcTalk.MsgMenuEnd, NpcTalk.ErrorNotTalking);
        }
        ClearTalkMenu();
        MenuEvent = 0;
    }

    /// <summary>
    /// CGObjPC::WriteAvailableInteractions (slot 227, 0x4EF0C0): the interactions of the player (the
    /// count, then the kinds), the job state and, unless it is 4, the trijob level.
    /// </summary>
    public override void WriteAvailableInteractions(Game game, PlayerCharacter player, Msg msg)
    {
        byte byJobState = GetJobState();
        msg.WriteByte(unchecked((byte)Interactions.Count));
        foreach (byte byKind in Interactions)
            msg.WriteByte(byKind);
        msg.WriteByte(byJobState);
        if (byJobState != 4)
            msg.WriteByte(Trijob?.Level ?? 0);
    }

    /// <summary>
    /// PC_TRIJOB_BLOCK::WriteSafeTradeState (sub_60E690): for a trader (job type 1) selecting a town
    /// NPC with interaction 12, the safety option BYTE (TRADE_SAFETY_OPTION, 0xFF without the
    /// config); with option 0 the able count is reset on a new day (the last safe trade set to the
    /// day's 0:00:00 and the trijob part saved, mask 0x400), then the BYTEs TRADE_SAFETY_NUM (0
    /// without the config) and the able count.
    /// </summary>
    public void WriteSafeTradeState(Game game, CharacterObject target, Msg msg)
    {
        if (target is not NpcNpcObject npc || !npc.HasInteraction(NpcInteraction.SpecialTrade) || Trijob?.JobType != 1)
            return;
        JmxVsro.ServerCommon.Reference.ReferenceData refData = game.Services.RefData;
        int nSafetyOption = refData.TryGetConfigInt("TRADE_SAFETY_OPTION", out int nOption) ? nOption : 0xFF;
        if (!refData.TryGetConfigInt("TRADE_SAFETY_NUM", out int nNum))
            nNum = 0;
        msg.WriteByte(unchecked((byte)nSafetyOption));
        if (nSafetyOption != 0)
            return;
        DateTime now = game.LocalNow();
        if (SafeTrade is not { } safeTrade)
        {
            Diagnostics.AssertFail("PC_TRIJOB_BLOCK::WriteSafeTradeState: no safe trade record");
            return;
        }
        BSLib.DB.DBTimestamp last = safeTrade.LastSafeTrade;
        if (last.Day != now.Day || last.Month != now.Month || last.Year != now.Year)
        {
            safeTrade.AbleCount = 0;
            safeTrade.LastSafeTrade = new BSLib.DB.DBTimestamp(unchecked((short)now.Year), (ushort)now.Month, (ushort)now.Day, 0, 0, 0, 0);
            game.BackupPlayer(this, 0x400);
        }
        msg.WriteByte(unchecked((byte)nNum));
        msg.WriteByte(unchecked((byte)safeTrade.AbleCount));
    }

    private static readonly HashSet<string> s_npcNotes = [];

    /// <summary>A part of the NPC interactions that is not ported: logged once per text ("Not ported yet: ...").</summary>
    internal static void NoteNpcPart(string text)
    {
        lock (s_npcNotes)
        {
            if (!s_npcNotes.Add(text))
                return;
        }
        Diagnostics.Log(LogFlags.Notify, "Not ported yet: " + text);
    }
}
