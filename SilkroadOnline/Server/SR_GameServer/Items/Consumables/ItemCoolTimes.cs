using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Items.Consumables;

/// <summary>
/// The item part of a player's cool time block (PC_BLOCK_1F40, CGObjPC +0x1F40; CoolTime.cpp): the
/// running cool times of the reference items (by RefObjID) and of the cool time groups (the
/// non-zero bytes of an item's CoolTimeID), as <see cref="Entry"/> objects (sCoolTimeInfo).
/// </summary>
/// <remarks>
/// The cool times of 5 minutes and more are kept in the JobID 100 timed job records of the block
/// (m_setRecord, filled by CTJ_CoolTimeKeeper::Start through RestoreFromRecord). The timed job
/// manager comes with Phase 4: until then the set is empty, so such a cool time takes the
/// original's last branch (a new timed job of category 6, job ID 100 through the owner's slot 374),
/// which is noted once ("Not ported yet") and starts nothing, as the original starts nothing in
/// the block either before the job's start restores it. The skill part (IsSkillReady,
/// StartSkillCoolTime, the common and chain delays), the 0x3077 list of OnEnterWorld (it lists the
/// entries with a record only) and the restores come with the skills (Phase 4).
/// </remarks>
public sealed class ItemCoolTimes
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
    private bool _recordNoted;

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

    /// <summary>PC_BLOCK_1F40::Clear (sub_64B340), the item part: every entry and group goes.</summary>
    public void Clear()
    {
        _items.Clear();
        _groups.Clear();
    }
}
