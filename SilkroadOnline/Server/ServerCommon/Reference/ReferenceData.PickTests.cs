namespace JmxVsro.ServerCommon.Reference;

// The test adders of the lists of the random picks (ReferenceData.Picks.cs).
public sealed partial class ReferenceData
{
    /// <summary>Adds a monster to m_mapTrapMonster[<paramref name="strKind"/>] (tests).</summary>
    internal void AddTestTrapMonster(string strKind, RefObjCommon obj)
    {
        if (!_trapMonsters.TryGetValue(strKind, out List<RefObjCommon>? list))
        {
            list = [];
            _trapMonsters.Add(strKind, list);
        }
        list.Add(obj);
    }

    /// <summary>Adds an item to event item list <paramref name="nMap"/> (0 .. 3) under the key (tests).</summary>
    internal void AddTestEventItem(int nMap, uint dwKey, RefObjCommon obj)
    {
        if (!_eventItems[nMap].TryGetValue(dwKey, out List<RefObjCommon>? list))
        {
            list = [];
            _eventItems[nMap].Add(dwKey, list);
        }
        list.Add(obj);
    }
}
