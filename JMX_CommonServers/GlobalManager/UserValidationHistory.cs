using OpenVSRO.ServerFramework;

namespace OpenVSRO.GlobalManager;

// Failed user validations (login, IBUV and MOTP checks reported by the GatewayServers with
// 0x6111). An account that fails a check as often as the check's tolerance gets an automated
// punishment (through the service manager); 0x6112 forgets the failures of an account, and the
// history is cleared when the day of the week changes (main process timer).
public sealed class UserValidationHistoryMgr
{
    public const int CheckLogin = 0;
    public const int CheckIBUV = 1;
    public const int CheckMOTP = 2;
    public const int CheckCount = 3;

    // The settings of one check.
    public sealed class Config
    {
        public uint Tolerance;          // failures that are punished
        public uint BlockTimeMin;
        public string Guide = string.Empty;
        public string Description = string.Empty;
    }

    public static readonly UserValidationHistoryMgr Instance = new();

    public ServiceManagerProcess? SM;
    public string Punisher = "AutomatedPunisher";
    public readonly Config[] Configs = [new(), new(), new()];
    public DateTime LastCheck = DateTime.Now;
    // Failures by account, for every check.
    public readonly SortedDictionary<string, uint>[] Maps =
        [new(StringComparer.Ordinal), new(StringComparer.Ordinal), new(StringComparer.Ordinal)];

    // Punisher "AutomatedPunisher", every check tolerance 3, 10 minutes, "PunishmentGuide" /
    // "PunishmentDesc".
    public UserValidationHistoryMgr()
    {
        for (int i = 0; i < CheckCount; ++i)
            SetConfig(i, "PunishmentGuide", "PunishmentDesc", 3, 10);
    }

    // The service manager of the automated punishments and the punisher's name.
    public bool SetPunisher(ServiceManagerProcess sm, string name)
    {
        SM = sm;
        Punisher = name;
        return true;
    }

    public void SetConfig(int nCheck, string guide, string description, uint dwTolerance, uint dwBlockTimeMin)
    {
        Config config = Configs[nCheck];
        config.Tolerance = dwTolerance;
        config.BlockTimeMin = dwBlockTimeMin;
        config.Guide = guide;
        config.Description = description;
    }

    // The automated punishment of the account for the check.
    public bool Punish(int nCheck, string userId)
    {
        Config config = Configs[nCheck];
        return SM?.RegisterAutomatedPunishment(userId, Punisher, config.Guide, config.Description, config.BlockTimeMin) ?? false;
    }

    // 0x6111: counts a failure of the account in the check; count gets the failures. When the
    // tolerance is reached (not on the first failure) the account is punished and its history
    // of the check removed: true.
    public bool RecordFailure(string userId, int nCheck, out uint dwCount)
    {
        SortedDictionary<string, uint> map = Maps[nCheck];
        if (!map.TryGetValue(userId, out uint dwOld))
        {
            map[userId] = 1;
            dwCount = 1;
            return false;
        }
        dwCount = dwOld + 1;
        if (dwCount < Configs[nCheck].Tolerance)
        {
            map[userId] = dwCount;
            return false;
        }
        Punish(nCheck, userId);
        map.Remove(userId);
        return true;
    }

    // 0x6112: removes the account from the history of every check.
    public void Clear(string userId)
    {
        foreach (SortedDictionary<string, uint> map in Maps)
            map.Remove(userId);
    }

    // Timer: clears the history when the day of the week has changed.
    public void CheckDay()
    {
        DateTime now = DateTime.Now;
        if (LastCheck.DayOfWeek != now.DayOfWeek)
        {
            ClearAll();
            Log.Printf(0, "UserValidationHistoryMgr processed Expire history!!");
        }
        LastCheck = now;
    }

    public void ClearAll()
    {
        foreach (SortedDictionary<string, uint> map in Maps)
            map.Clear();
    }
}
