using System.Numerics;
using JmxVsro.BSNet;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Siege;
using JmxVsro.GameServer.Social.Guilds;
using JmxVsro.GameServer.Util;
using JmxVsro.GameServer.World.Siege;
using JmxVsro.NavMesh;
using JmxVsro.ServerCommon.Guilds;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Items.Consumables;

// The siege items of the scrolls (GItemExpendable.cpp, CGItemExpendable::UseSummonOrScroll
// TypeID4 6 .. 9 and 11: SummonSiegeGuard, UseFortressStructItem with BuildFortressStruct /
// UpgradeFortressStruct, SummonSiegeObject, SummonSiegeMonster) and their helpers
// (ReadSiegeTarget, CheckSiegeAuthority, CheckSiegeTarget, IsInRange, FindParamObj).
public static partial class ItemUse
{
    /// <summary>The target of a siege guard / object item (SIEGE_ITEM_TARGET): fortress ID, region, position.</summary>
    private readonly record struct SiegeItemTarget(uint FortressID, ushort Region, Vector3 Position);

    /// <summary>CGItemExpendable::ReadSiegeTarget: {DWORD fortress ID, WORD region, float x, y, z}.</summary>
    private static SiegeItemTarget ReadSiegeTarget(Msg msg)
    {
        uint dwFortressID = msg.ReadUInt32();
        ushort wRegion = msg.ReadUInt16();
        float x = BitConverter.UInt32BitsToSingle(msg.ReadUInt32());
        float y = BitConverter.UInt32BitsToSingle(msg.ReadUInt32());
        float z = BitConverter.UInt32BitsToSingle(msg.ReadUInt32());
        return new SiegeItemTarget(dwFortressID, wRegion, new Vector3(x, y, z));
    }

    /// <summary>
    /// CGItemExpendable::CheckSiegeAuthority: the player's guild (2 without one); mode 1 needs a
    /// fortress of the guild (0x18E5), mode 2 none (0x18E3); the guild member (2 without one); the
    /// member's siege authority must share a bit with the low byte of Params[4] (0x18E6).
    /// </summary>
    private static bool CheckSiegeAuthority(Game game, PlayerCharacter player, byte byMode, RefObjItem refItem, ref ushort wResult)
    {
        if (player.Guild is not { } guild)
        {
            wResult = UseItemResult.Failed;
            return false;
        }
        if (byMode == 1)
        {
            if (!Guild.HasFortress(game, guild))
            {
                wResult = 0x18E5;
                return false;
            }
        }
        else if (byMode == 2)
        {
            if (Guild.HasFortress(game, guild))
            {
                wResult = 0x18E3;
                return false;
            }
        }
        if (guild.FindMember(player.CharID) is not GuildMember member)
        {
            wResult = UseItemResult.Failed;
            return false;
        }
        if ((unchecked((byte)refItem.Params[4].Param) & member.GetSiegeAuthority()) == 0)
        {
            wResult = 0x18E6;
            return false;
        }
        return true;
    }

    /// <summary>
    /// CGItemExpendable::IsInRange: the distance from the player to the position in the region is
    /// not over <paramref name="wRange"/>.
    /// </summary>
    private static bool IsInSiegeItemRange(PlayerCharacter player, Vector3 pos, ushort wRegion, ushort wRange)
    {
        Vector3 offset = RegionId.OffsetXZ(player.Place.Position, player.Place.Region, pos, (RegionId)wRegion);
        float fSquare = offset.Y * offset.Y + offset.X * offset.X + offset.Z * offset.Z;
        double dDistance = Math.Sqrt(fSquare);
        return !((double)(int)wRange < dDistance);
    }

    /// <summary>
    /// CGItemExpendable::CheckSiegeTarget (sub_49DC80 / sub_49E0B0): 0x18D8 out of the item's
    /// Range; 0x18D9 when the move from the player to the place (mode 0, 1) is refused or collides.
    /// </summary>
    private static bool CheckSiegeTarget(Game game, PlayerCharacter player, SiegeItemTarget target, RefObjItem refItem, ref ushort wResult)
    {
        if (!IsInSiegeItemRange(player, target.Position, target.Region, refItem.Range))
        {
            wResult = 0x18D8;
            return false;
        }
        NavPlace from = player.Place;
        NavPlace to = new((RegionId)target.Region, target.Position);
        NavMoveResult result = game.Map.Navigation.ResolveMove(0, 1, ref from, ref to);
        if ((result & NavMoveResult.Refused) != 0 || (result & NavMoveResult.Collided) != 0)
        {
            wResult = 0x18D9;
            return false;
        }
        return true;
    }

    /// <summary>
    /// CGItemExpendable::FindParamObj: the object of Params[0].Desc; null (5) for an empty or "xxx"
    /// name or an unknown one.
    /// </summary>
    private static RefObjCommon? FindParamObj(Game game, RefObjItem refItem, ref ushort wResult)
    {
        string strCodeName = refItem.Params[0].Desc ?? string.Empty;
        if (strCodeName.Length != 0)
        {
            if (string.Equals(strCodeName, "xxx", StringComparison.OrdinalIgnoreCase))
            {
                wResult = 5;
                return null;
            }
            if (game.RefData.FindRefObjByCodeName(strCodeName) is { } obj)
                return obj;
        }
        wResult = 5;
        return null;
    }

    /// <summary>
    /// CReferenceData::HasA0CValue (sub_4A2B00): a guard row of the fortress names the object.
    /// </summary>
    private static bool IsFortressGuard(ReferenceData refData, int nRefObjID, uint dwFortressID)
    {
        foreach (RefSiegeFortressGuard guard in refData.SiegeFortressGuards[unchecked((int)dwFortressID)])
        {
            if (guard.GuardRefObjID == nRefObjID)
                return true;
        }
        return false;
    }

    // The MaxHP (+0x19C) of a character object; another object has none.
    private static uint MaxHPOf(RefObjCommon obj) => obj is RefObjChar refChar ? unchecked((uint)refChar.MaxHP) : 0;

    /// <summary>
    /// CGItemExpendable::SummonSiegeGuard (TypeID4 6 and 7; the target of
    /// <see cref="ReadSiegeTarget"/>): no reference 2; TypeID4 6 needs a running siege (0x18E2,
    /// authority mode 0), 7 none (0x18EE, mode 1); the authority and the target; the object of
    /// Params[0] (5) must be a guard of the fortress (0x18E7); the guarder of Params[0] at the
    /// player's level (0x1811, logged); the fortress (0x18D7); for 7 the guards under MaxGuard
    /// (0x18EF). Then SpawnGuard of the guarder (its ID and MaxHP) at the target: 1.
    /// </summary>
    private static ushort SummonSiegeGuard(Game game, PlayerCharacter player, InventoryItem item, Msg msg, int nTID4)
    {
        SiegeItemTarget target = ReadSiegeTarget(msg);
        ushort wResult = UseItemResult.Ok;
        if (item.RefItem is not { } refItem)
            return UseItemResult.Failed;
        byte byMode;
        if (nTID4 == 6)
        {
            if (!game.Siege.IsSiegeRunning)
                return 0x18E2;
            byMode = 0;
        }
        else
        {
            if (game.Siege.IsSiegeRunning)
                return 0x18EE;
            byMode = 1;
        }
        if (!CheckSiegeAuthority(game, player, byMode, refItem, ref wResult))
            return wResult;
        if (!CheckSiegeTarget(game, player, target, refItem, ref wResult))
            return wResult;
        if (FindParamObj(game, refItem, ref wResult) is not { } obj)
            return wResult;
        if (!IsFortressGuard(game.RefData, obj.ID, target.FortressID))
            return 0x18E7;
        byte byLevel = player.Level;
        string strDesc = refItem.Params[0].Desc ?? string.Empty;
        // RefValueListMap_Get (sub_4A2CE0): the entry of the level, 1-based.
        IReadOnlyList<RefObjCommon?>? guarders = game.RefData.FindSiegeGuarders(strDesc);
        RefObjCommon? guarder = guarders != null && byLevel != 0 && byLevel <= guarders.Count ? guarders[byLevel - 1] : null;
        if (guarder == null)
        {
            Diagnostics.Log(0x2000001, $"Trying to summon unknown SiegeGuarder codename[{strDesc}] level[{byLevel}]");
            return 0x1811;
        }
        if (game.Siege.FindFortress(target.FortressID) is not { } fortress)
            return 0x18D7;
        if (nTID4 == 7 && fortress.CountGuards() >= (fortress.GetRef(game.Services.RefData)?.MaxGuard ?? 0))
            return 0x18EF;
        fortress.SpawnGuard(game, target.Position, player, player.GuildID, unchecked((uint)guarder.ID), MaxHPOf(guarder),
                            target.Region, 0.0f, player.Level);
        return wResult;
    }

    /// <summary>
    /// CGItemExpendable::SummonSiegeObject (TypeID4 9; the target of
    /// <see cref="ReadSiegeTarget"/>): no running siege 0x18E2; no reference 2; the authority
    /// (mode 0) and the target; the object of Params[0] (5); the fortress (0x18D7). Then
    /// SpawnGuard of the object (its ID and MaxHP) at the target: 1.
    /// </summary>
    private static ushort SummonSiegeObject(Game game, PlayerCharacter player, InventoryItem item, Msg msg)
    {
        SiegeItemTarget target = ReadSiegeTarget(msg);
        ushort wResult = UseItemResult.Ok;
        if (!game.Siege.IsSiegeRunning)
            return 0x18E2;
        if (item.RefItem is not { } refItem)
            return UseItemResult.Failed;
        if (!CheckSiegeAuthority(game, player, 0, refItem, ref wResult))
            return wResult;
        if (!CheckSiegeTarget(game, player, target, refItem, ref wResult))
            return wResult;
        if (FindParamObj(game, refItem, ref wResult) is not { } obj)
            return wResult;
        if (game.Siege.FindFortress(target.FortressID) is not { } fortress)
            return 0x18D7;
        fortress.SpawnGuard(game, target.Position, player, player.GuildID, unchecked((uint)obj.ID), MaxHPOf(obj),
                            target.Region, 0.0f, player.Level);
        return wResult;
    }

    /// <summary>
    /// CGItemExpendable::UseFortressStructItem (TypeID4 8; {DWORD fortress ID, DWORD spot ID}): no
    /// running siege 0x18E2; no spot or reference 2; the player farther than the item's Range from
    /// the spot's position 0x18D8; the spot's structure object (2). A barricade (1-2-5-6) needs
    /// authority mode 1 and builds (<see cref="BuildFortressStruct"/>); a 1-2-5-5 structure needs
    /// mode 2 and upgrades (<see cref="UpgradeFortressStruct"/>); another 0x18D6.
    /// </summary>
    /// <remarks>
    /// The spot's position is its zone (+0xDC, the navigation zone object); the original reads it
    /// without a check, the port asserts and answers 2 for a spot without one.
    /// </remarks>
    private static ushort UseFortressStructItem(Game game, PlayerCharacter player, InventoryItem item, Msg msg)
    {
        uint dwFortressID = msg.ReadUInt32();
        uint dwSpotID = msg.ReadUInt32();
        ushort wResult = UseItemResult.Ok;
        if (!game.Siege.IsSiegeRunning)
            return 0x18E2;
        RefEventZone? spot = game.RefData.EventZones.GetValueOrDefault(dwSpotID);
        RefObjItem? refItem = spot != null ? item.RefItem : null;
        if (spot == null || refItem == null)
            return UseItemResult.Failed;
        if (!EventZoneObject.GetPlace(game.Map.EventZoneObjects.GetValueOrDefault(spot.ID), out NavPlace spotPlace, out _))
        {
            Diagnostics.AssertFail("CGItemExpendable::UseFortressStructItem: spot without a zone " + dwSpotID);
            return UseItemResult.Failed;
        }
        if (!IsInSiegeItemRange(player, spotPlace.Position, spotPlace.Region.Value, refItem.Range))
            return 0x18D8;
        if (game.RefData.FindRefObjByCodeName(spot.ParamTexts[0] ?? string.Empty) is not { } obj)
            return UseItemResult.Failed;
        if (RefTypeID.Is(obj.TypeID, 1, 1, 2, 5, 6))
        {
            if (CheckSiegeAuthority(game, player, 1, refItem, ref wResult))
                wResult = BuildFortressStruct(game, player, dwFortressID, spot, obj, wResult);
            return wResult;
        }
        if (RefTypeID.Is(obj.TypeID, 1, 1, 2, 5, 5))
        {
            if (CheckSiegeAuthority(game, player, 2, refItem, ref wResult))
                wResult = UpgradeFortressStruct(game, player, dwFortressID, spot, obj, wResult);
            return wResult;
        }
        return 0x18D6;
    }

    /// <summary>
    /// CGItemExpendable::BuildFortressStruct: the spot's world must belong to the fortress
    /// (0x18D7); the fortress (0x18D7); the barricades under MaxBarricade (0x18EF); a barricade
    /// (1-2-5-6) on the spot 0x18F4. Then BuildStruct of the object (its ID and MaxHP) on the spot.
    /// </summary>
    private static ushort BuildFortressStruct(Game game, PlayerCharacter player, uint dwFortressID, RefEventZone spot, RefObjCommon obj, ushort wResult)
    {
        if (SiegeFortressManager.FindFortressIDOfWorld(game.RefData, spot.ParamTexts[1] ?? string.Empty) != dwFortressID)
            return 0x18D7;
        if (game.Siege.FindFortress(dwFortressID) is not { } fortress)
            return 0x18D7;
        if (fortress.CountBarricades() >= (fortress.GetRef(game.Services.RefData)?.MaxBarricade ?? 0))
            return 0x18EF;
        uint dwSpotID = spot.ID;
        if (fortress.FindStruct(dwSpotID) is { } existing && existing.IsSiegeStructOfType(6))
            return 0x18F4;
        fortress.BuildStruct(game, player, player.GuildID, dwSpotID, unchecked((uint)obj.ID), MaxHPOf(obj));
        return wResult;
    }

    /// <summary>
    /// CGItemExpendable::UpgradeFortressStruct: the spot's world must belong to the fortress
    /// (0x18D7); the fortress (0x18D7); a 1-2-5-5 structure of the player's guild 0x18E8; the
    /// structure on the spot (2); a structure of a level 0x18F1; its upgrade entry and the object of
    /// its first upgrade name (2); a guild of the fortress's alliance 0x18E3. Then the request
    /// (the player's guild, the spot, the next object's ID and MaxHP, state 0, MakeDate now) goes to
    /// AddRequest with 0.
    /// </summary>
    private static ushort UpgradeFortressStruct(Game game, PlayerCharacter player, uint dwFortressID, RefEventZone spot, RefObjCommon obj, ushort wResult)
    {
        ReferenceData refData = game.RefData;
        if (dwFortressID != SiegeFortressManager.FindFortressIDOfWorld(refData, spot.ParamTexts[1] ?? string.Empty))
            return 0x18D7;
        if (game.Siege.FindFortress(dwFortressID) is not { } fortress)
            return 0x18D7;
        if (fortress.HasType5StructOfGuild(player.GuildID))
            return 0x18E8;
        uint dwSpotID = spot.ID;
        if (fortress.FindStruct(dwSpotID) is not { } siegeStruct || siegeStruct.RefEventStructID != dwSpotID)
            return UseItemResult.Failed;
        if (siegeStruct.Level != 0)
            return 0x18F1;
        if (SiegeFortressManager.FindStructUpgrade(refData, siegeStruct.CodeName) is not { } upgrade)
            return UseItemResult.Failed;
        if (refData.FindRefObjByCodeName(upgrade.UpgradeStructNames[0]) is not { } next)
            return UseItemResult.Failed;
        if (fortress.IsAllianceGuild(game, player.GuildID))
            return 0x18E3;
        SiegeStructRequest request = new()
        {
            FortressID = dwFortressID,
            OwnerGuildID = player.GuildID,
            RefEventStructID = dwSpotID,
            RefObjID = unchecked((uint)next.ID),
            HP = unchecked((int)MaxHPOf(next)),
            State = 0,
            MakeDate = BSLib.DB.DBTimestamp.FromDateTime(game.LocalNow()),
        };
        fortress.AddRequest(game, player, request, 0);
        return wResult;
    }

    /// <summary>
    /// CGItemExpendable::SummonSiegeMonster (TypeID4 11): no reference 2; the authority (mode 1);
    /// Params[0] empty or "xxx" (asserted, logged, 5); the summon of its original object at the
    /// player's level 1 .. 110 (GetObjListValue; logged, 5) and its monster (logged, 5); Params[2]
    /// the time (1 a running siege 0x18E2, 2 none 0x18EE, other logged 5); Params[1] the place (1
    /// a siege world 0x18E1, 2 another world 0x18F3, other logged 5). Then the monster spawns at
    /// the player's place (rarity of its Rarity &amp; 0xF, the unique notice on; failed: logged, 5)
    /// and the char log 0xED of the item's name: 1.
    /// </summary>
    /// <remarks>
    /// The original's NULL owner and not-a-PC checks (5) cannot fail in the port, whose player is
    /// never null. A monster reference that is not a character object (the original passes the
    /// raw reference on) is reported as not found.
    /// </remarks>
    private static ushort SummonSiegeMonster(Game game, PlayerCharacter player, InventoryItem item)
    {
        ushort wResult = UseItemResult.Ok;
        if (item.RefItem is not { } refItem)
        {
            Diagnostics.AssertFail("CGItemExpendable::SummonSiegeMonster: no reference");
            return UseItemResult.Failed;
        }
        if (!CheckSiegeAuthority(game, player, 1, refItem, ref wResult))
            return wResult;
        string strCodeName = refItem.Params[0].Desc ?? string.Empty;
        if (strCodeName.Length == 0)
        {
            Diagnostics.AssertFail("CGItemExpendable::SummonSiegeMonster: no code name");
            Diagnostics.Log(0x2000001, "SiegeSummonMonster is NULL");
            return 5;
        }
        if (string.Equals(strCodeName, "xxx", StringComparison.OrdinalIgnoreCase))
        {
            Diagnostics.AssertFail("CGItemExpendable::SummonSiegeMonster: xxx");
            Diagnostics.Log(0x2000001, "Abnormal siege summon monster Original code name : xxx");
            return 5;
        }
        ReferenceData refData = game.RefData;
        byte byLevel = player.Level;
        // CReferenceData::GetObjListValue (sub_4A25C0): levels 1 .. 110, by the OrgObjID (+0xC) of the object.
        RefSiegeLvlSummonMonster? summon = null;
        if ((byte)(byLevel - 1) <= 0x6D && refData.FindRefObjByCodeName(strCodeName) is { } orgObj)
            summon = refData.FindSiegeSummonMonster(orgObj.OrgObjID, byLevel);
        if (summon == null)
        {
            Diagnostics.AssertFail("CGItemExpendable::SummonSiegeMonster: no summon");
            Diagnostics.Log(0x2000001, $"Not found RefsummonMonster. Item Owner Level : {byLevel}, SiegeSummonMonster Org CodeName : {strCodeName}");
            return 5;
        }
        if (refData.FindRefObj(summon.RefObjID) is not RefObjChar monster)
        {
            Diagnostics.AssertFail("CGItemExpendable::SummonSiegeMonster: no monster");
            Diagnostics.Log(0x2000001, $"Not found pRefSiegeSummonMonster. ObjID : {summon.RefObjID}, SiegeSummonMonster Org CodeName : {strCodeName}");
            return 5;
        }
        switch (refItem.Params[2].Param)                 // e_SISFPI_Time
        {
            case 0:
                break;
            case 1:
                if (!game.Siege.IsSiegeRunning)
                    return 0x18E2;
                break;
            case 2:
                if (game.Siege.IsSiegeRunning)
                    return 0x18EE;
                break;
            default:
                Diagnostics.AssertFail("CGItemExpendable::SummonSiegeMonster: e_SISFPI_Time");
                Diagnostics.Log(0x2000001, "Check FreeParam[ (2)e_SISFPI_Time ] of RefItem");
                return 5;
        }
        switch (refItem.Params[1].Param)                 // e_SISFPI_Place
        {
            case 0:
                break;
            case 1:
                if (!game.IsSiegeWorld(player.WorldID))
                    return 0x18E1;
                break;
            case 2:
                if (game.IsSiegeWorld(player.WorldID))
                    return 0x18F3;
                break;
            default:
                Diagnostics.AssertFail("CGItemExpendable::SummonSiegeMonster: e_SISFPI_Place");
                Diagnostics.Log(0x2000001, "Check FreeParam[ (1)e_SISFPI_Place ] of RefItem");
                return 5;
        }
        byte byRarity = (byte)(monster.Rarity & 0xF);
        if (game.SpawnMonster(player.Place, player.WorldID, player.LayerID, monster, null, null, 0.0f, 0.0f, byRarity,
                              out _, true) == null)
        {
            Diagnostics.AssertFail("CGItemExpendable::SummonSiegeMonster: spawn failed");
            Diagnostics.Log(0x2000001, $"Failed to SpawnNPC. It's Siege Summon Monster. RefObjID : {monster.ID}, CodeName : {monster.CodeName128}");
            return 5;
        }
        game.Services.Log.LogChar(refItem.ObjName128, player, 0xED, 0, 0);
        return wResult;
    }
}
