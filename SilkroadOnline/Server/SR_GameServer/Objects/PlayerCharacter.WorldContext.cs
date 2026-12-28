using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Shard;
using JmxVsro.GameServer.Util;
using JmxVsro.GameServer.World;

namespace JmxVsro.GameServer.Objects;

// The instance world part of the player's world context (GameWorldContextEX, GameWorldContextEX.cpp:
// the _CharInstanceWorldData records of the player, the active one, and its save).

public sealed partial class PlayerCharacter
{
    private readonly List<CharInstanceGameWorldData> _instanceData = [];

    /// <summary>+2C m_vecInstanceData: the _CharInstanceWorldData records of the player.</summary>
    public IReadOnlyList<CharInstanceGameWorldData> GameWorldData => _instanceData;

    /// <summary>
    /// +3C m_pActiveData: the record of the instance the player is in (an activated record whose
    /// layer is open), null outside one.
    /// </summary>
    public CharInstanceGameWorldData? ActiveInstanceData { get; private set; }

    /// <summary>
    /// GameWorldContextEX::AddInstanceData (sub_484290; CGObjPC::vf212): the records are taken; an
    /// activated record whose layer is open (<see cref="GameWorldManager.IsInstanceDataOpen"/>)
    /// becomes the active one. Without the worlds (a player made without a game) none is.
    /// </summary>
    public void AddInstanceData(GameWorldManager? worlds, List<CharInstanceGameWorldData> list)
    {
        foreach (CharInstanceGameWorldData data in list)
        {
            if (worlds != null && worlds.IsInstanceDataOpen(data) && data.IsActivated == 1)
                ActiveInstanceData = data;
            _instanceData.Add(data);
        }
        list.Clear();
    }

    /// <summary>GameWorldContextEX::FindInstanceData (sub_4844B0): the record of the world, null without one.</summary>
    public CharInstanceGameWorldData? FindInstanceData(ushort wWorldID)
    {
        foreach (CharInstanceGameWorldData data in _instanceData)
        {
            if (unchecked((uint)data.WorldID) == wWorldID)
                return data;
        }
        return null;
    }

    /// <summary>
    /// GameWorldContextEX::RemoveInstanceData (sub_484500; CWicket::vf08): the record of the world
    /// goes back to its table (the active one stops being active); false without one.
    /// </summary>
    public bool RemoveInstanceData(ushort wWorldID)
    {
        for (int i = 0; i < _instanceData.Count; ++i)
        {
            CharInstanceGameWorldData data = _instanceData[i];
            if (unchecked((uint)data.WorldID) != wWorldID)
                continue;
            if (ReferenceEquals(data, ActiveInstanceData))
                ActiveInstanceData = null;
            Free(data);
            _instanceData.RemoveAt(i);
            return true;
        }
        return false;
    }

    /// <summary>GameWorldContextEX::ReleaseInstanceData (sub_484610): every record back to its table; none is active.</summary>
    private void ReleaseInstanceData()
    {
        FreeAll(_instanceData);
        ActiveInstanceData = null;
    }

    /// <summary>
    /// GameWorldContextEX::FindLastEnteredInstanceData (sub_484710): the record entered last (the
    /// first of the latest LastEnterTime), null without one.
    /// </summary>
    public CharInstanceGameWorldData? FindLastEnteredInstanceData()
    {
        CharInstanceGameWorldData? last = null;
        foreach (CharInstanceGameWorldData data in _instanceData)
        {
            last ??= data;
            if (Later(data.LastEnterTime, last.LastEnterTime))
                last = data;
        }
        return last;
    }

    // CDateTime(a) - CDateTime(b) > 0, compared field by field (a zero time is not a valid DateTime).
    private static bool Later(in JmxVsro.BSLib.DB.DBTimestamp a, in JmxVsro.BSLib.DB.DBTimestamp b) =>
        (a.Year, a.Month, a.Day, a.Hour, a.Minute, a.Second).CompareTo((b.Year, b.Month, b.Day, b.Hour, b.Minute, b.Second)) > 0;

    /// <summary>
    /// GameWorldContextEX::CollectSaveQuery (sub_484300; CGObjPC::BackupDB part 0x200): the
    /// player's region and position (as integers) into the active record (dirty group 3), its
    /// UPDATE statement into the list. Nothing outside an instance.
    /// </summary>
    private void CollectInstanceWorldUpdate(List<string> queries)
    {
        if (ActiveInstanceData is not { } data)
            return;
        if (unchecked((ushort)data.WorldID) >= 0xFFFF)
            Diagnostics.AssertFail("GameWorldContextEX::CollectSaveQuery: world 0xFFFF");
        data.RegionID = unchecked((short)Place.Region.Value);
        data.PosX = (int)Place.Position.X;
        data.PosY = (int)Place.Position.Y;
        data.PosZ = (int)Place.Position.Z;
        if (data.BuildUpdate(out string sql, -1) == 1 && sql.Length != 0)
            queries.Add(sql);
    }
}
