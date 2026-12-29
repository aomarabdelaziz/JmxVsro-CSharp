using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Objects;

// Slot 169 (ChattingByProxy): the chat an object says for the quest scripts (QUEST_MOB_TALK).
public abstract partial class GameObject
{
    /// <summary>
    /// IGObj::ChattingByProxy (slot 169, 0x57F3B0; QuestManager.cpp): an object that is not a
    /// character logs "## Illegal ##  IGObj::ChattingByProxy Entered! TypeID: %u" (0x2000001) and
    /// asserts. False (the assert's 0).
    /// </summary>
    public virtual bool ChattingByProxy(string text)
    {
        Diagnostics.Log(0x2000001, "## Illegal ##  IGObj::ChattingByProxy Entered! TypeID: " + TypeID);
        Diagnostics.AssertFail("IGObj::ChattingByProxy");
        return false;
    }
}
