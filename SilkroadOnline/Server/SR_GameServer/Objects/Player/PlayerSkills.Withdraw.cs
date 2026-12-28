using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Items.Enchant;
using JmxVsro.GameServer.Skills;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Objects.Player;

// The withdrawal of skills and masteries with the restoration items (CGCharSkillBlock,
// ZoeZoeRnd.cpp: CheckSkillWithdraw, CheckMasteryWithdraw, WithdrawSkill, WithdrawMastery,
// DeleteItems).
public sealed partial class PlayerSkills
{
    /// <summary>The results of the withdrawals (0xB202 / 0xB203 {2, result} unless posted).</summary>
    public static class WithdrawResult
    {
        /// <summary>0x7800 (SKILL_RESULT_POSTED): the job is posted; the answer comes from it.</summary>
        public const ushort Posted = 0x7800;
        /// <summary>0x7801: no item code name, an unknown skill or mastery.</summary>
        public const ushort Invalid = 0x7801;
        /// <summary>0x7802: the level asked is not below the current one.</summary>
        public const ushort Level = 0x7802;
        /// <summary>0x7803: nothing to withdraw, a missing level, a failed post or item delete.</summary>
        public const ushort Failed = 0x7803;
        /// <summary>0x7804: too little gold.</summary>
        public const ushort Gold = 0x7804;
        /// <summary>0x7805: too few restoration items.</summary>
        public const ushort Items = 0x7805;
        /// <summary>0x7806: a learned skill requires the skill or mastery level.</summary>
        public const ushort Required = 0x7806;
    }

    /// <summary>The flags of a withdrawal (the restore kind): bit 0 costs gold, bit 1 items, bit 2 gives back every SP.</summary>
    public const uint WithdrawFlagGold = 1, WithdrawFlagItems = 2, WithdrawFlagFullSP = 4;

    /// <summary>The gold reason of a withdrawal (OffsetGold reason 9).</summary>
    public const int GoldReasonWithdraw = 9;
    /// <summary>The log operations of the withdrawals (LogChar 0x1C a skill, 0x1D a mastery).</summary>
    public const byte LogOpWithdrawSkill = 0x1C, LogOpWithdrawMastery = 0x1D;
    /// <summary>The save parts of the withdrawals: 0x20 the masteries, 0x80 the skills and points.</summary>
    public const int BackupMasteries = 0x20, BackupSkills = 0x80;
    /// <summary>The first inventory slot after the equipment (the item search of DeleteItems).</summary>
    public const int FirstBagSlot = 13;
    /// <summary>The DelItem_EXT answer byte of the restoration items.</summary>
    public const byte DeleteItemAnswer = 3;

    // The required levels of a skill (ReqLearn_Skill1..3 / _SkillLevel1..3).
    private static void ReqSkills(RefSkill row, Span<int> anReq, Span<byte> abyLevel)
    {
        anReq[0] = row.ReqLearnSkill1;
        anReq[1] = row.ReqLearnSkill2;
        anReq[2] = row.ReqLearnSkill3;
        abyLevel[0] = row.ReqLearnSkillLevel1;
        abyLevel[1] = row.ReqLearnSkillLevel2;
        abyLevel[2] = row.ReqLearnSkillLevel3;
    }

    /// <summary>
    /// CGCharSkillBlock::CheckSkillWithdraw (sub_59F410): a skill the player may use (0x7801), a
    /// lower level (0x7802), with flag 1 a cost the gold covers (0x7803 / 0x7804), levels to
    /// withdraw (0x7803), the restoration items (DeleteItems in check mode), and no other learned
    /// skill that requires the group (at any level for level 0, above the level otherwise: 0x7806).
    /// </summary>
    public ushort CheckSkillWithdraw(Game game, PlayerCharacter owner, byte byLevel, string codeName, uint dwSkillID, uint dwFlags)
    {
        SkillData? skill = owner.FindUsableSkill(dwSkillID);
        if (skill == null)
            return WithdrawResult.Invalid;
        RefSkill row = skill.Ref;
        if (byLevel != 0 && row.BasicLevel <= byLevel)
            return WithdrawResult.Level;
        if ((dwFlags & WithdrawFlagGold) != 0)
        {
            long nCost = game.Formulae.SumSkillLevelCost(skill, byLevel, owner);
            if (nCost == 0)
                return WithdrawResult.Failed;
            if (owner.Record.RemainGold < nCost)
                return WithdrawResult.Gold;
        }
        int nCount = row.BasicLevel - byLevel;
        if (nCount <= 0)
            return WithdrawResult.Failed;
        ushort wResult = DeleteItems(game, owner, codeName, nCount, 1);
        if (wResult != WithdrawResult.Posted)
            return wResult;
        int nGroupID = row.GroupID;
        Span<int> anReq = stackalloc int[3];
        Span<byte> abyLevel = stackalloc byte[3];
        foreach (LearnedSkill other in _skills.Values)
        {
            if (ReferenceEquals(other.Ref, row))
                continue;
            ReqSkills(other.Ref, anReq, abyLevel);
            for (int i = 0; i < 3; ++i)
            {
                if (anReq[i] != 0 && anReq[i] == nGroupID && (byLevel == 0 || abyLevel[i] > byLevel))
                    return WithdrawResult.Required;
            }
        }
        return WithdrawResult.Posted;
    }

    /// <summary>
    /// CGCharSkillBlock::CheckMasteryWithdraw (sub_59F610): a usable mastery (0x7801), a lower
    /// level (0x7802), with flag 1 a cost the gold covers (0x7803 / 0x7804), with flag 2 levels to
    /// withdraw (0x7803) and the restoration items (check mode), and no learned skill that requires
    /// a mastery level above the new one (0x7806).
    /// </summary>
    public ushort CheckMasteryWithdraw(Game game, PlayerCharacter owner, string codeName, uint dwMasteryID, byte byLevel, uint dwFlags)
    {
        if (FindMastery(dwMasteryID) is not { } mastery)
            return WithdrawResult.Invalid;
        byte byCurLevel = mastery.Record.Level;
        if (byLevel != 0 && byCurLevel <= byLevel)
            return WithdrawResult.Level;
        if ((dwFlags & WithdrawFlagGold) != 0)
        {
            long nCost = game.Formulae.SumLevelCost(owner, byCurLevel, byLevel);
            if (nCost == 0)
                return WithdrawResult.Failed;
            if (owner.Record.RemainGold < nCost)
                return WithdrawResult.Gold;
        }
        if ((dwFlags & WithdrawFlagItems) != 0)
        {
            int nCount = byCurLevel - byLevel;
            if (nCount <= 0)
                return WithdrawResult.Failed;
            ushort wResult = DeleteItems(game, owner, codeName, nCount, 1);
            if (wResult != WithdrawResult.Posted)
                return wResult;
        }
        foreach (LearnedSkill learned in _skills.Values)
        {
            RefSkill row = learned.Ref;
            if (row.ReqCommonMastery1 != 0 && unchecked((uint)row.ReqCommonMastery1) == dwMasteryID && row.ReqCommonMasteryLevel1 > byLevel)
                return WithdrawResult.Required;
            if (row.ReqCommonMastery2 != 0 && unchecked((uint)row.ReqCommonMastery2) == dwMasteryID && row.ReqCommonMasteryLevel2 > byLevel)
                return WithdrawResult.Required;
        }
        return WithdrawResult.Posted;
    }

    /// <summary>
    /// CGCharSkillBlock::WithdrawSkill (sub_59F8B0): after the checks, the gold cost (flag 1), the
    /// item count (flag 2) and the SP given back (80 % without flag 4) must not be 0 (0x7803), and a
    /// level kept must be in the skill's chain (0x7803). The skill's actions end and it leaves the
    /// learned skills; the kept level gets a new record (enabled) and, as a passive, is engaged
    /// (event 3). Then the skill-manage job (operation 2, skill, kept level or 0) is posted (0x7803
    /// otherwise), the items are deleted (0x7803), the gold paid (reason 9), the SP given (0x304E
    /// flag 1), the player saved (0x80), the lists rebuilt and the withdrawal logged (0x1C {skill,
    /// level}). 0x7800 when posted.
    /// </summary>
    /// <remarks>
    /// As in the original, a failure after the skill changed (the post, the item delete) returns
    /// 0x7803 with the skill already changed. The original writes through a null learned skill when
    /// the usable skill is not learned (a riding player, an 'msch' transform); the port answers
    /// 0x7801 there, before any change. The actions of the skill end through
    /// <see cref="SkillEngine.EndActionsOfSkill"/>.
    /// </remarks>
    public ushort WithdrawSkill(Game game, PlayerCharacter owner, string codeName, uint dwSkillID, byte byLevel, uint dwFlags)
    {
        if (codeName.Length <= 1)
            return WithdrawResult.Invalid;
        ushort wResult = CheckSkillWithdraw(game, owner, byLevel, codeName, dwSkillID, dwFlags);
        if (wResult != WithdrawResult.Posted)
            return wResult;
        SkillData skill = owner.FindUsableSkill(dwSkillID)!;
        int nCost = 0;
        int nCount = 0;
        bool bGold = (dwFlags & WithdrawFlagGold) != 0;
        if (bGold)
        {
            nCost = game.Formulae.SumSkillLevelCost(skill, byLevel, owner);
            if (nCost == 0)
                return WithdrawResult.Failed;
        }
        bool bItems = (dwFlags & WithdrawFlagItems) != 0;
        if (bItems)
        {
            nCount = skill.Ref.BasicLevel - byLevel;
            if (nCount == 0)
                return WithdrawResult.Failed;
        }
        int nSkillPoints = Formulae.SumSkillLevelValue(skill, byLevel, ((dwFlags >> 2) & 1) != 0);
        if (nSkillPoints == 0)
            return WithdrawResult.Failed;
        SkillData? newSkill = null;
        if (byLevel != 0)
        {
            newSkill = skill.PrevLevel;
            if (newSkill == null)
                return WithdrawResult.Failed;
            while (newSkill.Ref.BasicLevel != byLevel)
            {
                newSkill = newSkill.PrevLevel;
                if (newSkill == null)
                    return WithdrawResult.Failed;
            }
        }

        if (FindLearned(dwSkillID) == null)
            return WithdrawResult.Invalid;
        game.SkillEngine.EndActionsOfSkill(owner, skill.ID, bKeepTargetHeld: true);
        RemoveLearned(dwSkillID);

        if (newSkill != null)
        {
            InstanceSkill record = new();
            record.InitData();
            record.CharID = unchecked((int)owner.Record.CharID);
            record.SkillID = newSkill.Ref.ID;
            record.Enable = 1;
            record.ClearAllDirty();
            AddLearned(record, newSkill.Ref);
            if (newSkill.Ref.BasicActivity == 0)
            {
                SkillEngine engine = game.SkillEngine;
                SkillTargetBlock targets = new() { SkillID = newSkill.ID, Flag = 0 };
                engine.HandleAction(3, owner, new SkillAction(targets, new SkillActionData(newSkill, engine.ActionIds)));
            }
        }

        if (!game.SkillEngine.PostSkillManage(owner, SkillManageJob.OpWithdrawSkill, skill.ID, newSkill?.ID ?? 0))
            return WithdrawResult.Failed;
        if (bItems && DeleteItems(game, owner, codeName, nCount, 0) != WithdrawResult.Posted)
            return WithdrawResult.Failed;
        if (bGold)
            owner.OffsetGold(game.Services.Log, -nCost, GoldReasonWithdraw, 1, 0);
        owner.OffsetSkillPoint(nSkillPoints, 1);
        game.BackupPlayer(owner, BackupSkills);
        RebuildLists(game.SkillLevels);
        game.Services.Log.LogChar(null, owner, LogOpWithdrawSkill, dwSkillID, byLevel);
        return WithdrawResult.Posted;
    }

    /// <summary>
    /// CGCharSkillBlock::WithdrawMastery (sub_59FD60): after the checks, the gold cost (flag 1) and
    /// the item count (flag 2) must not be 0, nor the SP given back (80 % without flag 4) unless
    /// level 1 goes to 0 (0x7803). The level changes, the experience rates follow, the masteries are
    /// saved (0x20); then the skill-manage job (operation 3, mastery, new level) is posted (0x7803
    /// otherwise), the items deleted (0x7803), the gold paid (reason 9), the SP given (0x304E flag
    /// 1), the player saved (0x80) and the withdrawal logged (0x1D {mastery, old level | new level
    /// &lt;&lt; 16}). 0x7800 when posted.
    /// </summary>
    /// <remarks>As in the original, a failed post or item delete returns 0x7803 with the level already changed.</remarks>
    public ushort WithdrawMastery(Game game, PlayerCharacter owner, uint dwFlags, string codeName, uint dwMasteryID, byte byLevel)
    {
        if (codeName.Length <= 1)
            return WithdrawResult.Invalid;
        ushort wResult = CheckMasteryWithdraw(game, owner, codeName, dwMasteryID, byLevel, dwFlags);
        if (wResult != WithdrawResult.Posted)
            return wResult;
        InstanceSkillMastery record = FindMastery(dwMasteryID)!.Record;
        int nCost = 0;
        int nCount = 0;
        bool bGold = (dwFlags & WithdrawFlagGold) != 0;
        if (bGold)
        {
            nCost = game.Formulae.SumLevelCost(owner, record.Level, byLevel);
            if (nCost == 0)
                return WithdrawResult.Failed;
        }
        bool bItems = (dwFlags & WithdrawFlagItems) != 0;
        if (bItems)
        {
            nCount = record.Level - byLevel;
            if (nCount == 0)
                return WithdrawResult.Failed;
        }
        int nSkillPoints = game.Formulae.SumLevelDataValue(record.Level, byLevel, ((dwFlags >> 2) & 1) != 0);
        if (nSkillPoints == 0 && (record.Level != 1 || byLevel != 0))
            return WithdrawResult.Failed;
        byte byOldLevel = record.Level;
        record.Level = byLevel;
        record.ClearAllDirty();
        owner.UpdateExpRates();
        game.BackupPlayer(owner, BackupMasteries);
        if (!game.SkillEngine.PostSkillManage(owner, SkillManageJob.OpWithdrawMastery, unchecked((uint)record.MasteryID), record.Level))
            return WithdrawResult.Failed;
        if (bItems && DeleteItems(game, owner, codeName, nCount, 0) != WithdrawResult.Posted)
            return WithdrawResult.Failed;
        if (bGold)
            owner.OffsetGold(game.Services.Log, -nCost, GoldReasonWithdraw, 1, 0);
        owner.OffsetSkillPoint(nSkillPoints, 1);
        game.BackupPlayer(owner, BackupSkills);
        game.Services.Log.LogChar(null, owner, LogOpWithdrawMastery, unchecked((uint)record.MasteryID),
                                  byOldLevel | ((uint)record.Level << 16));
        return WithdrawResult.Posted;
    }

    /// <summary>
    /// CGCharSkillBlock::DeleteItems (sub at ZoeZoeRnd.cpp:5100): fewer items of the code name in the
    /// inventory than <paramref name="nCount"/> give 0x7805; otherwise the stacks from slot 13 on are
    /// deleted (DelItem_EXT kind 0, answer byte 3, <paramref name="dwMode"/> 1 only checks) until the
    /// count is reached; a failed delete gives 0x7803. 0x7800 on success.
    /// </summary>
    public static ushort DeleteItems(Game game, PlayerCharacter owner, string codeName, int nCount, uint dwMode)
    {
        if (InquireSameInventoryItem(game, owner, codeName, 2, -1) < nCount)
            return WithdrawResult.Items;
        int nSlot = FirstBagSlot;
        while (nCount > 0)
        {
            int nFound = InquireSameInventoryItem(game, owner, codeName, 1, nSlot);
            nSlot = InquireSameInventoryItem(game, owner, codeName, 0, nSlot);
            int nDelete = nFound < nCount ? nFound : nCount;
            InventoryOps.DelItemExt(game, owner, InventoryOps.KindInventory, unchecked((byte)nSlot), nDelete,
                                    out ushort wDeleted, DeleteItemAnswer, dwMode);
            if (wDeleted != 1)
                return WithdrawResult.Failed;
            nCount = nFound < nCount ? nCount - nFound : 0;
        }
        return WithdrawResult.Posted;
    }

    /// <summary>
    /// CGObjPC::InquireSameItem (slot 137, 0x4ED680) for the inventory (kind 0, bInDB 1): the
    /// reference object of the code name must be an item (TypeID bit 1 clear, 3-x); from the first
    /// slot (-1: 0) mode 0 is the slot of the first item of it (0xFF none), 1 its count, 2 the count
    /// of all of them (items with an ID64). 0 otherwise.
    /// </summary>
    /// <remarks>
    /// Only the inventory kind the restoration items use; the COS and chest kinds come with their
    /// callers (the quest functions).
    /// </remarks>
    private static int InquireSameInventoryItem(Game game, PlayerCharacter owner, string codeName, int nMode, int nFirst)
    {
        if (game.Services.RefData.FindRefObjByCodeName(codeName) is not { } refObj)
            return 0;
        ushort wTypeID = refObj.TypeID;
        if ((wTypeID & 2) != 0 || (wTypeID & 0x1C) != 0x0C)
            return 0;
        ItemStorage storage = owner.Inventory;
        if (nFirst == -1)
            nFirst = 0;
        int nEnd = storage.Size;
        switch (nMode)
        {
            case 0:
            case 1:
            {
                InventoryItem? item = FindItemHasSameRefObj(storage, nFirst, nEnd, refObj, out byte bySlot);
                if (nMode == 0)
                    return bySlot;
                return item == null ? 0 : (item.IsExpendable ? item.Record.Data : 1);
            }
            case 2:
            {
                if (nFirst < 0 || nEnd > storage.Size || nFirst > nEnd)
                    return 0;
                int nTotal = 0;
                for (int i = nFirst; i < nEnd; ++i)
                {
                    if (storage[i] is { } item && item.ID64 != 0 && ReferenceEquals(item.Record.RefObj, refObj))
                        nTotal += item.IsExpendable ? item.Record.Data : 1;
                }
                return nTotal;
            }
            default:
                Util.Diagnostics.AssertFail("CGObjPC::InquireSameItem: mode " + nMode);
                return 0;
        }
    }

    // CGStorageOP::FindItemHasSameRefObj (bInDB 1): the first item of the reference object with an ID64 in [nFirst, nEnd).
    private static InventoryItem? FindItemHasSameRefObj(ItemStorage storage, int nFirst, int nEnd, RefObjCommon refObj, out byte bySlot)
    {
        bySlot = 0xFF;
        if (nFirst < 0 || nEnd > storage.Size || nFirst > nEnd)
            return null;
        for (int i = nFirst; i < nEnd; ++i)
        {
            if (storage[i] is not { } item || item.ID64 == 0)
                continue;
            if (ReferenceEquals(item.Record.RefObj, refObj))
            {
                bySlot = (byte)i;
                return item;
            }
        }
        return null;
    }
}
