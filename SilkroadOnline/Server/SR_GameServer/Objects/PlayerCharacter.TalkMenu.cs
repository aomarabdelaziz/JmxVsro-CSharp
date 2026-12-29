using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Objects;

/// <summary>
/// The menu context of a player (CGObjPC +0x2018, packed; slot 86 GetMenuContext): what the quest
/// scripts' menus keep while one is shown (sQuestMenuContext of QuestScriptUtil.h, then the DWORDs
/// ShowMenu / ShowRewardWindow set). The sixth DWORD (+0x14, the logout countdown) is kept by the
/// player itself.
/// </summary>
public sealed class QuestMenuContext
{
    /// <summary>+00 m_by00.</summary>
    public byte Flag { get; set; }
    /// <summary>+01 m_dwPage: the page of the talk the quest shows.</summary>
    public uint Page { get; set; }
    /// <summary>+05 m_dwResponse: the answer of the player (the BYTE of 0x70D4; 5: accept / next).</summary>
    public uint Response { get; set; }
    /// <summary>+0C (m_adw2018[3]): the quest (or ID) of the menu shown (ShowMenu / ShowRewardWindow's first argument).</summary>
    public uint QuestID { get; set; }
    /// <summary>+10 (m_adw2018[4], +0x2028): the NPC event registration the answers raise; null without one.</summary>
    public QuestEventRegistration? Event { get; set; }
}

// The talk menus of a player (GObjPC_Talk.cpp: 0x4EC8C0 .. 0x4ECBB0, 0x4F0420 .. 0x4F0730): the
// script menus 0x30D4 / 0x3514 and the talk menu items of the selected NPC (m_lst2194).
public sealed partial class PlayerCharacter
{
    /// <summary>MSG_TALK_MENU: a menu of the quest scripts (kind, title, the items).</summary>
    public const ushort MsgTalkMenu = 0x30D4;
    /// <summary>MSG_REWARD_WINDOW: the reward window of a quest (ShowRewardWindow).</summary>
    public const ushort MsgRewardWindow = 0x3514;
    /// <summary>TALK_MENU_MAX_ITEMS: the most items of a menu.</summary>
    public const int TalkMenuMaxItems = 64;
    /// <summary>A player with this many quests in progress sees "SN_TALK_COMMON_MAXQUEST" for an accept item.</summary>
    public const int MaxRecvQuests = 0x21;

    private readonly List<TalkMenuItem> _talkMenu = [];

    /// <summary>+0x2194 m_lst2194: the talk menu items of the selected NPC (ShowTalkMenu).</summary>
    public IReadOnlyList<TalkMenuItem> TalkMenu => _talkMenu;

    /// <summary>CGObjPC::IsFirstTalkMenuEnable (slot 162, 0x4F0730): menus are allowed and the player has talk menu items.</summary>
    public bool IsFirstTalkMenuEnable => MenuAllowed && _talkMenu.Count != 0;

    /// <summary>CGObjPC::ClearTalkMenu (sub_4F0540): the talk menu items go.</summary>
    public void ClearTalkMenu() => _talkMenu.Clear();

    /// <summary>
    /// CGObjPC::ShowTalkMenu (sub_4F0420; CGObjChar::vf227): the talk menu items of an NPC become the
    /// player's, each enabled (the NPC's item too). Only while menus are allowed.
    /// </summary>
    public void ShowTalkMenu(IReadOnlyList<TalkMenuItem> items)
    {
        ClearTalkMenu();
        if (!MenuAllowed)
            return;
        foreach (TalkMenuItem item in items)
        {
            item.Enabled = true;
            _talkMenu.Add(new TalkMenuItem(item.Name, item.Handler, true));
        }
    }

    /// <summary>
    /// CGObjPC::ShowFirstTalkMenu (slot 163, 0x4F05D0): the enabled talk menu items as a selection
    /// menu (kind 4) titled by the selected town NPC when it has a talk menu; without a town NPC the
    /// menu ends.
    /// </summary>
    /// <remarks>The original throws (out of range) for an empty selection; the port sends it with no items.</remarks>
    public void ShowFirstTalkMenu(Game game)
    {
        if (Relations.FirstTarget is not NpcNpcObject npc)
        {
            TerminateMenuReq(game);
            return;
        }
        if (!npc.IsFirstTalkMenuEnable)
            return;
        List<string> items = [];
        foreach (TalkMenuItem item in _talkMenu)
        {
            if (item.Enabled)
                items.Add(item.Name);
        }
        ShowMenu(0, 4, npc.TalkMenuTitle ?? string.Empty, items, items.Count, null, null, 0);
    }

    /// <summary>
    /// CGObjPC::EnableTalkMenuItem (slot 164, 0x4F0490): without <paramref name="bEnable"/> (always
    /// while menus are not allowed) the first item of the name (case ignored) is removed. True.
    /// </summary>
    public bool EnableTalkMenuItem(string name, bool bEnable)
    {
        if (!MenuAllowed)
            bEnable = false;
        for (int i = 0; i < _talkMenu.Count; ++i)
        {
            if (!bEnable && string.Equals(_talkMenu[i].Name, name, StringComparison.OrdinalIgnoreCase))
            {
                _talkMenu.RemoveAt(i);
                return true;
            }
        }
        return true;
    }

    /// <summary>
    /// CGObjPC::ShowMenu (slot 84, 0x4EC930): the quest and the event go into the menu context; while
    /// menus are allowed 0x30D4 {kind, title}, kind 4 with the items, kind 5 with the items, a text
    /// and a DWORD. The count is kept within 0 .. 64 (logged from 64 on); an "SN_TALK_COMMON_ACCEPT"
    /// item reads "SN_TALK_COMMON_MAXQUEST" once the player has 33 quests in progress. 1; 0 when menus
    /// are not allowed.
    /// </summary>
    public int ShowMenu(uint dwQuestID, byte byKind, string title, IReadOnlyList<string> items, int nCount,
                        QuestEventRegistration? menuEvent, string? text, uint dwValue)
    {
        Menu.QuestID = dwQuestID;
        Menu.Event = menuEvent;
        if (!MenuAllowed)
            return 0;
        if (AllocClientMsg(MsgTalkMenu) is not { } msg)
            return 0;
        msg.WriteByte(byKind).WriteString(title);

        if (nCount >= TalkMenuMaxItems)
            Diagnostics.Log(0x2000001, $"Count is over Max Selection List Item Count! (count:{nCount}, Max:{TalkMenuMaxItems})");
        nCount = Math.Clamp(nCount, 0, TalkMenuMaxItems);
        nCount = Math.Min(nCount, items.Count);
        string[] shown = new string[nCount];
        for (int i = 0; i < nCount; ++i)
        {
            string item = items[i];
            shown[i] = item == "SN_TALK_COMMON_ACCEPT" && Quests.GetRecvQuestCount() >= MaxRecvQuests
                ? "SN_TALK_COMMON_MAXQUEST"
                : item;
        }

        if (byKind is 4 or 5)
        {
            msg.WriteByte(unchecked((byte)nCount));
            foreach (string item in shown)
                msg.WriteString(item);
            if (byKind == 5)
                msg.WriteString(text).WriteUInt32(dwValue);
        }
        SendClientMsg(msg);
        return 1;
    }

    /// <summary>
    /// CGObjPC::ShowRewardWindow (slot 206, 0x4EC8C0): the ID and the event go into the menu context;
    /// 0x3514 {ID, BYTE, text}. 1.
    /// </summary>
    public int ShowRewardWindow(uint dwID, byte byValue, string text, QuestEventRegistration? menuEvent)
    {
        Menu.QuestID = dwID;
        Menu.Event = menuEvent;
        if (AllocClientMsg(MsgRewardWindow) is not { } msg)
            return 1;
        msg.WriteUInt32(dwID).WriteByte(byValue).WriteString(text);
        SendClientMsg(msg);
        return 1;
    }
}
