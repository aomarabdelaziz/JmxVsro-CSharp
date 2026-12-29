using JmxVsro.ServerFramework;

namespace JmxVsro.ServerCommon.Shard;

/// <summary>
/// The GM levels (CGMLevelManager, ServerCommon\GMLevelManager.cpp; SR_ShardManager static object
/// 0x89bd14, g_pGMLevelManager 0x8a894c): the certification IP groups "SR_GM_Lvl1".."SR_GM_Lvl6"
/// and the level each GM command needs. The shard manager creates one instance and calls
/// <see cref="Init"/> (CShardManager::vf11).
/// </summary>
/// <remarks>
/// Deviation: the original is a static object registered in g_pGMLevelManager (its constructor
/// asserts a second instance); here the owner keeps the instance. The certification lookups
/// default to <see cref="CertData"/> and can be replaced (tests). The game server's
/// HasCommandLevel (SR_GameServer\CmdSrcNet.cpp) is <see cref="HasCommandLevel"/>.
/// </remarks>
public sealed class GMLevelManager
{
    /// <summary>The certification settings of the IP groups of the levels 1..6.</summary>
    public static readonly string[] GroupSettingNames =
    [
        "SR_GM_Lvl1", "SR_GM_Lvl2", "SR_GM_Lvl3", "SR_GM_Lvl4", "SR_GM_Lvl5", "SR_GM_Lvl6",
    ];

    // The command levels in the order of the original inserts (command 38 twice; the second
    // insert changes nothing).
    private static readonly (ushort Command, byte Level)[] s_commandLevels =
    [
        (1, 2), (2, 1), (3, 2), (4, 2), (5, 2), (6, 2), (7, 5), (8, 1),
        (9, 2), (10, 2), (11, 3), (12, 5), (13, 2), (14, 1), (15, 1), (16, 1),
        (17, 2), (18, 2), (20, 2), (19, 1), (32, 5), (33, 5), (21, 2), (22, 2),
        (25, 2), (26, 2), (27, 5), (29, 5), (28, 5), (30, 5), (31, 5), (48, 1),
        (50, 1), (42, 2), (43, 2), (38, 1), (55, 1), (38, 1),
    ];

    private readonly Func<string, uint> _getSettingValue;
    private readonly Func<byte, uint, bool> _containsIP;

    /// <summary>
    /// CGMLevelManager::StaticInit (0x61b880). <paramref name="getSettingValue"/> defaults to
    /// <see cref="CertData.GetSettingValue"/> (CertData_GetSettingValue), <paramref name="containsIP"/>
    /// (group ID, address) to <see cref="CertData.ContainsIP"/> (PrivIPMap_ContainsIP).
    /// </summary>
    public GMLevelManager(Func<string, uint>? getSettingValue = null, Func<byte, uint, bool>? containsIP = null)
    {
        _getSettingValue = getSettingValue ?? CertData.GetSettingValue;
        _containsIP = containsIP ?? CertData.ContainsIP;
    }

    /// <summary>+00 m_adwIPGroup: the values of SR_GM_Lvl1..6.</summary>
    public uint[] IPGroups { get; } = new uint[6];

    /// <summary>+18 m_mapCommandLevel: GM command ID -> level.</summary>
    public Dictionary<ushort, byte> CommandLevels { get; } = [];

    /// <summary>0x61b9a0 (CShardManager::vf11): the IP groups and the command table (an existing entry is kept, like std::map::insert).</summary>
    public void Init()
    {
        for (int i = 0; i < 6; ++i)
            IPGroups[i] = _getSettingValue(GroupSettingNames[i]);
        foreach ((ushort wCommand, byte byLevel) in s_commandLevels)
            CommandLevels.TryAdd(wCommand, byLevel);
    }

    /// <summary>
    /// 0x61be30: the highest level N (6..1) whose SR_GM_LvlN value is in the privileged-IP group
    /// with the low byte of <paramref name="dwIP"/> as its ID, 0 for none. (The original passes its
    /// argument as the group key and the setting value as the address looked up.)
    /// </summary>
    public byte FindGMLevelByIP(uint dwIP)
    {
        for (int i = 5; i >= 0; --i)
        {
            if (_containsIP((byte)dwIP, IPGroups[i]))
                return (byte)(i + 1);
        }
        return 0;
    }

    /// <summary>CGMLevelManager_HasGMLevelForIP (0x61be20).</summary>
    public bool HasGMLevelForIP(uint dwIP) => FindGMLevelByIP(dwIP) != 0;

    /// <summary>
    /// CGMLevelManager::HasCommandLevel (0x82a070, game server only; CCmdSrcNet::HasGMPermission,
    /// CGObjPC::vf397): false for a GM command without a level in the table, else the level of
    /// <paramref name="bySecLevel"/> (<see cref="FindGMLevelByIP"/>) reaches the command's.
    /// </summary>
    public bool HasCommandLevel(ushort wCommand, byte bySecLevel) =>
        CommandLevels.TryGetValue(wCommand, out byte byLevel) && FindGMLevelByIP(bySecLevel) >= byLevel;
}
