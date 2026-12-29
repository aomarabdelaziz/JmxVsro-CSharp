using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.World.Arena;

/// <summary>
/// CBattleArenaInfoOccupy (BattleArenaInfoOccupy.cpp; vftable 0xB058C4, 0x98 bytes): the occupy
/// arena. The players of each team standing in the occupy zone (m_strZoneName) are kept per team;
/// every third update the team members online get the two counts.
/// </summary>
/// <remarks>
/// The zone name is never set in the original (the constructor leaves it empty), and the caller
/// of slot 9 (<see cref="OnZoneEvent"/>) is not identified; the slot is ported for that caller.
/// </remarks>
public sealed class BattleArenaInfoOccupy(BattleArenaManager manager) : BattleArenaInfo(manager)
{
    private readonly List<uint>[] _occupants = [[], []];   // +60 m_alistOccupant
    private byte _updateCount;                              // +78 m_byUpdateCount

    /// <summary>+7C m_strZoneName: the occupy zone (code name); empty after the ctor.</summary>
    public string ZoneName { get; set; } = string.Empty;
    /// <summary>The occupants of a team (0 / 1).</summary>
    public IReadOnlyList<uint> Occupants(int nTeam) => _occupants[nTeam];

    /// <summary>
    /// CBattleArenaInfoOccupy::vf01 (0x663010): the update counter is reset; a missing game world
    /// only logs "Invalid RefGameWorld in InitMatchData() %d!!".
    /// </summary>
    public override void Initialize(Game game)
    {
        _updateCount = 0;
        if (GetGameWorldRef() == null)
            Diagnostics.Log(LogFlags.Fatal, $"Invalid RefGameWorld in InitMatchData() {WorldID}!!");
    }

    /// <summary>
    /// sub_663040: the JID joins the occupants of the team ("%d User Already in OccupyZone" when
    /// there; "Invalid Team index(%d) in BattleArena AddOccupy()" for a team above 1).
    /// </summary>
    public void AddOccupant(byte byTeam, uint dwJID)
    {
        if (byTeam > 1)
        {
            Diagnostics.Log(LogFlags.Fatal, $"Invalid Team index({byTeam}) in BattleArena AddOccupy()");
            return;
        }
        if (_occupants[byTeam].Contains(dwJID))
        {
            Diagnostics.Log(LogFlags.Fatal, $"{dwJID} User Already in OccupyZone");
            return;
        }
        _occupants[byTeam].Add(dwJID);
    }

    /// <summary>
    /// sub_6630F0: the JID leaves the occupants of the team ("%d User doesn't exist in OccupyZone"
    /// / "Invalid Team index(%d) in BattleArena RemoveOccupy()" otherwise).
    /// </summary>
    public void RemoveOccupant(byte byTeam, uint dwJID)
    {
        if (byTeam > 1)
        {
            Diagnostics.Log(LogFlags.Fatal, $"Invalid Team index({byTeam}) in BattleArena RemoveOccupy()");
            return;
        }
        if (!_occupants[byTeam].Remove(dwJID))
            Diagnostics.Log(LogFlags.Fatal, $"{dwJID} User doesn't exist in OccupyZone");
    }

    /// <summary>
    /// CBattleArenaInfoOccupy::vf04 (0x663180): the base update, then every third call 0x34D2
    /// {0xFF, 0x20, the occupant counts of team 0 and 1 (BYTE)} to every team member online.
    /// </summary>
    public override void Update(Game game)
    {
        base.Update(game);
        if (++_updateCount < 3)
            return;
        _updateCount = 0;
        foreach (uint dwJID in Teams.Keys)
        {
            if (game.FindPlayerByJID(dwJID) is not { } pc || pc.AllocClientMsg(MsgNotify) is not { } msg)
                continue;
            msg.WriteByte(0xFF);
            msg.WriteByte(0x20);
            msg.WriteByte(unchecked((byte)_occupants[0].Count));
            msg.WriteByte(unchecked((byte)_occupants[1].Count));
            pc.SendClientMsg(msg);
        }
    }

    /// <summary>
    /// CBattleArenaInfoOccupy::vf09 (0x6632A0): when the zone's code name equals the arena's zone
    /// (case ignored), the player enters (1) or leaves the occupants of his team.
    /// </summary>
    public override void OnZoneEvent(GameObject obj, string zoneCodeName, int nEnter)
    {
        if (obj is not PlayerCharacter pc)
            return;
        if (!string.Equals(zoneCodeName, ZoneName, StringComparison.OrdinalIgnoreCase))
            return;
        byte byTeam = GetTeam(pc.JID);
        if (nEnter == 1)
            AddOccupant(byTeam, pc.JID);
        else
            RemoveOccupant(byTeam, pc.JID);
    }
}
