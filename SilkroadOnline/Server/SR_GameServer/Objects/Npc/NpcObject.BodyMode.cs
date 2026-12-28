using JmxVsro.BSNet;

namespace JmxVsro.GameServer.Objects.Npc;

// The body mode of an NPC (GObjChar.cpp: CGObjChar::SetBodyMode slot 198, CGObjChar::SendStateChange).
public abstract partial class NpcObject
{
    // State byte 5: the berserk bonus flag; its parameter 189 under key 3.
    private const int StateBerserkFlag = 5;
    private const ushort ParamBerserk = 189;

    /// <summary>
    /// CGObjChar::SetBodyMode (GObjChar.cpp:1141) of a character that is not a player, with
    /// (mode, 0xFF, 0, 0): the berserk flag (byte 5) goes, its parameter 189 too; a change of
    /// either goes to the region (state kind 4); the body mode (byte 3). The Hwan bonuses and the
    /// event 27 are a player's only, and no next mode is given.
    /// </summary>
    public void SetBodyMode(byte byMode)
    {
        if (_state[StateBerserkFlag] == 1)
            Params.Remove(ParamBerserk, 3);
        if (byMode != _state[CharStateByte.BodyMode] || _state[StateBerserkFlag] != 0)
        {
            _state[StateBerserkFlag] = 0;
            SendStateChange(4, byMode);
        }
        _state[CharStateByte.BodyMode] = byMode;
    }

    /// <summary>
    /// CGObjChar::SendStateChange (GObjChar.cpp:474): 0x30BF {game ID, kind, value} to the region
    /// (kind 4 value 1 adds state byte 5); nothing without a command source.
    /// </summary>
    public void SendStateChange(byte byKind, byte byValue)
    {
        if (Tactics == null)
            return;
        Msg msg = new(PlayerCharacter.MsgStateChange);
        msg.WriteUInt32(GameID).WriteByte(byKind).WriteByte(byValue);
        if (byKind == 4 && byValue == 1)
            msg.WriteByte(_state[StateBerserkFlag]);
        SendToBlock(msg);
    }
}
