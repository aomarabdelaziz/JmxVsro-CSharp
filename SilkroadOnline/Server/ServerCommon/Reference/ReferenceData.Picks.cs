using JmxVsro.ServerCommon.Util;

namespace JmxVsro.ServerCommon.Reference;

// The random picks of the game server's part of RefInstanceGenerator.cpp (ServerCommon): the trap
// monsters (sub_6BC0E0) and the event items (sub_6BC3B0) the quest scripts draw through
// Quest::CGameServer slots 44 .. 46. Their lists are built by PostProcessObjCommon
// (ReferenceData.Objects.cs).
public sealed partial class ReferenceData
{
    /// <summary>
    /// CReferenceData::PickTrapMonster (sub_6BC0E0, RefInstanceGenerator.cpp:99): a random monster
    /// of m_mapTrapMonster[<paramref name="strKey"/>] (rand() % count), null when the list is empty
    /// (an unknown key has none). <paramref name="rand"/> is the game's rand() (0 .. 0x7FFF); it is
    /// drawn only for a list that is not empty.
    /// </summary>
    /// <remarks>
    /// Deviation: the original's operator[] inserts an empty list for an unknown key; the lookup
    /// here leaves the map as it is (the answer is the same). The order of a list follows the
    /// build's walk of the objects (insertion order here, the hash order in the original), so the
    /// same rand() can name another monster than the original.
    /// </remarks>
    public RefObjCommon? PickTrapMonster(string strKey, Func<int> rand)
    {
        if (!_trapMonsters.TryGetValue(strKey, out List<RefObjCommon>? list) || list.Count == 0)
            return null;
        int nCount = list.Count;
        uint nIndex = unchecked((uint)(rand() % nCount));
        return list[(int)nIndex];
    }

    /// <summary>
    /// CReferenceData::PickEventItem (sub_6BC3B0, RefInstanceGenerator.cpp:111): kind 0 .. 3 takes
    /// m_map9CC / m_map9D8 / m_map9E4 / m_map9F0 (another kind asserts: null). Kind 0 looks at
    /// the key only; kinds 1 .. 3 step the key down until a key has items (key 0 without any:
    /// null). A random item of the list found (rand() % count), null without one.
    /// </summary>
    /// <remarks>
    /// As the C++ port, the keys are looked up without inserting (the binary's operator[] inserts
    /// every key it looks at). The order of a list follows the build's walk of the objects (see
    /// <see cref="PickTrapMonster"/>).
    /// </remarks>
    public RefObjCommon? PickEventItem(int nKey, byte byKind, Func<int> rand)
    {
        if (byKind > 3)
        {
            ServerCommonDiagnostics.AssertFail("CReferenceData::PickEventItem: kind " + byKind);
            return null;
        }
        SortedDictionary<uint, List<RefObjCommon>> map = _eventItems[byKind];
        List<RefObjCommon>? list;
        for (;;)
        {
            list = map.GetValueOrDefault(unchecked((uint)nKey));
            if (byKind == 0 || (list != null && list.Count != 0))
                break;
            if (nKey == 0)
                return null;
            nKey = unchecked(nKey - 1);
        }
        if (list == null || list.Count == 0)
            return null;
        uint nIndex = unchecked((uint)rand()) % (uint)list.Count;
        return list[(int)nIndex];
    }
}
