using OpenVSRO.BSNet;

namespace OpenVSRO.ServerFramework;

// Certification data sent with the 0xA003 architecture when the certification server belongs to
// a division: groups of privileged addresses and named settings. Guarded by a lock.
public static class CertData
{
    private static readonly object s_sync = new();
    private static List<CertDataGroup>? s_groups;
    private static List<CertDataSetting>? s_settings;
    private static List<CertDataGroupIP>? s_groupIPs;
    private static readonly Dictionary<byte, HashSet<uint>> s_privIP = [];
    private static readonly SortedDictionary<uint, CertDataSetting> s_settingMap = [];
    private static readonly SortedDictionary<byte, CertDataGroup> s_groupMap = [];

    public static void FreeAll()
    {
        lock (s_sync)
        {
            s_settingMap.Clear();
            s_groupMap.Clear();
            s_privIP.Clear();
            s_groupIPs = null;
            s_settings = null;
            s_groups = null;
        }
    }

    // Takes the lists and builds the address sets and the maps.
    public static bool BuildPrivilegedIPMaps(List<CertDataGroup> groups, List<CertDataSetting> settings,
                                             List<CertDataGroupIP> groupIPs)
    {
        lock (s_sync)
        {
            s_groups = groups;
            s_settings = settings;
            s_groupIPs = groupIPs;
            foreach (CertDataGroup group in groups)
            {
                HashSet<uint> set = [];
                foreach (CertDataGroupIP ip in groupIPs)
                {
                    if (ip.GroupId == group.Id)
                        set.Add(ip.IP);
                }
                // A second group with the same ID is ignored (the first one stays).
                s_privIP.TryAdd(group.Id, set);
            }
            foreach (CertDataSetting setting in settings)
                s_settingMap.TryAdd(setting.Value, setting);
            foreach (CertDataGroup group in groups)
                s_groupMap.TryAdd(group.Id, group);
            return true;
        }
    }

    // Each list as BYTE 0, (BYTE 1, record)..., BYTE 2.
    public static bool SerializeRecordLists(MassiveMsg msg)
    {
        lock (s_sync)
        {
            CertList.Write(msg, s_groups ?? []);
            CertList.Write(msg, s_settings ?? []);
            CertList.Write(msg, s_groupIPs ?? []);
            return true;
        }
    }

    public static bool ReadRecordLists(MassiveMsg msg)
    {
        List<CertDataGroup> groups = [];
        List<CertDataSetting> settings = [];
        List<CertDataGroupIP> ips = [];
        int nRemaining = msg.UnreadSize;
        if (!CertList.Read(msg, ref nRemaining, groups) || !CertList.Read(msg, ref nRemaining, settings)
            || !CertList.Read(msg, ref nRemaining, ips))
        {
            return false;
        }
        lock (s_sync)
        {
            FreeAll();
            return BuildPrivilegedIPMaps(groups, settings, ips);
        }
    }

    public static bool ContainsIP(byte byGroupId, uint dwIP)
    {
        lock (s_sync)
            return s_privIP.TryGetValue(byGroupId, out HashSet<uint>? set) && set.Contains(dwIP);
    }

    // Value of the setting with the name (case-insensitive), 0 without one.
    public static uint GetSettingValue(string name)
    {
        lock (s_sync)
        {
            if (s_settings == null)
                return 0;
            foreach (CertDataSetting setting in s_settings)
            {
                if (Ansi.EqualsNoCase(setting.Name, name))
                    return setting.Value;
            }
            return 0;
        }
    }

    // CertData_FindSettingLocked: the setting with the ID (its first field).
    public static CertDataSetting? FindSetting(uint dwId)
    {
        lock (s_sync)
            return s_settingMap.GetValueOrDefault(dwId);
    }

    // CertData_FindGroupLocked
    public static CertDataGroup? FindGroup(byte byId)
    {
        lock (s_sync)
            return s_groupMap.GetValueOrDefault(byId);
    }

    public static uint GetIgnoreShardMaxUserValue() => GetSettingValue("Ignore_Shard_MaxUser");
}
