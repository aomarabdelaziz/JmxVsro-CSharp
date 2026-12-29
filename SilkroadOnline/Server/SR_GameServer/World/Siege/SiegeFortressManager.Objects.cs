using JmxVsro.BSLib.DB;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Siege;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.World.Siege;

// The manager's callbacks of the siege objects and structures (SiegeFortressMgr.cpp chunk 94:
// sub_634F60, sub_635100, sub_635130, sub_634F90, sub_634FD0, sub_6352C0).
public sealed partial class SiegeFortressManager
{
    /// <summary>sub_634F60: PostStructRemove of the spot without a player when the fortress exists.</summary>
    public void Sub634F60(uint dwFortressID, uint dwRefEventStructID) =>
        FindFortress(dwFortressID)?.PostStructRemove(_game, dwRefEventStructID, null);

    /// <summary>sub_635100 (RemoveObject): PostObjectRemove of the object without a player when the fortress exists.</summary>
    public void RemoveObject(uint dwFortressID, uint dwObjectID) =>
        FindFortress(dwFortressID)?.PostObjectRemove(_game, dwObjectID, null);

    /// <summary>sub_635130 (SaveObject): PostObjectUpdate of the object; an unknown object asserts.</summary>
    public void SaveObject(uint dwFortressID, uint dwObjectID)
    {
        SiegeFortress? fortress = FindFortress(dwFortressID);
        if (fortress == null)
            return;
        SiegeObject? obj = fortress.FindObject(dwObjectID);
        if (obj != null)
            fortress.PostObjectUpdate(_game, obj);
        else
            Diagnostics.AssertFail("CSiegeFortressMgr::SaveObject: no object " + dwObjectID);
    }

    /// <summary>sub_634F90 (SaveStruct): PostStructUpdate of the spot's structure without a player and with the value 0.</summary>
    public void SaveStruct(uint dwFortressID, uint dwRefEventStructID)
    {
        SiegeFortress? fortress = FindFortress(dwFortressID);
        SiegeStructObject? obj = fortress?.FindStruct(dwRefEventStructID);
        if (obj != null)
            fortress!.PostStructUpdate(_game, null, obj, 0);
    }

    /// <summary>
    /// sub_634FD0: a destroyed structure of type 5 is replaced: the base structure of its upgrade
    /// entry (CReferenceData::FindA34ByName of its code name) becomes a request (no owner guild,
    /// HP 0, state 0, MakeDate now) that goes to AddRequest without a player and with the value 0.
    /// Nothing without the fortress, the structure, a structure of another type, the entry or the
    /// reference object.
    /// </summary>
    public void Sub634FD0(uint dwFortressID, uint dwRefEventStructID)
    {
        SiegeFortress? fortress = FindFortress(dwFortressID);
        SiegeStructObject? obj = fortress?.FindStruct(dwRefEventStructID);
        if (obj == null || !obj.IsSiegeStructOfType(5))
            return;
        RefSiegeStructUpgrade? upgrade = FindStructUpgrade(_game.RefData, obj.CodeName);
        if (upgrade == null)
            return;
        RefObjCommon? refObj = _game.RefData.FindRefObjByCodeName(upgrade.BaseStructCodeName);
        if (refObj == null)
            return;
        SiegeStructRequest request = new()
        {
            FortressID = dwFortressID,
            OwnerGuildID = 0,
            RefEventStructID = obj.RefEventStructID,
            RefObjID = unchecked((uint)refObj.ID),
            HP = 0,
            State = 0,
            MakeDate = DBTimestamp.FromDateTime(_game.LocalNow()),
        };
        fortress!.AddRequest(_game, null, request, 0);
    }

    /// <summary>
    /// sub_6352C0: the attacker's guild adds the damage to its stone state of the fortress
    /// (PostStoneStateUpdate) or, without one, gets a new stone state (PostStoneStateAdd). A
    /// missing fortress is asserted.
    /// </summary>
    public void Sub6352C0(uint dwFortressID, PlayerCharacter pc, int nDamage)
    {
        SiegeFortress? fortress = FindFortress(dwFortressID);
        if (fortress == null)
        {
            Diagnostics.AssertFail("CSiegeFortressMgr::Sub6352C0: no fortress " + dwFortressID);
            return;
        }
        var state = fortress.FindStoneState(pc.GuildID);
        if (state == null)
        {
            fortress.PostStoneStateAdd(_game, nDamage, pc);
            return;
        }
        state.AccumulateDamage += nDamage;
        fortress.PostStoneStateUpdate(_game, state);
    }

    /// <summary>sub_62ED60 (HasStruct): a fortress has a structure on the spot.</summary>
    public bool HasStruct(uint dwSpotID)
    {
        foreach (SiegeFortress fortress in _fortresses.Values)
        {
            if (fortress.FindStruct(dwSpotID) != null)
                return true;
        }
        return false;
    }

    /// <summary>sub_62EDF0 (HasActiveStruct): a fortress has a structure with a state (the WORD) on the spot.</summary>
    public bool HasActiveStruct(uint dwSpotID)
    {
        foreach (SiegeFortress fortress in _fortresses.Values)
        {
            if (fortress.FindStruct(dwSpotID) is { State: not 0 })
                return true;
        }
        return false;
    }

    /// <summary>CReferenceData::FindA34ByName: the structure upgrade entry whose StructName is the code name (the case ignored).</summary>
    internal static RefSiegeStructUpgrade? FindStructUpgrade(ReferenceData refData, string codeName)
    {
        IReadOnlyList<RefSiegeStructUpgrade> list = refData.SiegeStructUpgrades;
        for (int i = 0; i < list.Count; i++)
        {
            if (string.Equals(list[i].StructName, codeName, StringComparison.OrdinalIgnoreCase))
                return list[i];
        }
        return null;
    }
}
