using JmxVsro.BSNet;
using JmxVsro.GameServer.Objects.Cos;
using JmxVsro.GameServer.Objects.TimedJobs;
using JmxVsro.GameServer.TradeJobs;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Objects;

/// <summary>The job types of the trijob record (PC_TRIJOB_BLOCK, CInstanceCharTrijob::JobType).</summary>
public static class TrijobType
{
    /// <summary>No job.</summary>
    public const byte None = 0;
    /// <summary>The trader.</summary>
    public const byte Trader = 1;
    /// <summary>The thief ("Robber" in the logs).</summary>
    public const byte Thief = 2;
    /// <summary>The hunter.</summary>
    public const byte Hunter = 3;
}

// The trade / thief / hunter jobs of a player (TrijobMgr.cpp: PC_TRIJOB_BLOCK, the trade scale
// and the raiders of a caravan; GObjPC.cpp: SetJobState, InitStates' job part, OffsetTrijobExp;
// GObjPC_StorageManipulator.cpp: SendTraderState, UpdateTraderState; GObjPC_MsgHandler.cpp:
// RenewTradeTimedJob).
public sealed partial class PlayerCharacter
{
    /// <summary>The trijob experience of the player (0x30E6 {type, level, experience}).</summary>
    public const ushort MsgTrijobExp = 0x30E6;
    /// <summary>MSG_TRADER_STATE: the trade scale level of a trader's goods (0x30E8 {value}).</summary>
    public const ushort MsgTraderState = 0x30E8;
    /// <summary>The highest trijob level a gain levels up from (PC_TRIJOB_BLOCK::AddExp).</summary>
    public const int TrijobMaxLevel = 7;
    /// <summary>The CLAMP of PC_TRIJOB_BLOCK::AddContribution.</summary>
    public const long TrijobContributionMax = 2000000000;

    private const string TrijobFile = @"D:\WORK2005\Source\SilkroadOnline\Server\SR_GameServer\TrijobMgr.cpp";

    // The C runtime's rand() (0 .. 0x7FFF) and rand() / 32767 stored as a float (RandUnit).
    private static int Rand() => Random.Shared.Next(0x8000);
    private static float RandUnit() => (float)(Rand() / 32767.0);

    /// <summary>
    /// PC_TRIJOB_BLOCK::Init (sub_60D9D0): the owner's trijob and safe trade records (a block that has
    /// records already asserts). True.
    /// </summary>
    public bool InitTrijob(InstanceCharTrijob trijob, InstanceCharTrijobSafeTrade? safeTrade)
    {
        if (Trijob != null)
            Diagnostics.AssertFail("PC_TRIJOB_BLOCK::Init: a trijob record");
        if (SafeTrade != null)
            Diagnostics.AssertFail("PC_TRIJOB_BLOCK::Init: a safe trade record");
        Trijob = trijob;
        SafeTrade = safeTrade;
        return true;
    }

    // The trijob record (asserted without one, as the block's methods do).
    private InstanceCharTrijob TrijobRecord(string function)
    {
        if (Trijob == null)
        {
            Diagnostics.AssertFail(function + ": no trijob");
            Trijob = new InstanceCharTrijob();
        }
        return Trijob;
    }

    /// <summary>PC_TRIJOB_BLOCK::GetJobType (sub_60E040): the job type of the record (asserted without one).</summary>
    public byte TrijobJobType => TrijobRecord("PC_TRIJOB_BLOCK::GetJobType").JobType;

    /// <summary>PC_TRIJOB_BLOCK::GetJobTypeName (sub_60DA10): "None", "Trader", "Robber", "Hunter" or "UNKNOWN".</summary>
    public string GetTrijobTypeName() => TrijobRecord("PC_TRIJOB_BLOCK::GetJobTypeName").JobType switch
    {
        TrijobType.None => "None",
        TrijobType.Trader => "Trader",
        TrijobType.Thief => "Robber",
        TrijobType.Hunter => "Hunter",
        _ => "UNKNOWN",
    };

    /// <summary>
    /// PC_TRIJOB_BLOCK::SetJob (sub_60DAC0): the job type, level and experience of a player without a
    /// job (a job or a type above 3 asserts).
    /// </summary>
    public void SetTrijob(byte byType, byte byLevel, int nExp)
    {
        InstanceCharTrijob record = TrijobRecord("PC_TRIJOB_BLOCK::SetJob");
        if (record.JobType != 0)
            Diagnostics.AssertFail("PC_TRIJOB_BLOCK::SetJob: a job");
        if (byType > 3)
            Diagnostics.AssertFail("PC_TRIJOB_BLOCK::SetJob: type " + byType);
        record.JobType = byType;
        record.Level = byLevel;
        record.Exp = nExp;
    }

    /// <summary>PC_TRIJOB_BLOCK::SetTraderJob (sub_60DA90): <see cref="SetTrijob"/> (a type other than 1 asserts) and the safe trade record.</summary>
    public void SetTraderJob(byte byType, byte byLevel, int nExp, InstanceCharTrijobSafeTrade safeTrade)
    {
        SetTrijob(byType, byLevel, nExp);
        if (byType != TrijobType.Trader)
            Diagnostics.AssertFail("PC_TRIJOB_BLOCK::SetTraderJob: type " + byType);
        SafeTrade = safeTrade;
    }

    /// <summary>
    /// PC_TRIJOB_BLOCK::ResetJob (sub_60DB70): the char log 94 "NickName: %s, JobType: %s, Lvl: %d,
    /// Exp: %d, Contribution: %d", then the record goes back to no job (level 1, the experience,
    /// contribution and reward 0) and the safe trade record goes back to its table (logged without one).
    /// </summary>
    public void ResetTrijob(Game game)
    {
        InstanceCharTrijob record = TrijobRecord("PC_TRIJOB_BLOCK::ResetJob");
        string desc = $"NickName: {NickName}, JobType: {GetTrijobTypeName()}, Lvl: {record.Level}, Exp: {record.Exp}, Contribution: {record.Contribution}";
        game.Services.Log.LogChar(desc, this, 94, 0, 0);
        record.JobType = 0;
        record.Level = 1;
        record.Exp = 0;
        record.Contribution = 0;
        record.Reward = 0;
        if (SafeTrade is { } safeTrade)
            FreeTrijobRecord(safeTrade, "Cant't find OwnerTable to delete(SafeTrade is not NULL)!");
        SafeTrade = null;
    }

    // FreeTrijobRecord (TrijobMgr.cpp): the record back to the table that made it; logged when it has none.
    private static void FreeTrijobRecord(BSLib.DB.DBRecord record, string text)
    {
        if (record.Owner is { } table)
            table.FreeRecord(record);
        else
            Diagnostics.Log(LogFlags.Fatal, text);
    }

    /// <summary>PC_TRIJOB_BLOCK::ClearReward (sub_60E200): the reward goes to 0 (update group 4).</summary>
    public void ClearTrijobReward() => TrijobRecord("PC_TRIJOB_BLOCK::ClearReward").Reward = 0;

    /// <summary>
    /// PC_TRIJOB_BLOCK::AddContribution (sub_60E0A0): the contribution moves by the offset (0 at the
    /// least; above 2000000000 it is logged as a CLAMP and kept at the maximum). Nothing without a record.
    /// </summary>
    public void AddTrijobContribution(int nOffset)
    {
        if (Trijob is not { } record)
            return;
        long nSum = (long)record.Contribution + nOffset;
        if (nSum <= 0)
        {
            record.Contribution = 0;
            return;
        }
        if (nSum > TrijobContributionMax)
        {
            Diagnostics.Log(LogFlags.FatalToFile,
                $"CLAMP() ==> min({(double)nSum:F3}) exceeded max({(double)TrijobContributionMax:F3}) value), File: {TrijobFile}, Line: 306");
            nSum = TrijobContributionMax;
        }
        record.Contribution = (int)nSum;
    }

    /// <summary>
    /// PC_TRIJOB_BLOCK::AddExp (sub_60DD90): the job experience of the level's row (JobExp_Trader /
    /// _Robber / _Hunter of level - 1; no job or another type asserts). A thief or hunter adds the
    /// amount to the contribution too. A gain below level 7 that reaches the level's experience is a
    /// level up (the rest stays; char log 90 {type, old | new level &lt;&lt; 16}); otherwise the
    /// experience moves (a loss stops at 0; nothing for a loss at 0: false) and a changed percentage
    /// logs 91 {type, old | new percent &lt;&lt; 16}. True otherwise.
    /// </summary>
    /// <remarks>The original reads the row of a level out of range through a null pointer; the port takes 0.</remarks>
    public bool AddTrijobExp(Game game, int nAmount)
    {
        InstanceCharTrijob record = TrijobRecord("PC_TRIJOB_BLOCK::AddExp");
        if (record.JobType == 0)
            Diagnostics.AssertFail("PC_TRIJOB_BLOCK::AddExp: no job");
        RefLevel? row = record.Level >= 1 ? game.Services.RefData.GetLevelData(record.Level) : null;
        uint dwJobExp = 0;
        switch (record.JobType)
        {
            case TrijobType.Trader:
                dwJobExp = unchecked((uint)(row?.JobExp_Trader ?? 0));
                break;
            case TrijobType.Thief:
                dwJobExp = unchecked((uint)(row?.JobExp_Robber ?? 0));
                break;
            case TrijobType.Hunter:
                dwJobExp = unchecked((uint)(row?.JobExp_Hunter ?? 0));
                break;
            default:
                Diagnostics.AssertFail("PC_TRIJOB_BLOCK::AddExp: type " + record.JobType);
                break;
        }
        int nExp = record.Exp;
        ushort wLevel = record.Level;
        if (record.JobType != TrijobType.Trader)
            AddTrijobContribution(nAmount);
        int nNewExp;
        if (nAmount > 0)
        {
            if (wLevel < TrijobMaxLevel)
            {
                int nSum = unchecked(nExp + nAmount);
                if (nSum >= 0 && unchecked((uint)nSum) >= dwJobExp)
                {
                    record.Level = (byte)(wLevel + 1);
                    record.Exp = unchecked((int)(nExp - dwJobExp + nAmount));
                    game.Services.Log.LogChar(null, this, 90, record.JobType, (uint)(wLevel | (ushort)(wLevel + 1) << 16));
                    return true;
                }
            }
            nNewExp = unchecked(nExp + nAmount);
        }
        else
        {
            if (nExp == 0)
                return false;
            nNewExp = nExp + nAmount <= 0 ? 0 : nExp + nAmount;
        }
        record.Exp = nNewExp;
        float fJobExp = dwJobExp;
        int nOldPercent = (int)(100 * nExp / (double)fJobExp);
        int nNewPercent = (int)(100 * nNewExp / (double)fJobExp);
        if (nOldPercent == nNewPercent)
            return true;
        game.Services.Log.LogChar(null, this, 91, record.JobType, (uint)((ushort)nOldPercent | (ushort)nNewPercent << 16));
        return true;
    }

    /// <summary>
    /// CGObjPC::OffsetTrijobExp (sub_4E2830): the trijob experience moves by the amount; a gain is
    /// scaled by the drop rate (nothing while it is 0). A changed value goes to the client (0x30E6
    /// {type, level, experience}); the trijob part is saved (0x400).
    /// </summary>
    public void OffsetTrijobExp(Game game, int nAmount)
    {
        if (nAmount == 0)
            return;
        if (nAmount > 0)
        {
            float fRate = DropRate;
            if (fRate == 0.0f)
                return;
            nAmount = (int)(fRate * nAmount);
        }
        if (AddTrijobExp(game, nAmount) && AllocClientMsg(MsgTrijobExp) is { } msg)
        {
            InstanceCharTrijob record = Trijob!;
            msg.WriteByte(record.JobType).WriteByte(record.Level).WriteUInt32(unchecked((uint)record.Exp));
            SendClientMsg(msg);
        }
        game.BackupPlayer(this, SaveParts.Trijob);
    }

    /// <summary>
    /// PC_TRIJOB_BLOCK::ClearSafeTradeAbleCount (sub_60E400): a trader's able count goes to 0 (a
    /// trader without the safe trade record asserts).
    /// </summary>
    public void ClearSafeTradeAbleCount()
    {
        if (TrijobRecord("PC_TRIJOB_BLOCK::ClearSafeTradeAbleCount").JobType != TrijobType.Trader)
            return;
        if (SafeTrade == null)
        {
            Diagnostics.AssertFail("PC_TRIJOB_BLOCK::ClearSafeTradeAbleCount: no safe trade");
            return;
        }
        SafeTrade.AbleCount = 0;
    }

    /// <summary>
    /// PC_TRIJOB_BLOCK::UpdateSafeTradeAbleCount (sub_60E450): a trader's able count grows by one up
    /// to TRADE_SAFETY_NUM (set to the number when it is not below it). 0 for the other jobs and
    /// without the config; 1 otherwise.
    /// </summary>
    public int UpdateSafeTradeAbleCount(ReferenceData refData)
    {
        if (TrijobRecord("PC_TRIJOB_BLOCK::UpdateSafeTradeAbleCount").JobType != TrijobType.Trader)
            return 0;
        if (SafeTrade == null)
        {
            Diagnostics.AssertFail("PC_TRIJOB_BLOCK::UpdateSafeTradeAbleCount: no safe trade");
            return 0;
        }
        if (!refData.TryGetConfigInt("TRADE_SAFETY_NUM", out int nNum))
            return 0;
        int nAbleCount = SafeTrade.AbleCount;
        SafeTrade.AbleCount = nNum > nAbleCount ? nAbleCount + 1 : nNum;
        return 1;
    }

    /// <summary>
    /// PC_TRIJOB_BLOCK::CheckSafeTrade (sub_60E890): 0x482D while the cart has an item of TypeID
    /// 0x146C, the goods are not at trade scale level 1, TRADE_SAFETY_OPTION / _NUM is missing or the
    /// option is neither 0 nor 2. Option 0: 0x41 when the able count reached the number; else a safe
    /// trade not running yet counts (<see cref="UpdateSafeTradeAbleCount"/>); 1. Option 2: 1.
    /// </summary>
    public ushort CheckSafeTrade(Game game)
    {
        if (CosMgr.CartHas188 || GetTradeScaleLevel(game) != 1)
            return 0x482D;
        ReferenceData refData = game.Services.RefData;
        if (!refData.TryGetConfigInt("TRADE_SAFETY_OPTION", out int nOption))
            return 0x482D;
        if (!refData.TryGetConfigInt("TRADE_SAFETY_NUM", out int nNum))
            return 0x482D;
        switch (nOption)
        {
            case 0:
                if (nNum <= GetSafeTradeAbleCount())
                    return 0x41;
                if (GetSafeTradeStatus() == 0)
                    UpdateSafeTradeAbleCount(refData);
                return 1;
            case 2:
                return 1;
            default:
                return 0x482D;
        }
    }

    /// <summary>
    /// PC_TRIJOB_BLOCK::OnTalkEnd (sub_60E800; TerminateMenuReq): a trader ending the talk with a town
    /// NPC of interaction 12 starts the safe trade when <see cref="CheckSafeTrade"/> gives 1 (status
    /// 1, state 0x50), ends it otherwise (status 0, state 0x41 for 0x41, else 0x40); then the trijob
    /// part is saved (0x400). A null NPC asserts.
    /// </summary>
    public void OnTrijobTalkEnd(Game game, GameObject? npc)
    {
        if (npc == null)
        {
            Diagnostics.AssertFail("PC_TRIJOB_BLOCK::OnTalkEnd: no NPC");
            return;
        }
        if ((Trijob?.JobType ?? 0) != TrijobType.Trader || npc is not Npc.NpcNpcObject town || !town.HasInteraction(Npc.NpcInteraction.SpecialTrade))
            return;
        ushort wResult = CheckSafeTrade(game);
        ReferenceData refData = game.Services.RefData;
        if (wResult == 1)
        {
            SetSafeTradeStatus(1);
            SendTrijobState(0x50, refData);
        }
        else if (wResult == 0x41)
        {
            SetSafeTradeStatus(0);
            SendTrijobState(0x41, refData);
        }
        else
        {
            SetSafeTradeStatus(0);
            SendTrijobState(0x40, refData);
        }
        game.BackupPlayer(this, SaveParts.Trijob);
    }

    // -- the job state -----------------------------------------------------------------------------

    /// <summary>
    /// CGObjChar::SetJobState (sub_4E0B20): the job state byte (4: no job suit; 1 trader, 2 thief, 3
    /// hunter); a change also goes to the COS (SendOwnerState kind 1).
    /// </summary>
    public void SetJobState(byte byValue)
    {
        if (byValue == JobState)
            return;
        _state[PlayerStateByte.Job] = byValue;
        CosMgr.SendOwnerState(1);
    }

    /// <summary>
    /// The job part of CGObjPC::InitStates (sub_4E1120): the job state starts at 4 and follows the job
    /// suit of slot 8 (trader suit 1, suit type 2 2, else 3).
    /// </summary>
    public void InitJobState()
    {
        SetJobState(4);
        if (Inventory.HasOwner && Inventory.Size > 8 && Inventory[8] is { IsJobSuit: true } suit)
        {
            if (suit.IsTraderSuit)
                SetJobState(1);
            else if (suit.IsJobSuitType2)
                SetJobState(2);
            else
                SetJobState(3);
        }
    }

    // -- the trader --------------------------------------------------------------------------------

    /// <summary>
    /// SendTraderState (sub_523810): 0x30E8 {value} to the player, then the COS of the player get the
    /// owner state of kind 4 (SendOwnerState).
    /// </summary>
    public void SendTraderState(byte byValue)
    {
        if (AllocClientMsg(MsgTraderState) is { } msg)
        {
            msg.WriteByte(byValue);
            SendClientMsg(msg);
        }
        CosMgr.SendOwnerState(4);
    }

    /// <summary>
    /// The safe trade ends (PC_TRIJOB_BLOCK::SetSafeTradeStatus(0), then SendTrijobState(0x40)): a
    /// specialty good of type 2 picked up (StorageOp_PickItem).
    /// </summary>
    public void EndSafeTrade(ReferenceData refData)
    {
        SetSafeTradeStatus(0);
        SendTrijobState(0x40, refData);
    }

    /// <summary>CGObjChar::Sub5237A0 (the storage operations): <see cref="GetTradeScaleLevel"/> for a mode, else 0.</summary>
    public byte GetTraderStateValue(Game game, bool bMode) => bMode ? GetTradeScaleLevel(game) : (byte)0;

    /// <summary>
    /// CGObjPC::UpdateTraderState (sub_5237B0): with a mode, the trade scale level of the goods; when
    /// it differs from <paramref name="byFlag"/> (the level before the change) it goes to the player
    /// (<see cref="SendTraderState"/>) and a level other than 1 ends the safe trade (status 0, state
    /// 0x40).
    /// </summary>
    public void UpdateTraderState(Game game, bool bMode, byte byFlag)
    {
        if (!bMode)
            return;
        byte byValue = GetTraderStateValue(game, bMode);
        if (byFlag == byValue)
            return;
        SendTraderState(byValue);
        if (byValue != 1)
        {
            SetSafeTradeStatus(0);
            SendTrijobState(0x40, game.Services.RefData);
        }
    }

    /// <summary>
    /// RenewTradeTimedJob (GObjPC_MsgHandler.cpp:967): a player with the special trade timed job of
    /// job ID 0 loses it (<see cref="TimedJobManager.RemoveTradeJob"/>) and gets the one of job ID 1
    /// (asserted when it cannot be registered).
    /// </summary>
    public void RenewTradeTimedJob(Game game)
    {
        if (!TimedJobMgr.HasJobWithID(TimedJobCategory.SpecialTrade, 0))
            return;
        TimedJobMgr.RemoveTradeJob(game);
        if (!TimedJobMgr.AddJob(game, TimedJobCategory.SpecialTrade, 1, 0, 0, 0, 0, 0, 0, 0, 0))
            Diagnostics.AssertFail("RenewTradeTimedJob: the job");
    }

    // -- the trade scale ---------------------------------------------------------------------------

    /// <summary>
    /// CGObjPC::GetTradeContinentSide (sub_60BDD0): 0 for the continents CHINA, West_China,
    /// Oasis_Kingdom and Roc, 1 for Eu, Am, Ca, DELTA, SD and KingsValley (case insensitive); any
    /// other asserts and gives 2.
    /// </summary>
    public int GetTradeContinentSide()
    {
        string name = Region?.Ref?.ContinentName ?? string.Empty;
        static bool Is(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        if (Is(name, "CHINA") || Is(name, "West_China") || Is(name, "Oasis_Kingdom") || Is(name, "Roc"))
            return 0;
        if (Is(name, "Eu") || Is(name, "Am") || Is(name, "Ca") || Is(name, "DELTA") || Is(name, "SD") || Is(name, "KingsValley"))
            return 1;
        Diagnostics.AssertFail("CGObjPC::GetTradeContinentSide: " + name);
        return 2;
    }

    /// <summary>
    /// CGObjPC::GetTradeGoodsScale (sub_60C1F0): the scale of the goods of the cart (the player's when
    /// none is given): 0 without a cart, for a COS that is no cart or an empty one. The count of the
    /// specialty goods x 348 / the level value of the highest level (20 .. 140), divided by 40 / the
    /// size factor of the cart's rarity (its Speed2 without one); a scale strictly between 0 and 1 is 1.
    /// </summary>
    public int GetTradeGoodsScale(Game game, CosObject? cos = null)
    {
        cos ??= CosMgr.Cart;
        if (cos == null || !cos.IsCart || cos.GetInventoryValue() == 0)
            return 0;
        int nLevel = GetMaxLevel();
        if (nLevel < 20)
            nLevel = 20;
        else if (nLevel >= 140)
            nLevel = 140;
        int nFactor = GetCartSizeFactor(cos);
        int nLevelValue = game.Formulae.GetLevelValue(nLevel);
        uint dwCount = unchecked((uint)cos.CountSpecialtyGoods());
        double dScale = dwCount * 348.0 / nLevelValue;
        dScale /= 40.0 / nFactor;
        if (dScale <= 0.0 || dScale >= 1.0)
            return (int)dScale;
        return 1;
    }

    // The size factor of a cart (CGObjCOS::GetRarityFactor of its rarity, its Speed2 without one).
    private static int GetCartSizeFactor(CosObject cos)
    {
        RefObjCommon? refObj = cos.Ref;
        ushort wFactor = CosObject.GetRarityFactor(refObj?.Rarity ?? 0);
        if (wFactor == 0)
            wFactor = refObj?.Speed2 ?? 0;
        return wFactor;
    }

    /// <summary>
    /// CGObjPC::GetTradeMonsterCount (sub_60C160): the raiders of the cart's goods: 0 without goods;
    /// with an item of TypeID 0x146C in the cart (scale x 1.55 - 1) / TRADE_MON_FACTOR + 1; above
    /// TRADESCALE1_AMOUNT_MAX (scale - 1) / the factor + 1 (unsigned); else 1.
    /// </summary>
    public int GetTradeMonsterCount(Game game)
    {
        CosObject? cart = CosMgr.Cart;
        int nScale = GetTradeGoodsScale(game, cart);
        if (nScale == 0)
            return nScale;
        TradeScale scale = game.TradeScale;
        if (cart!.HasItem188())
            return (int)((nScale * (double)1.55f - 1.0) / scale.MonFactor + 1.0);
        if (unchecked((uint)nScale) > unchecked((uint)scale.AmountMax(1)))
            return (int)((unchecked((uint)nScale) - 1) / scale.MonFactor + 1);
        return 1;
    }

    /// <summary>
    /// CGObjPC::GetCartValueLimit (sub_60C360): 0 without a cart; else the level value of the highest
    /// level (10 x GoldMin x 0.125, truncated) x (TRADESCALE3_AMOUNT_MAX / 348) x 348 (unsigned) x 40 /
    /// the cart's size factor.
    /// </summary>
    public long GetCartValueLimit(Game game)
    {
        CosObject? cos = CosMgr.Cart;
        if (cos == null || !cos.IsCart)
            return 0;
        int nFactor = GetCartSizeFactor(cos);
        int nLevelValue = game.Services.RefData.MagicOpt.GetDropGoldMin(GetMaxLevel());
        int nBase = (int)(10 * nLevelValue * 0.125);
        uint dwScaled = unchecked((uint)nBase * (unchecked((uint)game.TradeScale.AmountMax(3)) / 348) * 348);
        return (long)(dwScaled * (40.0 / nFactor));
    }

    /// <summary>
    /// CGObjPC::GetTradeScaleLevel (sub_60C330): the step of the goods scale among the trade scale
    /// limits (0, TRADESCALE1 .. 4, compared unsigned): 0 .. 4, 5 above TRADESCALE4_AMOUNT_MAX.
    /// </summary>
    public byte GetTradeScaleLevel(Game game)
    {
        uint dwScale = unchecked((uint)GetTradeGoodsScale(game));
        TradeScale scale = game.TradeScale;
        byte byLevel = 0;
        while (dwScale > unchecked((uint)scale.AmountMax(byLevel)))
        {
            if (++byLevel >= 5)
                return 5;
        }
        return byLevel;
    }

    /// <summary>
    /// CGObjPC::RollTradeLevel (sub_60C4B0): the level of a raider: the count (at least 1, doubled
    /// for rand() % 100 below 2), the higher of the level and the highest mastery level - 4 (16 at
    /// least), plus up to 4 at random, plus the count - 1.
    /// </summary>
    public int RollTradeLevel(int nCount)
    {
        if (nCount <= 0)
            nCount = 1;
        if (Rand() % 100 < 2)
            nCount *= 2;
        byte byLevel = Level;
        byte byMastery = Skills.GetMaxMasteryLevel();
        byte byMax = byLevel < byMastery ? byMastery : Level;
        int nLevel = byMax - 4;
        if (nLevel < 16)
            nLevel = 16;
        return nLevel - (int)(RandUnit() * -4.0) + nCount - 1;
    }

    /// <summary>
    /// CGObjPC::SpawnTradeRaiders (sub_60BF30; Caravan::Update): the raiders of the cart:
    /// <see cref="TradeScale.RollCount"/> of the monster count (0: nothing, 0); each a thief monster
    /// (job state 1) or a hunter monster of the continent side and the rolled level (the scale level),
    /// at the cart's place within 150 at a random angle, with the tactics 2001 (a trader) / 2011 plus
    /// 3 (rand() % 2 == 0) or rand() % 4, the flag byte 1 for rand() % 100 below 2. 1.
    /// </summary>
    public int SpawnTradeRaiders(Game game, CosObject cos)
    {
        byte byScale = GetTradeScaleLevel(game);
        int nCount = TradeScale.RollCount(GetTradeMonsterCount(game));
        if (nCount == 0)
            return nCount;
        NavMesh.NavPlace place = cos.Place;
        int nTactics = Rand() % 2 == 0 ? 3 : Rand() % 4;
        byte byFlags = 0;
        int nBase = JobState != 1 ? 2011 : 2001;
        ReferenceData refData = game.Services.RefData;
        RefTactics? tactics = refData.Tactics.GetValueOrDefault(unchecked((uint)(nTactics + nBase)));
        for (int i = nCount; i > 0; --i)
        {
            int nLevel = RollTradeLevel(byScale);
            int nSide = GetTradeContinentSide();
            RefObjCommon? monster = PickBandMonster(JobState == 1 ? refData.ThiefMonsters : refData.HunterMonsters, nSide, nLevel);
            if (monster is not RefObjChar refChar)
                continue;
            float fAngle = (float)(RandUnit() * (2.0 * Math.PI) + 0.0);
            byFlags = (byte)((byFlags & 0xF0) | (Rand() % 100 < 2 ? 1 : 0));
            game.SpawnMonster(place, WorldID, LayerID, refChar, null, tactics, fAngle, 150.0f, byFlags, out _, true);
        }
        return 1;
    }

    /// <summary>
    /// RefData_PickBandMonster (CReferenceData::PickThiefMonster sub_6BC4B0 / PickHunterMonster
    /// sub_6BC760): a random monster of the kind (below 3) at the band of the level (level - 1, 139
    /// at most), going down to the first band that has one; null without.
    /// </summary>
    public static RefObjCommon? PickBandMonster(IReadOnlyList<IReadOnlyList<IReadOnlyList<RefObjCommon>>> bands, int nKind, int nLevel)
    {
        if (nKind is < 0 or >= 3 || nLevel < 1 || nKind >= bands.Count)
            return null;
        IReadOnlyList<IReadOnlyList<RefObjCommon>> kind = bands[nKind];
        int nBand = nLevel - 1;
        if (nBand >= 139)
            nBand = 139;
        if (nBand >= kind.Count)
            return null;
        while (kind[nBand].Count == 0)
        {
            if (--nBand < 0)
                return null;
        }
        IReadOnlyList<RefObjCommon> monsters = kind[nBand];
        return monsters[Rand() % monsters.Count];
    }
}
