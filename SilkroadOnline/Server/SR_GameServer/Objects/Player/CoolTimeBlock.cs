using JmxVsro.GameServer.Skills;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Objects.Player;

/// <summary>
/// A player's cool time block (PC_BLOCK_1F40, CGObjPC +0x1F40; CoolTime.cpp): the running cool
/// times of the reference items (by RefObjID), of the skills (by skill ID) and of the cool time
/// groups (the non-zero bytes of an item's CoolTimeID, a skill's group byte), as
/// <see cref="Entry"/> objects (sCoolTimeInfo); and the common and chain delays of the skills.
/// Items and skills share the group map, as in the original.
/// </summary>
/// <remarks>
/// The cool times of 5 minutes and more are kept in the JobID 100 timed job records of the block
/// (m_setRecord, filled by CTJ_CoolTimeKeeper::Start through RestoreFromRecord). The timed job
/// manager comes with Phase 4: until then the set is empty, so such a cool time takes the
/// original's last branch (a new timed job of category 6, job ID 100 through the owner's slot 374),
/// which is noted once ("Not ported yet") and starts nothing, as the original starts nothing in
/// the block either before the job's start restores it. The skill cool times of 5 minutes and more
/// (JobID 200 records) are noted the same way. The 0x3077 list of OnEnterWorld (it lists the
/// entries with a record only) and the restores come with the timed jobs.
/// </remarks>
public sealed class CoolTimeBlock
{
    /// <summary>The duration (ms) from which a cool time is kept in a timed job record (sub_64C320: 300000).</summary>
    public const uint RecordedFrom = 300000;

    /// <summary>One running cool time (sCoolTimeInfo, 0x14 bytes).</summary>
    public sealed class Entry
    {
        /// <summary>+00 dwKind: the slot of the record (0: none).</summary>
        public uint Kind;
        /// <summary>+04 dwDuration: the ms of the cool time, 0 when it is over.</summary>
        public uint Duration;
        /// <summary>+08 dwStartTick: GetTickCount at the start.</summary>
        public uint StartTick;
        /// <summary>+0C byGroup: the low byte of the cool time ID.</summary>
        public byte Group;
    }

    // +10 m_mapItem (std::map: the order is never visible here) and +28 m_mapGroup; a group slot
    // the original sets to NULL keeps a null value.
    private readonly Dictionary<uint, Entry> _items = [];
    private readonly Dictionary<byte, Entry?> _groups = [];
    // +40 m_mapSkill.
    private readonly Dictionary<uint, Entry> _skills = [];
    private bool _recordNoted, _skillRecordNoted;

    /// <summary>+50 m_dwCommonTick / +54 m_dwCommonDelay: the common delay after a skill with a CoolTime.</summary>
    public uint CommonTick { get; private set; }
    /// <summary>+54 m_dwCommonDelay.</summary>
    public uint CommonDelay { get; private set; }
    /// <summary>+58 m_dwChainTick: the start of the chain delay of a chain start skill.</summary>
    public uint ChainTick { get; private set; }
    /// <summary>+5C m_dwChainDelay.</summary>
    public uint ChainDelay { get; private set; }

    /// <summary>The entry of the skill <paramref name="dwSkillID"/>, null without one (tests).</summary>
    public Entry? FindSkill(uint dwSkillID) => _skills.GetValueOrDefault(dwSkillID);

    /// <summary>The entry of the reference item <paramref name="dwRefObjID"/>, null without one (tests).</summary>
    public Entry? FindItem(uint dwRefObjID) => _items.GetValueOrDefault(dwRefObjID);

    /// <summary>The entry the group byte points at, null without one (tests).</summary>
    public Entry? FindGroup(byte byGroup) => _groups.GetValueOrDefault(byGroup);

    /// <summary>
    /// PC_BLOCK_1F40::IsCoolTimeOver (sub_64C040): with a CoolTimeID, the first of its non-zero bytes
    /// (low byte first) whose group entry runs decides: over (the entry ends and the group slot
    /// becomes null) or not; no running group: over. Without a CoolTimeID the entry of the
    /// RefObjID decides (none, or a duration of 0: over).
    /// </summary>
    /// <remarks>
    /// <paramref name="dwNow"/> is GetTickCount. The release of a record slot
    /// (sCoolTimeInfo::ReleaseItemRecord) has no record to release before Phase 4.
    /// </remarks>
    public bool IsCoolTimeOver(int nCoolTimeID, uint dwRefObjID, uint dwNow)
    {
        if (nCoolTimeID != 0)
        {
            Entry? info = null;
            byte byGroup = 0;
            int nShift = 0;
            for (;;)
            {
                byGroup = unchecked((byte)((uint)nCoolTimeID >> nShift));
                if (byGroup != 0 && _groups.TryGetValue(byGroup, out Entry? found))
                {
                    info = found;
                    if (info != null && info.Duration != 0)
                        break;
                }
                nShift += 8;
                if (nShift >= 32)
                    return true;
            }
            if (info!.Duration <= unchecked(dwNow - info.StartTick))
            {
                info.Duration = 0;
                _groups[byGroup] = null;
                return true;
            }
            return false;
        }
        if (!_items.TryGetValue(dwRefObjID, out Entry? item))
            return true;
        if (item.Duration == 0)
            return true;
        if (item.Duration > unchecked(dwNow - item.StartTick))
            return false;
        item.Duration = 0;
        return true;
    }

    /// <summary>
    /// PC_BLOCK_1F40::StartItemCoolTime (sub_64C320): nothing for a duration of 0. Below 5 minutes
    /// the item's entry (new when there is none) starts now without a record and every non-zero
    /// byte of the CoolTimeID points its group at it. From 5 minutes on see the remarks of the class.
    /// <paramref name="dwNow"/> is GetTickCount.
    /// </summary>
    public void StartItemCoolTime(uint dwRefObjID, int nCoolTimeID, int nCoolTime, long nSerial, uint dwNow)
    {
        uint dwDuration = unchecked((uint)nCoolTime);
        if (dwDuration == 0)
            return;
        uint dwCoolTimeID = unchecked((uint)nCoolTimeID);
        if (dwDuration < RecordedFrom)
        {
            if (!_items.TryGetValue(dwRefObjID, out Entry? info))
            {
                info = new Entry();
                _items[dwRefObjID] = info;
            }
            // GetTickCount_wrap_12 (sCoolTimeInfo::Set) with kind 0 and no record.
            info.Kind = 0;
            info.Duration = dwDuration;
            info.StartTick = dwNow;
            info.Group = unchecked((byte)dwCoolTimeID);
            for (int nShift = 0; nShift < 32; nShift += 8)
            {
                byte byGroup = unchecked((byte)(dwCoolTimeID >> nShift));
                if (byGroup != 0)
                    _groups[byGroup] = info;
            }
            return;
        }
        // The loop over m_setRecord finds no JobID 100 record (none before Phase 4); the new timed
        // job (category 6, job ID 100: RefObjID, now, duration, serial high / low) needs the timed
        // job manager.
        _ = nSerial;
        if (!_recordNoted)
        {
            _recordNoted = true;
            Diagnostics.Log(LogFlags.Notify, "Not ported yet: item cool time of 5 minutes and more (timed job 100, Phase 4)");
        }
    }

    /// <summary>
    /// PC_BLOCK_1F40::IsSkillReady (sub_64C1A0): true when the cool times let the skill be used: a
    /// skill the player cannot use (unless <paramref name="bAnySkill"/>; <paramref name="bUsable"/>
    /// is FindUsableSkill's answer) or one without a reuse delay always; false during the common
    /// delay, with <paramref name="bChainFlag"/> for a chain start skill (activity 2, an action
    /// duration, no chain code) during the chain delay, or while the cool time of the skill's group
    /// (or, without a group, of the skill) runs. An entry whose time is over ends (a group slot
    /// becomes null). <paramref name="dwNow"/> is GetTickCount.
    /// </summary>
    public bool IsSkillReady(SkillData skill, bool bChainFlag, bool bAnySkill, bool bUsable, uint dwNow)
    {
        if ((!bAnySkill && !bUsable) || skill.Ref.ActionReuseDelay == 0)
            return true;
        if (unchecked(dwNow - CommonTick) < CommonDelay
            || (bChainFlag && skill.Ref.BasicActivity == 2 && skill.Ref.ActionActionDuration != 0
                && skill.Ref.BasicChainCode == 0 && unchecked(dwNow - ChainTick) < ChainDelay))
        {
            return false;
        }
        byte byGroup = skill.CoolTimeGroup;
        if (byGroup != 0)
        {
            if (!_groups.TryGetValue(byGroup, out Entry? info) || info == null || info.Duration == 0)
                return true;
            if (info.Duration <= unchecked(dwNow - info.StartTick))
            {
                info.Duration = 0;
                _groups[byGroup] = null;
                return true;
            }
            return false;
        }
        if (!_skills.TryGetValue(skill.ID, out Entry? entry) || entry.Duration == 0)
            return true;
        if (entry.Duration > unchecked(dwNow - entry.StartTick))
            return false;
        entry.Duration = 0;
        return true;
    }

    /// <summary>
    /// PC_BLOCK_1F40::StartSkillCoolTime (sub_64C700): the reuse delay of the skill: for a chain
    /// start skill (activity 2 with an action duration) the cast and action time scaled by
    /// <paramref name="fParam140"/> (percent) plus what is left of the reuse delay after that time,
    /// else the reuse delay. A skill with a CoolTime starts the common delay, a chain start skill the
    /// chain delay (the scaled time). A delay of 0 for a skill with 'cbuf' ends here. Below 5 minutes
    /// the skill's entry (new when there is none) starts now and its group points at it; from 5
    /// minutes on see the remarks of the class. The x87 steps are kept: the action time is an
    /// unsigned sum stored as a float, the rest and the scaled time floats, both truncated through
    /// 64-bit integers.
    /// </summary>
    public void StartSkillCoolTime(SkillData skill, float fParam140, uint dwNow)
    {
        uint dwDuration;
        uint dwChainDelay = 0;
        bool bChainStart = skill.Ref.BasicActivity == 2 && skill.Ref.ActionActionDuration != 0;
        if (bChainStart)
        {
            float fActionTime = unchecked((uint)(skill.Ref.ActionCastingTime + skill.Ref.ActionActionDuration));
            float fRemain = (float)(unchecked((uint)skill.Ref.ActionReuseDelay) - (double)fActionTime);
            float fScaled = (float)(fParam140 * (double)fActionTime / 100.0);
            if (fRemain < 0f)
                fRemain = 0f;
            dwDuration = unchecked((uint)(long)(fScaled + (double)fRemain));
            dwChainDelay = unchecked((uint)(long)fScaled);
        }
        else
        {
            dwDuration = unchecked((uint)skill.Ref.ActionReuseDelay);
        }
        if (skill.Ref.ActionCoolTime != 0)
        {
            CommonTick = dwNow;
            CommonDelay = unchecked((uint)skill.Ref.ActionCoolTime);
        }
        if (bChainStart)
        {
            ChainTick = dwNow;
            ChainDelay = dwChainDelay;
        }
        if (dwDuration == 0 && skill.Params.Has(SkillSlot.Cbuf))
            return;

        byte byGroup = skill.CoolTimeGroup;
        if (dwDuration < RecordedFrom)
        {
            if (!_skills.TryGetValue(skill.ID, out Entry? info))
            {
                info = new Entry();
                _skills[skill.ID] = info;
            }
            info.Kind = 0;
            info.Duration = dwDuration;
            info.StartTick = dwNow;
            info.Group = byGroup;
            if (byGroup != 0)
                _groups[byGroup] = info;
            return;
        }
        // The JobID 200 records (m_setRecord) and the new timed job (category 6, job ID 200) need
        // the timed job manager.
        if (!_skillRecordNoted)
        {
            _skillRecordNoted = true;
            Diagnostics.Log(LogFlags.Notify, "Not ported yet: skill cool time of 5 minutes and more (timed job 200)");
        }
    }

    /// <summary>PC_BLOCK_1F40::ResetDelays (sub_64CC40): the common and chain delays cleared.</summary>
    public void ResetDelays()
    {
        CommonTick = CommonDelay = ChainTick = ChainDelay = 0;
    }

    /// <summary>PC_BLOCK_1F40::Clear (sub_64B340): the delays, every entry and group go.</summary>
    public void Clear()
    {
        ResetDelays();
        _items.Clear();
        _skills.Clear();
        _groups.Clear();
    }
}
