using OpenVSRO.ServerCommon.TrainingCamp;
using OpenVSRO.ShardManager.Users;

namespace OpenVSRO.ShardManager.TrainingCamps;

/// <summary>
/// An entry of the recruit board (TrainingCampRegData, 0x38 bytes, pooled; ctor 0x45d630): the
/// registration of a camp leader and its camp.
/// </summary>
public sealed class TrainingCampRegData : TrainingCampRegInfo
{
    /// <summary>+28 the time32 of the registration or of its last update.</summary>
    public uint RegTime { get; set; }
    /// <summary>+2C the camp of the leader.</summary>
    public TrainingCamp? Camp { get; set; }
    /// <summary>+30 the registrant.</summary>
    public uint JID { get; set; }
    /// <summary>+34 an application waits for the answer of the leader.</summary>
    public bool Pending { get; set; }

    /// <summary>The inlined reset of Unregister and RebuildListMsgs: every value cleared.</summary>
    public void Reset()
    {
        ID = 0;
        Dw04 = 0;
        Flags = 0;
        Text = string.Empty;
        RegTime = 0;
        Camp = null;
        JID = 0;
        Pending = false;
    }

    /// <summary>
    /// 0x45aea0: the entry (<see cref="TrainingCampRegInfo.WriteToMsg"/>), its time and the camp
    /// summary; nothing when the registrant is offline.
    /// </summary>
    public void WriteEntryToMsg(Msg msg, ClientManager users)
    {
        if (users.FindUserByJID(JID) == null)
            return;
        WriteToMsg(msg);
        msg.WriteUInt32(RegTime);
        Camp!.WriteSummaryToMsg(msg);
    }
}

/// <summary>
/// One page of the recruit board list: the entries (<see cref="Count"/>) as written into the
/// answer. The original keeps the count in the opcode field of the page's message.
/// </summary>
public sealed class TrainingCampRecruitPage(byte[] payload, byte byCount)
{
    /// <summary>The written entries.</summary>
    public byte[] Payload { get; } = payload;
    /// <summary>The number of entries.</summary>
    public byte Count { get; } = byCount;
}

/// <summary>
/// The recruit board of the camp leaders with its list pages (CRegMatchMgr&lt;CTrainingCamp,
/// TrainingCampRegData&gt;, 0x88 bytes; ctor 0x45a840). The training camp manager owns one
/// (a base class of CTrainingCampManager in the original).
/// </summary>
public sealed class TrainingCampRecruitBoard(ClientManager users)
{
    /// <summary>+04 m_byPageSize: a page holds one entry less.</summary>
    public byte PageSize { get; set; } = 100;
    /// <summary>+08 m_dwExpireMinutes (not read).</summary>
    public uint ExpireMinutes { get; set; } = 60;
    /// <summary>+0C m_dwSerial: the ID of the last entry.</summary>
    public uint Serial { get; set; }
    /// <summary>+10 m_mapData: the entries by ID, in ID order (the order of the pages).</summary>
    public SortedDictionary<uint, TrainingCampRegData> Entries { get; } = [];
    /// <summary>+1C m_vecListMsg: the list pages.</summary>
    public List<TrainingCampRecruitPage> Pages { get; } = [];

    /// <summary>The time32 of a registration (_time32). Not in the original: a test may replace it.</summary>
    internal Func<uint> Now { get; set; } = static () => (uint)DateTimeOffset.UtcNow.ToUnixTimeSeconds();

    /// <summary>0x45aa10: null for an unknown ID.</summary>
    public TrainingCampRegData? Find(uint dwID) => Entries.GetValueOrDefault(dwID);

    /// <summary>
    /// 0x45aa60: a new entry with the next serial (0 is skipped) as ID in <paramref name="dwID"/>,
    /// the values of <paramref name="data"/>, the registrant and the camp; always true here (the
    /// original fails when its pool cannot give an entry).
    /// </summary>
    public bool Register(TrainingCamp camp, uint dwJID, TrainingCampRegInfo data, out uint dwID)
    {
        if (++Serial == 0)
            Serial = 1;
        dwID = Serial;
        TrainingCampRegData entry = new()
        {
            JID = dwJID,
            Camp = camp,
            Pending = false,
            Dw04 = data.Dw04,
            Flags = data.Flags,
            Text = data.Text,
            RegTime = Now(),
            ID = dwID,
        };
        // map::insert: an existing ID (the serial went round) keeps its entry.
        Entries.TryAdd(dwID, entry);
        return true;
    }

    /// <summary>0x45ab50: only the registrant (<paramref name="dwJID"/>) can remove an entry.</summary>
    public bool Unregister(uint dwJID, uint dwID)
    {
        if (!Entries.TryGetValue(dwID, out TrainingCampRegData? entry) || dwJID != entry.JID)
            return false;
        entry.Reset();
        Entries.Remove(dwID);
        return true;
    }

    /// <summary>
    /// 0x45ac00: the flags and the text of the registrant's entry, with a new time; the
    /// registration ID and the camp stay tied to the original entry.
    /// </summary>
    public bool Update(TrainingCampRegInfo data, uint dwJID, uint dwID)
    {
        if (!Entries.TryGetValue(dwID, out TrainingCampRegData? entry))
            return false;
        if (entry.JID != dwJID || data.ID != dwID || data.Dw04 != entry.Dw04)
            return false;
        entry.Flags = data.Flags;
        entry.Text = data.Text;
        entry.RegTime = Now();
        return true;
    }

    /// <summary>0x45b670: the list pages are dropped.</summary>
    public void ClearListMsgs() => Pages.Clear();

    /// <summary>
    /// 0x45aca0: the list pages again. Entries of offline registrants are dropped (the registrant
    /// keeps the entry ID, CUser +0x74); the others are written {ID, DWORD, flags, text, time,
    /// camp summary} in pages of <see cref="PageSize"/> - 1 entries.
    /// </summary>
    public void RebuildListMsgs()
    {
        ClearListMsgs();
        int nLeft = Entries.Count;
        if (nLeft == 0)
            return;
        int nCount = 0;
        Msg? page = null;
        // The entries are walked over a copy of the keys: the walk drops entries.
        uint[] ids = [.. Entries.Keys];
        foreach (uint dwID in ids)
        {
            // A page is allocated only when none is open (the original allocates one whenever the
            // page is empty and drops the empty page of a dropped entry without release).
            page ??= new Msg();
            TrainingCampRegData entry = Entries[dwID];
            if (users.FindUserByJID(entry.JID) != null)
            {
                page.WriteUInt32(entry.ID).WriteUInt32(entry.Dw04).WriteByte(entry.Flags).WriteString(entry.Text).WriteUInt32(entry.RegTime);
                entry.Camp!.WriteSummaryToMsg(page);
                ++nCount;
            }
            else
            {
                entry.Reset();
                Entries.Remove(dwID);
            }
            --nLeft;
            if (nLeft == 0 && nCount == 0)
                break;
            if (nCount == PageSize - 1 || nLeft == 0)
            {
                Pages.Add(new TrainingCampRecruitPage(page.Data.AsSpan(Msg.HeaderSize, page.WritePos - Msg.HeaderSize).ToArray(), (byte)nCount));
                page = null;
                nCount = 0;
            }
        }
    }
}
