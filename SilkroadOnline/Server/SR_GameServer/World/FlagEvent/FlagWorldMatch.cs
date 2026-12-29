using System.Numerics;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.World.FlagEvent;

/// <summary>
/// FlagWorldTeamState (CFlagWorldMatch +0x94, 0x10 bytes; {1, 1, 0, 0} after the ctor): the flag
/// state of a team pole of a match.
/// </summary>
public sealed class FlagWorldTeamState
{
    /// <summary>+00 the pole kind (0 the waving pole, 1 the bare pole).</summary>
    public uint Dw00 = 1;
    /// <summary>+04 the take kind (1 a take, 0 a return).</summary>
    public uint Dw04 = 1;
    /// <summary>+08 the taker's JID.</summary>
    public uint Dw08;
    /// <summary>+0C the tick the take ends, 0 without one.</summary>
    public uint Dw0C;
}

/// <summary>
/// CFlagWorldMatch (TriggeredActor.cpp; 0xC8 bytes; ctor sub_644380): one layer of the flag world
/// (INS_EVENT_RANDOMMATCH); the key of the manager's map is its world / layer DWORD.
/// </summary>
public sealed class FlagWorldMatch
{
    private readonly List<uint> _members = [];                      // +10 m_listMember
    private readonly SortedDictionary<uint, byte> _teams = [];      // +1C m_mapTeam
    private readonly SortedDictionary<uint, uint> _respawns = [];   // +28 m_map28
    private readonly GameObject?[] _teamObjects = new GameObject?[3]; // +38 m_apTeamObj

    /// <summary>+00 two scores (one per team).</summary>
    public uint[] Scores { get; } = new uint[2];
    /// <summary>+34 the world (1 after the ctor).</summary>
    public ushort WorldID { get; set; } = 1;
    /// <summary>+36 the layer (1 after the ctor).</summary>
    public ushort LayerID { get; set; } = 1;
    /// <summary>+8C the level class of the event monsters (the 0x34B1 kind 1, at most 6).</summary>
    public byte LevelClass { get; set; }
    /// <summary>+90 the JID of the player that holds the flag.</summary>
    public uint HolderJID { get; private set; }
    /// <summary>+94 the state of the three team poles.</summary>
    public FlagWorldTeamState[] States { get; } = [new(), new(), new()];
    /// <summary>+C4 the tick the holder took the flag (0 without one).</summary>
    public uint HoldTick { get; set; }
    /// <summary>The world / layer DWORD.</summary>
    public uint WorldKey => WorldID | (uint)LayerID << 16;
    /// <summary>+10 the members (JIDs).</summary>
    public IReadOnlyList<uint> Members => _members;
    /// <summary>+1C the team of each JID.</summary>
    public IReadOnlyDictionary<uint, byte> Teams => _teams;
    /// <summary>+28 the revival tick of each JID.</summary>
    public IReadOnlyDictionary<uint, uint> Respawns => _respawns;

    /// <summary>sub_644580: the pole object of the team.</summary>
    public GameObject? GetTeamObject(int nTeam) => _teamObjects[nTeam];

    /// <summary>sub_644590: the pole object of the team. Returns the match.</summary>
    public FlagWorldMatch SetTeamObject(int nTeam, GameObject? obj)
    {
        _teamObjects[nTeam] = obj;
        return this;
    }

    /// <summary>sub_644A80: a player's JID leaves the revivals.</summary>
    public void RemovePlayer(GameObject? obj)
    {
        if (obj is PlayerCharacter pc)
            _respawns.Remove(pc.JID);
    }

    /// <summary>The revival of a JID ends (the walk of OnUpdate_FlagChecker keeps due entries; see there).</summary>
    internal void RemoveRespawn(uint dwJID) => _respawns.Remove(dwJID);

    /// <summary>sub_644800: the JID joins the members; asserted when it is there already.</summary>
    public void AddMember(uint dwJID)
    {
        if (_members.Contains(dwJID))
        {
            Diagnostics.AssertFail("CFlagWorldMatch::AddMember " + dwJID);
            return;
        }
        _members.Add(dwJID);
    }

    /// <summary>sub_644880: the JID leaves the members.</summary>
    public void RemoveMember(uint dwJID) => _members.Remove(dwJID);

    /// <summary>sub_6448E0: the team of the JID (an existing entry stays).</summary>
    public void SetTeamOfJID(uint dwJID, byte byTeam) => _teams.TryAdd(dwJID, byTeam);

    /// <summary>sub_644910: the team of the JID, 0xFF without one.</summary>
    public byte GetTeamOfJID(uint dwJID) => _teams.TryGetValue(dwJID, out byte byTeam) ? byTeam : (byte)0xFF;

    /// <summary>sub_644970: the JID of the player that holds the flag. Returns the match.</summary>
    public FlagWorldMatch SetHolderJID(uint dwJID)
    {
        HolderJID = dwJID;
        return this;
    }

    /// <summary>
    /// sub_644980: a player in the match's world / layer without a revival entry gets one (now +
    /// 30000) and 0x34B1 {0xFF, 0x0D}.
    /// </summary>
    public void OnMemberResurrect(GameObject obj, uint dwNow)
    {
        if (obj is not PlayerCharacter pc)
            return;
        if (FlagWorldManager.WorldKeyOf(pc) != WorldKey || _respawns.ContainsKey(pc.JID))
            return;
        _respawns.Add(pc.JID, unchecked(dwNow + 30000));
        FlagWorldManager.SendNotice(pc, 0x0D);
    }

    /// <summary>
    /// sub_644690: the code name of the event monster of the level class: 0 / 1 MOB_EV_BEAR_25, 2
    /// MOB_EV_FOX_45, 3 MOB_EV_RAVEN_60, 4 MOB_EV_PENGUIN_75, 5 MOB_EV_KANGAROO_85, 6
    /// MOB_EV_JINN_95; another value asserts and gives MOB_EV_BEAR_25.
    /// </summary>
    public string GetEventMonsterCodeName()
    {
        switch (LevelClass)
        {
            case 0:
            case 1:
                return "MOB_EV_BEAR_25";
            case 2:
                return "MOB_EV_FOX_45";
            case 3:
                return "MOB_EV_RAVEN_60";
            case 4:
                return "MOB_EV_PENGUIN_75";
            case 5:
                return "MOB_EV_KANGAROO_85";
            case 6:
                return "MOB_EV_JINN_95";
            default:
                Diagnostics.AssertFail("CFlagWorldMatch::GetEventMonsterCodeName " + LevelClass);
                return "MOB_EV_BEAR_25";
        }
    }

    /// <summary>
    /// FlagWorldTeamSpot::SetForTeam (sub_6445A0): the spot of a team pole in region 0x8009: team 0
    /// (992, 0, -340), 1 (1578, 0, 202), 2 (339, 0, 198); another team asserts (region 0, origin).
    /// </summary>
    public static (ushort Region, Vector3 Position) GetTeamSpot(int nTeam)
    {
        switch (nTeam)
        {
            case 0:
                return (0x8009, new Vector3(992f, 0f, -340f));
            case 1:
                return (0x8009, new Vector3(1578f, 0f, 202f));
            case 2:
                return (0x8009, new Vector3(339f, 0f, 198f));
            default:
                Diagnostics.AssertFail("FlagWorldTeamSpot::SetForTeam " + nTeam);
                return (0, Vector3.Zero);
        }
    }
}
