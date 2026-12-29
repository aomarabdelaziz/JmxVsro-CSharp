using JmxVsro.GameServer.Objects.TimedJobs;
using JmxVsro.GameServer.Skills;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Objects.Player;

/// <summary>
/// A player's cool time block (PC_BLOCK_1F40, CGObjPC +0x1F40; CoolTime.cpp): the running cool
/// times of the reference items (by RefObjID), of the skills (by skill ID) and of the cool time
/// groups (the non-zero bytes of an item's CoolTimeID, a skill's group byte), as
/// <see cref="Entry"/> objects (sCoolTimeInfo); and the common and chain delays of the skills.
/// Items and skills share the group map, as in the original.
/// </summary>
/// <remarks>
/// The cool times of 5 minutes and more are kept in the timed job records of the block
/// (m_setRecord: category 6, JobID 100 for the items with two slots, 200 for the skills with
/// five; the record's TimeToKeep is the mask of the used slots), filled by CTJ_CoolTimeKeeper::Start
/// through <see cref="RestoreFromRecord"/>; without a record with a free slot a new timed job
/// keeps the cool time (it starts nothing in the block before the job's start restores it).
/// Deviation: m_setRecord is a std::set ordered by the record addresses; the port keeps the
/// records in the order they joined. The methods that write a record take the game (for
/// AQ_BrutalQuery and the clock) and the owner (m_pOwner, which the original keeps); without
/// them (tests of the short cool times) nothing is recorded.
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
        /// <summary>+10 pRecord: the timed job record that keeps the cool time, null for none.</summary>
        public TimedJobRecord? Record;

        // GetTickCount_wrap_12 (sCoolTimeInfo::Set).
        internal void Set(uint dwKind, uint dwDuration, uint dwNow, byte byGroup, TimedJobRecord? record)
        {
            Kind = dwKind;
            Duration = dwDuration;
            StartTick = dwNow;
            Group = byGroup;
            Record = record;
        }

        /// <summary>
        /// sCoolTimeInfo::ReleaseItemRecord (sub_64B7C0): the item slot of the entry (kind 1: Data1 ..
        /// Data5, kind 2: Data6 .. Data8 and Serial64) is cleared and leaves the mask; the record is
        /// saved while slots are left, else it leaves the block. The entry keeps the record (as the
        /// original does).
        /// </summary>
        internal void ReleaseItemRecord(CoolTimeBlock block, Game? game)
        {
            TimedJobRecord record = Record!;
            int nMask = record.TimeToKeep;
            switch (Kind)
            {
                case 1:
                    nMask ^= 1;
                    record.Data1 = 0;
                    record.Data2 = 0;
                    record.Data3 = 0;
                    record.Data4 = 0;
                    record.Data5 = 0;
                    break;
                case 2:
                    nMask ^= 2;
                    record.Data6 = 0;
                    record.Data7 = 0;
                    record.Data8 = 0;
                    record.Serial64 = 0;
                    break;
            }
            record.TimeToKeep = nMask;
            block.CommitRecord(record, game);
        }

        /// <summary>
        /// sCoolTimeInfo::ReleaseSkillRecord (sub_64B930): the skill slot of the entry (kind 1, 2,
        /// 4, 8: a pair of Data columns, 0x10: Serial64) is cleared and leaves the mask; the record is
        /// saved while slots are left, else it leaves the block; the entry drops the record.
        /// </summary>
        internal void ReleaseSkillRecord(CoolTimeBlock block, Game? game)
        {
            TimedJobRecord record = Record!;
            int nMask = record.TimeToKeep;
            switch (Kind)
            {
                case 1:
                    nMask ^= 1;
                    record.Data1 = 0;
                    record.Data2 = 0;
                    break;
                case 2:
                    nMask ^= 2;
                    record.Data3 = 0;
                    record.Data4 = 0;
                    break;
                case 4:
                    nMask ^= 4;
                    record.Data5 = 0;
                    record.Data6 = 0;
                    break;
                case 8:
                    nMask ^= 8;
                    record.Data7 = 0;
                    record.Data8 = 0;
                    break;
                case 0x10:
                    nMask ^= 0x10;
                    record.Serial64 = 0;
                    break;
            }
            record.TimeToKeep = nMask;
            block.CommitRecord(record, game);
            Record = null;
        }
    }

    /// <summary>The message of the recorded cool times at the world entry.</summary>
    public const ushort MsgCoolTimes = 0x3077;
    /// <summary>The JobID of the item cool time records.</summary>
    public const int JobItem = 100;
    /// <summary>The JobID of the skill cool time records.</summary>
    public const int JobSkill = 200;

    // +10 m_mapItem (std::map: the order is never visible here) and +28 m_mapGroup; a group slot
    // the original sets to NULL keeps a null value.
    private readonly Dictionary<uint, Entry> _items = [];
    private readonly Dictionary<byte, Entry?> _groups = [];
    // +40 m_mapSkill: by GetSkillKey.
    private readonly Dictionary<uint, Entry> _skills = [];
    // +60 m_setRecord.
    private readonly List<TimedJobRecord> _records = [];

    /// <summary>m_setRecord: the timed job records of the cool times (tests).</summary>
    public IReadOnlyList<TimedJobRecord> Records => _records;

    // CommitRecord: the record after its slot was cleared: saved while slots are left, else out of the set.
    internal void CommitRecord(TimedJobRecord record, Game? game)
    {
        if (record.TimeToKeep != 0)
        {
            record.BuildUpdate(out string sql, -1);
            game?.PostTimedJobBrutalQuery(sql);
        }
        else
        {
            _records.Remove(record);
        }
    }

    /// <summary>+50 m_dwCommonTick / +54 m_dwCommonDelay: the common delay after a skill with a CoolTime.</summary>
    public uint CommonTick { get; private set; }
    /// <summary>+54 m_dwCommonDelay.</summary>
    public uint CommonDelay { get; private set; }
    /// <summary>+58 m_dwChainTick: the start of the chain delay of a chain start skill.</summary>
    public uint ChainTick { get; private set; }
    /// <summary>+5C m_dwChainDelay.</summary>
    public uint ChainDelay { get; private set; }

    /// <summary>The entry of the skill key <paramref name="dwSkillID"/> (<see cref="GetSkillKey"/>), null without one (tests).</summary>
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
    /// <paramref name="dwNow"/> is GetTickCount. An entry with a record releases its slot
    /// (sCoolTimeInfo::ReleaseItemRecord; saved through <paramref name="game"/>).
    /// </remarks>
    public bool IsCoolTimeOver(int nCoolTimeID, uint dwRefObjID, uint dwNow, Game? game = null)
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
                if (info.Record != null)
                    info.ReleaseItemRecord(this, game);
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
        if (item.Record != null)
            item.ReleaseItemRecord(this, game);
        item.Duration = 0;
        return true;
    }

    /// <summary>
    /// PC_BLOCK_1F40::StartItemCoolTime (sub_64C320): nothing for a duration of 0. Below 5 minutes
    /// the item's entry (new when there is none) starts now without a record and every non-zero
    /// byte of the CoolTimeID points its group at it. From 5 minutes on the first JobID 100 record
    /// with a free slot (mask not 3) keeps it (slot 1: Data1 RefObjID, Data2 now, Data3 duration,
    /// Data4 / Data5 the serial high / low; slot 2: Data6, Data7, Data8 and Serial64), the entry
    /// and the groups point at it and the record is saved (a record whose two slots are used but
    /// whose mask has other bits asserts and is skipped); without one a new timed job (category 6,
    /// JobID 100, TimeToKeep 1, the same values) keeps it. <paramref name="dwNow"/> is GetTickCount.
    /// </summary>
    public void StartItemCoolTime(uint dwRefObjID, int nCoolTimeID, int nCoolTime, long nSerial, uint dwNow,
                                  Game? game = null, PlayerCharacter? owner = null)
    {
        uint dwDuration = unchecked((uint)nCoolTime);
        if (dwDuration == 0)
            return;
        uint dwCoolTimeID = unchecked((uint)nCoolTimeID);
        int nSerialLow = unchecked((int)(uint)nSerial);
        int nSerialHigh = unchecked((int)(nSerial >> 32));
        Entry? info = _items.GetValueOrDefault(dwRefObjID);
        if (dwDuration < RecordedFrom)
        {
            if (info == null)
            {
                info = new Entry();
                _items[dwRefObjID] = info;
            }
            info.Set(0, dwDuration, dwNow, unchecked((byte)dwCoolTimeID), null);
            SetItemGroups(dwCoolTimeID, info);
            return;
        }
        if (game == null)
            return;

        foreach (TimedJobRecord record in _records)
        {
            int nMask = record.TimeToKeep;
            if (record.JobID != JobItem || nMask == 3)
                continue;
            if (info == null)
            {
                info = new Entry();
                _items[dwRefObjID] = info;
            }
            uint dwKind;
            if ((nMask & 1) == 0)
            {
                nMask |= 1;
                record.Data1 = unchecked((int)dwRefObjID);
                record.Data2 = UnixNow(game);
                record.Data3 = unchecked((int)dwDuration);
                record.Data4 = nSerialHigh;
                record.Data5 = nSerialLow;
                dwKind = 1;
            }
            else if ((nMask & 2) == 0)
            {
                nMask |= 2;
                record.Data6 = unchecked((int)dwRefObjID);
                record.Data7 = UnixNow(game);
                record.Data8 = unchecked((int)dwDuration);
                record.Serial64 = nSerial;
                dwKind = 2;
            }
            else
            {
                // Both slots are used, but the mask has other bits set.
                Diagnostics.AssertFail("PC_BLOCK_1F40::StartItemCoolTime: mask " + nMask);
                continue;
            }
            info.Set(dwKind, dwDuration, dwNow, unchecked((byte)dwCoolTimeID), record);
            SetItemGroups(dwCoolTimeID, info);
            record.TimeToKeep = nMask;
            record.BuildUpdate(out string sql, -1);
            game.PostTimedJobBrutalQuery(sql);
            return;
        }

        // No record with a free slot: a new timed job (category 6, job ID 100) keeps the cool time.
        owner?.TimedJobMgr.AddJob(game, TimedJobCategory.CoolTime, JobItem, 1, unchecked((int)dwRefObjID), UnixNow(game),
                                  unchecked((int)dwDuration), nSerialHigh, nSerialLow, 0, 0);
    }

    /// <summary>
    /// The key of a skill in the skill map. Not in the original (fix of the C++ OpenVSRO): every level
    /// of a skill has its own ID, so a cool time kept by the ID was gone after a level change. A
    /// learnable skill without a cool time group uses the first level of its line; the other parts
    /// of a chain (not learnable) keep their own ID.
    /// </summary>
    public static uint GetSkillKey(SkillData skill)
    {
        if (skill.Ref.ReqLearnSP != 0 && skill.CoolTimeGroup == 0)
        {
            while (skill.PrevLevel is { } prev)
                skill = prev;
        }
        return skill.ID;
    }

    // The reuse delay a saved skill cool time starts from: a chain start skill without its cast and
    // action time.
    private static int GetSavedSkillDelay(SkillData skill)
    {
        int nDelay = skill.Ref.ActionReuseDelay;
        if (skill.Ref.BasicActivity == 2 && skill.Ref.ActionActionDuration != 0)
            nDelay -= skill.Ref.ActionActionDuration + skill.Ref.ActionCastingTime;
        return nDelay;
    }

    // _time32(NULL).
    private static int UnixNow(Game game) => unchecked((int)game.UnixNow());

    // Every non-zero byte of the CoolTimeID points its group at the entry.
    private void SetItemGroups(uint dwCoolTimeID, Entry info)
    {
        for (int nShift = 0; nShift < 32; nShift += 8)
        {
            byte byGroup = unchecked((byte)(dwCoolTimeID >> nShift));
            if (byGroup != 0)
                _groups[byGroup] = info;
        }
    }

    /// <summary>
    /// PC_BLOCK_1F40::IsSkillReady (sub_64C1A0): true when the cool times let the skill be used: a
    /// skill the player cannot use (unless <paramref name="bAnySkill"/>; <paramref name="bUsable"/>
    /// is FindUsableSkill's answer) or one without a reuse delay always; false during the common
    /// delay, with <paramref name="bChainFlag"/> for a chain start skill (activity 2, an action
    /// duration, no chain code) during the chain delay, or while the cool time of the skill's group
    /// (or, without a group, of the skill's line, <see cref="GetSkillKey"/>) runs. An entry whose time is over ends (a group slot
    /// becomes null; an entry with a record releases its slot, saved through <paramref name="game"/>).
    /// <paramref name="dwNow"/> is GetTickCount.
    /// </summary>
    public bool IsSkillReady(SkillData skill, bool bChainFlag, bool bAnySkill, bool bUsable, uint dwNow, Game? game = null)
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
                if (info.Record != null)
                    info.ReleaseSkillRecord(this, game);
                _groups[byGroup] = null;
                return true;
            }
            return false;
        }
        if (!_skills.TryGetValue(GetSkillKey(skill), out Entry? entry) || entry.Duration == 0)
            return true;
        if (entry.Duration > unchecked(dwNow - entry.StartTick))
            return false;
        if (entry.Record != null)
            entry.ReleaseSkillRecord(this, game);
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
    /// minutes on the first JobID 200 record with a free slot (mask not 31) keeps the skill ID and
    /// now (slots 1, 2, 4, 8: a pair of Data columns; 0x10: Serial64 = ID &lt;&lt; 32 | now) and is
    /// saved; without one a new timed job (category 6, JobID 200, TimeToKeep 1, Data1 the skill ID,
    /// Data2 now). The x87 steps are kept: the action time is an unsigned sum stored as a float, the
    /// rest and the scaled time floats, both truncated through 64-bit integers.
    /// </summary>
    public void StartSkillCoolTime(SkillData skill, float fParam140, uint dwNow, Game? game = null, PlayerCharacter? owner = null)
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
        uint dwSkillID = skill.ID;
        uint dwKey = GetSkillKey(skill);
        Entry? info = _skills.GetValueOrDefault(dwKey);
        if (dwDuration < RecordedFrom)
        {
            if (info == null)
            {
                info = new Entry();
                _skills[dwKey] = info;
            }
            info.Set(0, dwDuration, dwNow, byGroup, null);
            if (byGroup != 0)
                _groups[byGroup] = info;
            return;
        }
        if (game == null)
            return;

        foreach (TimedJobRecord record in _records)
        {
            int nMask = record.TimeToKeep;
            if (record.JobID != JobSkill || nMask == 31)
                continue;
            if (info == null)
            {
                info = new Entry();
                _skills[dwKey] = info;
            }
            uint dwKind;
            if ((nMask & 1) == 0)
            {
                nMask |= 1;
                record.Data1 = unchecked((int)dwSkillID);
                record.Data2 = UnixNow(game);
                dwKind = 1;
            }
            else if ((nMask & 2) == 0)
            {
                nMask |= 2;
                record.Data3 = unchecked((int)dwSkillID);
                record.Data4 = UnixNow(game);
                dwKind = 2;
            }
            else if ((nMask & 4) == 0)
            {
                nMask |= 4;
                record.Data5 = unchecked((int)dwSkillID);
                record.Data6 = UnixNow(game);
                dwKind = 4;
            }
            else if ((nMask & 8) == 0)
            {
                nMask |= 8;
                record.Data7 = unchecked((int)dwSkillID);
                record.Data8 = UnixNow(game);
                dwKind = 8;
            }
            else if ((nMask & 0x10) == 0)
            {
                nMask |= 0x10;
                record.Serial64 = unchecked((long)(((ulong)dwSkillID << 32) | (uint)UnixNow(game)));
                dwKind = 0x10;
            }
            else
            {
                // The five slots are used, but the mask has other bits set.
                Diagnostics.AssertFail("PC_BLOCK_1F40::StartSkillCoolTime: mask " + nMask);
                continue;
            }
            info.Set(dwKind, dwDuration, dwNow, byGroup, record);
            record.TimeToKeep = nMask;
            if (byGroup != 0)
                _groups[byGroup] = info;
            record.BuildUpdate(out string sql, -1);
            game.PostTimedJobBrutalQuery(sql);
            return;
        }

        // No record with a free slot: a new timed job keeps the cool time.
        owner?.TimedJobMgr.AddJob(game, TimedJobCategory.CoolTime, JobSkill, 1, unchecked((int)dwSkillID), UnixNow(game),
                                  0, 0, 0, 0, 0);
    }

    /// <summary>
    /// PC_BLOCK_1F40::RestoreItemCoolTime (sub_64B5F0): the item's entry gets the time left (the
    /// remaining ms less the seconds since the start, unsigned compares) with the record and the
    /// slot, and every non-zero byte of its CoolTimeID points at it. False for an unknown item, no
    /// time, or 3 ms or less left.
    /// </summary>
    private bool RestoreItemCoolTime(Game game, uint dwRemain, TimedJobRecord record, uint dwKind, uint dwRefObjID, int nElapsed)
    {
        if (game.Services.RefData.FindRefObj(unchecked((int)dwRefObjID)) is not RefObjItem refItem || dwRemain == 0)
            return false;
        uint dwLeft = dwRemain;
        if (nElapsed > 0)
        {
            uint dwElapsedMs = unchecked(1000u * (uint)nElapsed);
            if (dwRemain <= dwElapsedMs)
                return false;
            dwLeft = dwRemain - dwElapsedMs;
        }
        if (dwLeft <= 3)
            return false;
        // An entry of the item is used again, so a group that points at it follows.
        if (!_items.TryGetValue(dwRefObjID, out Entry? info))
            _items[dwRefObjID] = info = new Entry();
        uint dwCoolTimeID = unchecked((uint)refItem.CoolTimeID);
        info.Set(dwKind, dwLeft, game.TickCount, unchecked((byte)dwCoolTimeID), record);
        SetItemGroups(dwCoolTimeID, info);
        return true;
    }

    /// <summary>
    /// PC_BLOCK_1F40::RestoreSkillCoolTime (sub_64B6E0): the skill's entry gets its reuse delay (a
    /// chain start skill's less its cast and action time) less the seconds since the start, with
    /// the record and the slot; its group points at it. False for an unknown skill, no delay, or 3
    /// ms or less left.
    /// </summary>
    private bool RestoreSkillCoolTime(Game game, int nElapsed, TimedJobRecord record, uint dwKind, uint dwSkillID)
    {
        if (game.Skills.Find(dwSkillID) is not { } skill)
            return false;
        int nDelay = GetSavedSkillDelay(skill);
        if (nDelay <= 0)
            return false;
        uint dwLeft = unchecked((uint)nDelay);
        if (nElapsed > 0)
        {
            uint dwElapsedMs = unchecked(1000u * (uint)nElapsed);
            if (unchecked((uint)nDelay) <= dwElapsedMs)
                return false;
            dwLeft = unchecked((uint)nDelay) - dwElapsedMs;
        }
        if (dwLeft <= 3)
            return false;
        byte byGroup = skill.CoolTimeGroup;
        uint dwKey = GetSkillKey(skill);
        if (!_skills.TryGetValue(dwKey, out Entry? info))
            _skills[dwKey] = info = new Entry();
        info.Set(dwKind, dwLeft, game.TickCount, byGroup, record);
        if (byGroup != 0)
            _groups[byGroup] = info;
        return true;
    }

    /// <summary>
    /// PC_BLOCK_1F40::RestoreFromRecord (sub_64BC40; CTJ_CoolTimeKeeper::Start): every used slot of
    /// the record (JobID 100: two item slots, 200: five skill slots) is restored with the seconds
    /// since its start time; a slot that cannot be restored is cleared and leaves the mask. A record
    /// with slots left joins the block (saved when a slot was cleared): true; else it leaves the
    /// block: false.
    /// </summary>
    public bool RestoreFromRecord(Game game, TimedJobRecord record)
    {
        uint dwSlots = unchecked((uint)record.TimeToKeep);
        int nNow = UnixNow(game);
        bool bCleared = false;
        if (record.JobID == JobItem)
        {
            if ((dwSlots & 1) != 0
                && !RestoreItemCoolTime(game, unchecked((uint)record.Data3), record, 1, unchecked((uint)record.Data1), unchecked(nNow - record.Data2)))
            {
                dwSlots ^= 1;
                record.Data1 = 0;
                record.Data2 = 0;
                record.Data3 = 0;
                record.Data4 = 0;
                record.Data5 = 0;
                bCleared = true;
            }
            if ((dwSlots & 2) != 0
                && !RestoreItemCoolTime(game, unchecked((uint)record.Data8), record, 2, unchecked((uint)record.Data6), unchecked(nNow - record.Data7)))
            {
                dwSlots ^= 2;
                record.Data6 = 0;
                record.Data7 = 0;
                record.Data8 = 0;
                record.Serial64 = 0;
                bCleared = true;
            }
        }
        else if (record.JobID == JobSkill)
        {
            if ((dwSlots & 1) != 0 && !RestoreSkillCoolTime(game, unchecked(nNow - record.Data2), record, 1, unchecked((uint)record.Data1)))
            {
                dwSlots ^= 1;
                record.Data1 = 0;
                record.Data2 = 0;
                bCleared = true;
            }
            if ((dwSlots & 2) != 0 && !RestoreSkillCoolTime(game, unchecked(nNow - record.Data4), record, 2, unchecked((uint)record.Data3)))
            {
                dwSlots ^= 2;
                record.Data3 = 0;
                record.Data4 = 0;
                bCleared = true;
            }
            if ((dwSlots & 4) != 0 && !RestoreSkillCoolTime(game, unchecked(nNow - record.Data6), record, 4, unchecked((uint)record.Data5)))
            {
                dwSlots ^= 4;
                record.Data5 = 0;
                record.Data6 = 0;
                bCleared = true;
            }
            if ((dwSlots & 8) != 0 && !RestoreSkillCoolTime(game, unchecked(nNow - record.Data8), record, 8, unchecked((uint)record.Data7)))
            {
                dwSlots ^= 8;
                record.Data7 = 0;
                record.Data8 = 0;
                bCleared = true;
            }
            if ((dwSlots & 0x10) != 0
                && !RestoreSkillCoolTime(game, unchecked(nNow - (int)record.Serial64), record, 0x10, unchecked((uint)((ulong)record.Serial64 >> 32))))
            {
                dwSlots ^= 0x10;
                record.Serial64 = 0;
                bCleared = true;
            }
        }
        record.TimeToKeep = unchecked((int)dwSlots);
        if (record.TimeToKeep != 0)
        {
            if (bCleared)
            {
                record.BuildUpdate(out string sql, -1);
                game.PostTimedJobBrutalQuery(sql);
            }
            if (!_records.Contains(record))
                _records.Add(record);
            return true;
        }
        _records.Remove(record);
        return false;
    }

    /// <summary>
    /// PC_BLOCK_1F40::OnEnterWorld (sub_64BAE0): 0x3077 to the owner {the count of the item entries
    /// with a record (at most 255), then {RefObjID, duration} of each; the same for the skills}.
    /// The entries go in the order of their keys (std::map). A skill without a cool time group is
    /// sent with the ID of its learned level (its key is the first level, <see cref="GetSkillKey"/>).
    /// </summary>
    public void OnEnterWorld(Game game, PlayerCharacter owner)
    {
        if (owner.AllocClientMsg(MsgCoolTimes) is not { } msg)
            return;
        WriteCoolTimes(msg, _items, null);
        WriteCoolTimes(msg, _skills, (dwKey, entry) => entry.Group == 0 ? GetLearnedSkillID(game, owner, dwKey) : dwKey);
        owner.SendClientMsg(msg);
    }

    // The learned level of the line of a GetSkillKey key; the key itself when none is learned.
    private static uint GetLearnedSkillID(Game game, PlayerCharacter owner, uint dwKey)
    {
        if (game.Skills.Find(dwKey) is not { } skill || skill.Ref.ReqLearnSP == 0)
            return dwKey;
        return owner.Skills.FindTopSkillOfGroup(skill.Ref.GroupID, game.RefData) is { } learned ? unchecked((uint)learned.ID) : dwKey;
    }

    // The entries of one cool time map in OnEnterWorld's packet; idOf: the ID sent for a key.
    private static void WriteCoolTimes(Msg msg, Dictionary<uint, Entry> map, Func<uint, Entry, uint>? idOf)
    {
        List<KeyValuePair<uint, Entry>> entries = map.Where(static e => e.Value.Record != null).OrderBy(static e => e.Key).Take(255).ToList();
        msg.WriteByte(unchecked((byte)entries.Count));
        foreach (KeyValuePair<uint, Entry> entry in entries)
            msg.WriteUInt32(idOf?.Invoke(entry.Key, entry.Value) ?? entry.Key).WriteUInt32(entry.Value.Duration);
    }

    /// <summary>Shorter rests are not worth a statement (<see cref="SaveRunningCoolTimes"/>).</summary>
    public const uint SaveFrom = 5000;

    /// <summary>
    /// Not in the original (fix of the C++ OpenVSRO): the running cool times below 5 minutes, which no
    /// record keeps, become category 6 rows of _TimedJob when the player leaves the world; without
    /// them a relog ended every short cool time. Entries with less than 5 s left are dropped.
    /// </summary>
    /// <remarks>
    /// The slots are filled as in <see cref="StartItemCoolTime"/> (two items a row, the time left as the
    /// duration) and <see cref="StartSkillCoolTime"/> (five skills a row, the last one in Serial64).
    /// <see cref="RestoreSkillCoolTime"/> counts from the reuse delay of the skill, so the start time is
    /// taken back from the time left. Learnable skills only: <see cref="IsSkillReady"/> does not wait
    /// for chain parts, and the skills of items and fortress blessings have 5 minutes or more. The
    /// rows are posted without a return value.
    /// </remarks>
    public void SaveRunningCoolTimes(Game game, PlayerCharacter owner)
    {
        int nNow = UnixNow(game);
        uint dwTick = game.TickCount;
        Span<int> data = stackalloc int[8];

        data.Clear();
        int nCount = 0;
        foreach ((uint dwRefObjID, Entry entry) in _items.OrderBy(static e => e.Key))
        {
            uint dwLeft = GetTimeToSave(entry, dwTick);
            if (dwLeft == 0)
                continue;
            Span<int> slot = data.Slice(nCount * 5, 3);
            slot[0] = unchecked((int)dwRefObjID);
            slot[1] = nNow;
            slot[2] = unchecked((int)dwLeft);
            if (++nCount == 2)
            {
                PostCoolTimeRow(game, owner, JobItem, 3, data, 0);
                nCount = 0;
            }
        }
        if (nCount != 0)
        {
            data[5..].Clear();
            PostCoolTimeRow(game, owner, JobItem, 1, data, 0);
        }

        data.Clear();
        nCount = 0;
        foreach ((uint dwKey, Entry entry) in _skills.OrderBy(static e => e.Key))
        {
            uint dwLeft = GetTimeToSave(entry, dwTick);
            if (dwLeft == 0 || game.Skills.Find(dwKey) is not { } skill || skill.Ref.ReqLearnSP == 0)
                continue;
            int nStart = unchecked(nNow - (GetSavedSkillDelay(skill) - (int)dwLeft) / 1000);
            if (nCount == 4)
            {
                PostCoolTimeRow(game, owner, JobSkill, 0x1F, data, unchecked((long)(((ulong)dwKey << 32) | (uint)nStart)));
                data.Clear();
                nCount = 0;
                continue;
            }
            data[nCount * 2] = unchecked((int)dwKey);
            data[nCount * 2 + 1] = nStart;
            ++nCount;
        }
        if (nCount != 0)
            PostCoolTimeRow(game, owner, JobSkill, (1 << nCount) - 1, data, 0);
    }

    // The time left (ms) of an entry SaveRunningCoolTimes has to write; 0: none (over, almost over or
    // already kept in a record).
    private static uint GetTimeToSave(Entry entry, uint dwTick)
    {
        if (entry.Record != null)
            return 0;
        uint dwElapsed = unchecked(dwTick - entry.StartTick);
        return entry.Duration < unchecked(dwElapsed + SaveFrom) ? 0 : entry.Duration - dwElapsed;
    }

    // A new category 6 row of _TimedJob (Data1 .. Data8 in data).
    private static void PostCoolTimeRow(Game game, PlayerCharacter owner, int nJobID, int nSlots, ReadOnlySpan<int> data, long nSerial64) =>
        game.PostTimedJobBrutalQuery(string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"exec _AddTimedJob {unchecked((int)owner.CharID)},6,{nJobID},{nSlots},{data[0]},{data[1]},{data[2]},{data[3]},{data[4]},{data[5]},{data[6]},{data[7]},{nSerial64},0"));

    /// <summary>PC_BLOCK_1F40::ResetDelays (sub_64CC40): the common and chain delays cleared.</summary>
    public void ResetDelays()
    {
        CommonTick = CommonDelay = ChainTick = ChainDelay = 0;
    }

    /// <summary>PC_BLOCK_1F40::Clear (sub_64B340): the delays, every entry, record and group go.</summary>
    public void Clear()
    {
        ResetDelays();
        _records.Clear();
        _items.Clear();
        _skills.Clear();
        _groups.Clear();
    }
}
