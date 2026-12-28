using JmxVsro.BSNet;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Siege;
using JmxVsro.GameServer.World.Siege;
using JmxVsro.NavMesh;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Items.Consumables;

// The siege skill items (GItemExpendable.cpp: CGItemExpendable::UseSiegeSkillOnEnemy slot 329,
// UseSiegeSkillOnStruct slot 330).
public static partial class ItemUse
{
    /// <summary>
    /// CGItemExpendable::UseSiegeSkillOnEnemy (slot 329; {DWORD target game ID}): the skill of
    /// Params[0] on an enemy of the siege. No siege running 0x18E2; no target 3; a siege object of
    /// type 2, a siege structure or an NPC 0x18ED; out of sight 0x18ED; riding 0x183E; a player, the
    /// owner of a COS or the owner guild of a siege object of the own guild or alliance 0x18EC;
    /// outside a siege world 0x18E1. Then the skill on the target (UseSkillOnTarget; refused: the
    /// result is kept): 1.
    /// </summary>
    /// <remarks>The original tests the sight with the flag 0; the port's CanSee has no flag.</remarks>
    private static ushort UseSiegeSkillOnEnemy(Game game, PlayerCharacter player, InventoryItem item, Msg msg, ushort wResult)
    {
        uint dwTargetID = msg.ReadUInt32();
        SiegeFortressManager siege = game.Siege;
        if (!siege.IsSiegeRunning)
            return 0x18E2;
        if (game.FindObject(dwTargetID) is not CharacterObject target)
            return 3;
        if (target.IsSiegeObjectOfType(2) || target.IsSiegeStruct || target.IsNpcNpc)
            return 0x18ED;
        if (!siege.CanSee(player, target))
            return 0x18ED;
        if (player.IsRiding)
            return 0x183E;
        if (target is PlayerCharacter other)
        {
            if (player.GuildID != 0 && other.GuildID == player.GuildID)
                return 0x18EC;
            if (player.AllianceID != 0 && player.AllianceID == other.AllianceID)
                return 0x18EC;
        }
        else if (target.IsCos)
        {
            PlayerCharacter? owner = (target as Objects.Cos.CosObject)?.Owner;
            if (player.GuildID != 0 && owner?.GuildID == player.GuildID)
                return 0x18EC;
            if (player.AllianceID != 0 && owner?.AllianceID == player.AllianceID)
                return 0x18EC;
        }
        else if (target is SiegeObject siegeObject && target.IsSiegeObject)
        {
            if (game.Guilds.FindGuild(siegeObject.OwnerGuildID) is { } guild)
            {
                if (siegeObject.OwnerGuildID == player.GuildID)
                    return 0x18EC;
                if (player.AllianceID != 0 && guild.AllianceIDChecked == player.AllianceID)
                    return 0x18EC;
            }
        }
        if (game.Worlds.FindWorld(player.WorldID) is not SiegeGameWorld)
            return 0x18E1;
        int nSkillID = item.RefItem?.Params[0].Param ?? 0;
        if (game.SkillEngine.UseSkillOnTarget(player, unchecked((uint)nSkillID), dwTargetID) == 0)
            return wResult;
        return UseItemResult.Ok;
    }

    /// <summary>
    /// CGItemExpendable::UseSiegeSkillOnStruct (slot 330; {DWORD target game ID}): the skill of
    /// Params[0] on a damaged structure of the own fortress within the item's Range. No siege
    /// running 0x18E2; no target 3; not a structure, a broken one (State bit 0) or one at full HP
    /// 0x18ED; outside a siege world 0x18E1; no fortress 3; a fortress owned by another guild
    /// 0x18E5; no reference 2; the member's siege authority without a bit of Params[4] 0x18E6; out
    /// of sight 0x18ED; farther than the Range 0x18EA. Then the skill on the target (refused: the
    /// result is kept): 1.
    /// </summary>
    /// <remarks>
    /// The original reads the guild member without checking the player's guild (asserted when
    /// missing); the port refuses a player without one with 0x18E6. The sight test as
    /// <see cref="UseSiegeSkillOnEnemy"/>.
    /// </remarks>
    private static ushort UseSiegeSkillOnStruct(Game game, PlayerCharacter player, InventoryItem item, Msg msg, ushort wResult)
    {
        uint dwTargetID = msg.ReadUInt32();
        SiegeFortressManager siege = game.Siege;
        if (!siege.IsSiegeRunning)
            return 0x18E2;
        if (game.FindObject(dwTargetID) is not CharacterObject target)
            return 3;
        if (target is not SiegeStructObject siegeStruct || !target.IsSiegeStruct || (siegeStruct.State & 1) != 0
            || target.MaxHP == target.CurHP)
            return 0x18ED;
        if (game.Worlds.FindWorld(player.WorldID) is not SiegeGameWorld)
            return 0x18E1;
        if (siege.FindFortress(siege.FortressIDOfWorld(player.WorldID)) is not { } fortress)
            return 3;
        if (fortress.GetOwnerGuild(game) is { } ownerGuild && ownerGuild.GetID() != player.GuildID)
            return 0x18E5;
        if (item.RefItem is not { } refItem)
            return UseItemResult.Failed;
        ServerCommon.Guilds.GuildMember? member = player.Guild?.FindMember(player.CharID);
        if (member == null)
            Util.Diagnostics.AssertFail("CGItemExpendable::UseSiegeSkillOnStruct: no guild member");
        if (member == null || (member.GetSiegeAuthority() & unchecked((byte)refItem.Params[4].Param)) == 0)
            return 0x18E6;
        if (!siege.CanSee(player, target))
            return 0x18ED;
        float fDistance = RegionId.OffsetXZ(player.Place.Position, player.Place.Region, target.Place.Position, target.Place.Region).Length();
        if (!((double)refItem.Range >= fDistance))
            return 0x18EA;
        if (game.SkillEngine.UseSkillOnTarget(player, unchecked((uint)refItem.Params[0].Param), dwTargetID) == 0)
            return wResult;
        return UseItemResult.Ok;
    }
}
