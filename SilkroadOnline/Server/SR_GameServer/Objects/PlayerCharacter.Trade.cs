using JmxVsro.GameServer.Logging;
using JmxVsro.GameServer.Protocol;
using JmxVsro.GameServer.Trade;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Objects;

/// <summary>The exchange and stall state of a player (GObjPC.cpp, GObjPC_MsgHandler.cpp).</summary>
public sealed partial class PlayerCharacter
{
    /// <summary>QB_BLOCK_TRADE: the quest block bit of the exchange.</summary>
    public const uint QuestBlockTrade = 0x100;
    /// <summary>QB_BLOCK_FMARKET: the quest block bit of the stalls.</summary>
    public const uint QuestBlockFMarket = 0x200;

    /// <summary>+m_dwTradeID: the exchange the player is in, 0 for none.</summary>
    public uint TradeID { get; private set; }

    /// <summary>+0x1CC4 m_pStall: the stall the player owns or visits, null for none.</summary>
    public FleaMarket? Stall { get; private set; }

    /// <summary>
    /// +m_dw217C: the quest blocks (QB_*), set and cleared by the quest slots
    /// (PlayerCharacter.QuestSlots.cs) and reset by the quest manager.
    /// </summary>
    public uint QuestBlocks { get; internal set; }

    /// <summary>+m_dw21D4: the value the stall notice shows instead of the static avatar's (0: none).</summary>
    public uint Field21D4 { get; private set; }

    /// <summary>CGObjPC::QB_IsBlocked: a bit of <paramref name="dwFlag"/> is set in the quest blocks.</summary>
    public bool IsQuestBlocked(uint dwFlag) => (QuestBlocks & dwFlag) != 0;

    /// <summary>Obj::SetField_0x21D4 (0x4F0F20).</summary>
    public void SetField21D4(uint dwValue) => Field21D4 = dwValue;

    /// <summary>
    /// CGObjPC::GetAvatarNoticeParam (sub_4F0F00): +0x21D4 when set, else Param1 of the static
    /// avatar record (0 when the player has none; the original reads its record unchecked).
    /// </summary>
    public uint GetAvatarNoticeParam()
    {
        uint dwValue = StaticAvatars.Count > 0 ? unchecked((uint)StaticAvatars[0].Param1) : 0;
        if (Field21D4 != 0)
            dwValue = Field21D4;
        return dwValue;
    }

    /// <summary>
    /// CGObjPC::CanStartTrade (sub_4EA050): no trade quest block, alive, state byte 6 clear and
    /// state byte 7 not 1 (a trade ID then asserts).
    /// </summary>
    public bool CanStartTrade()
    {
        if (IsQuestBlocked(QuestBlockTrade))
            return false;
        if (LifeState != 1)
            return false;
        if (_state[PlayerStateByte.Stall] != 0 || _state[PlayerStateByte.State07] == 1)
            return false;
        if (TradeID != 0)
            Diagnostics.AssertFail("CGObjPC::CanStartTrade: trade ID");
        return true;
    }

    /// <summary>
    /// CGObjPC::SetTradeID (sub_4EA0A0): the ID; the inventory is protected from the penalty drop
    /// while it is set.
    /// </summary>
    public void SetTradeID(uint dwTradeID)
    {
        TradeID = dwTradeID;
        Inventory.ProtectItemsFromPenaltyDrop(dwTradeID != 0 ? 1 : 0);
    }

    /// <summary>The bare <c>m_dwTradeID = 0</c> of CloseTradeAndStall / LeaveTradeStates (no unlock).</summary>
    internal void ClearTradeID() => TradeID = 0;

    /// <summary>The bare <c>m_pStall = NULL</c> of CloseTradeAndStall.</summary>
    internal void ClearStall() => Stall = null;

    /// <summary>State byte 6 (PC_STATE_TRADE): the trade / stall state.</summary>
    internal void SetTradeState(byte byState) => _state[PlayerStateByte.Stall] = byState;

    /// <summary>
    /// CGObjPC::IsFMarketOwner: the player has a stall, state byte 6 is FMARKET_STATE_OWNER and
    /// the stall is his.
    /// </summary>
    public bool IsFMarketOwner => Stall is { } market && StallState == FMarketError.StateOwner && market.Owner == this;

    /// <summary>CGObjPC::CanEnterFMarket: the stall's answer for the visitor; 3 when the player owns none.</summary>
    public ushort CanEnterFMarket(PlayerCharacter visitor)
    {
        if (Stall is { } market && IsFMarketOwner)
            return market.CanEnter(visitor);
        return 3;
    }

    /// <summary>
    /// CGObjPC::SetFMarket: the stall; an owner gets state 4 and the penalty drop protection, a
    /// visitor state 2; without a stall the owner loses the protection and the state becomes 0.
    /// </summary>
    public void SetFMarket(FleaMarket? market, bool bOwner)
    {
        Stall = market;
        if (market != null)
        {
            if (bOwner)
            {
                _state[PlayerStateByte.Stall] = FMarketError.StateOwner;
                Inventory.ProtectItemsFromPenaltyDrop(1);
            }
            else
            {
                _state[PlayerStateByte.Stall] = FMarketError.StateVisitor;
            }
        }
        else
        {
            if (bOwner)
                Inventory.ProtectItemsFromPenaltyDrop(0);
            _state[PlayerStateByte.Stall] = FMarketError.StateNone;
        }
    }

    /// <summary>The world context controller's slot 7 (<see cref="IsFreeForJobModeDefault"/> in the normal worlds).</summary>
    public bool IsFreeForJobMode() => Controller.IsFreeForJobMode(this);

    /// <summary>
    /// CGObjPC::IsFreeForJobMode (GObjPC_2.cpp:2119), the world controller's slot 7 of the normal
    /// worlds: no stall, alive, state byte 6 clear and state byte 7 neither 1 nor 3.
    /// </summary>
    public bool IsFreeForJobModeDefault()
    {
        if (Stall == null && LifeState == 1)
        {
            if (_state[PlayerStateByte.Stall] == 0 && _state[PlayerStateByte.State07] != 1 && _state[PlayerStateByte.State07] != 3)
                return true;
        }
        return false;
    }

    /// <summary>
    /// CGObjPC::IsTradeCloseError: the results that end the trade of the player.
    /// </summary>
    public static bool IsTradeCloseError(ushort wError) =>
        wError is 2 or 3 or 5 or 0x181B or 0x1825 or 0x181F or 0x1820 or 0x1823 or 0x1841 or 0x1811 or 0x181C;

    /// <summary>
    /// CGObjPC::OffsetGold (vf91, 0x4E4B60; ChangeGold, slot 91): the gold of the record (a
    /// negative value counts as 0) changes by <paramref name="nAmount"/>, at least 0 (group 3);
    /// <paramref name="nArg3"/> 1 sends 0x304E kind 1 with <paramref name="nArg4"/>. A reason (low
    /// byte) with more than 100000 either way, or the reasons 0x13 .. 0x15, writes the _LogItem row
    /// 0x50. False for an amount of 0.
    /// </summary>
    public bool OffsetGold(LogBuilder? log, long nAmount, int nReason, int nArg3, int nArg4)
    {
        if (nAmount == 0)
            return false;
        long nGold = Record.RemainGold;
        if (nGold < 0)
            nGold = 0;
        nGold += nAmount;
        if (nGold < 0)
            nGold = 0;
        Record.RemainGold = nGold;
        if (nArg3 == 1)
            SendStatUpdate(1, unchecked((uint)nArg4));
        byte byReason = unchecked((byte)nReason);
        if (byReason != 0)
        {
            if (unchecked((ulong)(nAmount + 100000)) > 200000 || byReason is 0x13 or 0x14 or 0x15)
                log?.LogItem(this, null, 0x50, 0xFE, 0xFE, byReason, nAmount, null, null, 0);
        }
        return true;
    }

    /// <summary>
    /// CGObjPC::SendStatUpdate (sub_4E3FB0): 0x304E with the kind and 1 the gold and the low byte
    /// of the value, 2 the skill points and the low byte, 3 the stat points, 4 the hwan count and
    /// the value, 16 the value; another kind is asserted (the kind byte alone is sent).
    /// </summary>
    public void SendStatUpdate(byte byKind, uint dwValue)
    {
        if (AllocClientMsg(TradeOpcodes.StatUpdate) is not { } msg)
            return;
        msg.WriteByte(byKind);
        switch (byKind)
        {
            case 1:
                msg.WriteUInt64(unchecked((ulong)Record.RemainGold)).WriteByte(unchecked((byte)dwValue));
                break;
            case 2:
                msg.WriteInt32(Record.RemainSkillPoint).WriteByte(unchecked((byte)dwValue));
                break;
            case 3:
                msg.WriteUInt16(unchecked((ushort)Record.RemainStatPoint));
                break;
            case 4:
                msg.WriteByte(Record.RemainHwanCount).WriteUInt32(dwValue);
                break;
            case 16:
                msg.WriteUInt32(dwValue);
                break;
            default:
                Diagnostics.AssertFail("CGObjPC::SendStatUpdate: kind " + byKind);
                break;
        }
        SendClientMsg(msg);
    }
}
