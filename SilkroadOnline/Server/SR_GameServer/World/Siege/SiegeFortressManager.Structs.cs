using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.World.Siege;

// The fortress points of the reference teleports (CReferenceData::PickFortressStruct).
public sealed partial class SiegeFortressManager
{
    /// <summary>
    /// CReferenceData::PickFortressStruct (sub_51D260, the teleport map +0xB8): the teleports in ID
    /// order whose associated object (+30) is a fortress structure: mode 1 TypeID 4-1-1-1 (with
    /// <paramref name="wValue"/> 1 also GenWorldID (+48) 1 and the fortress of the object's
    /// AssocFile[4] (+0x164, CReferenceData::FindFortressID) <paramref name="dwFortressID"/>; else
    /// GenWorldID <paramref name="wValue"/>), mode 2 TypeID 4-1-1-2 with GenWorldID
    /// <paramref name="wValue"/>; another mode asserts (null). One of them at random
    /// (rand() % count, the count as a BYTE); null without one.
    /// </summary>
    public static RefTeleport? PickFortressStruct(ReferenceData refData, ushort wValue, byte byMode, uint dwFortressID)
    {
        List<RefTeleport> found = [];
        foreach (uint dwID in refData.Teleports.Keys.Order())
        {
            RefTeleport teleport = refData.Teleports[dwID];
            RefObjCommon? refObj = teleport.AssocRefObj;
            bool bMatch;
            if (byMode == 1)
            {
                if (refObj == null)
                    continue;
                if (wValue == 1)
                {
                    uint dwFortress = FindFortressID(refData, refObj.AssocFile.Count > 4 ? refObj.AssocFile[4] : string.Empty);
                    bMatch = RefTypeID.Is(refObj.TypeID, 0, 4, 1, 1, 1) && teleport.GenWorldID == 1 && dwFortressID == dwFortress;
                }
                else
                {
                    bMatch = RefTypeID.Is(refObj.TypeID, 0, 4, 1, 1, 1) && teleport.GenWorldID == wValue;
                }
            }
            else if (byMode == 2)
            {
                if (refObj == null)
                    continue;
                bMatch = RefTypeID.Is(refObj.TypeID, 0, 4, 1, 1, 2) && teleport.GenWorldID == wValue;
            }
            else
            {
                Util.Diagnostics.AssertFail("CReferenceData::PickFortressStruct: mode " + byMode);
                return null;
            }
            if (bMatch)
                found.Add(teleport);
        }
        byte byFound = unchecked((byte)found.Count);
        if (found.Count == 0 || byFound == 0)
            return null;
        byte byIndex = (byte)(Random.Shared.Next(0x8000) % byFound);
        return found[byIndex];
    }
}
