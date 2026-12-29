using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Player;
using JmxVsro.GameServer.Skills;

namespace JmxVsro.GameServer.Commands;

/// <summary>
/// The skill and mastery withdrawals with a restoration item (GObjPC_MsgHandler.cpp:
/// OnSkillRestoreReq 0x7202, OnSkillRestore2Req 0x7203).
/// </summary>
public static class SkillWithdrawCommands
{
    /// <summary>MSG_SKILL_RESTORE_REQ: the withdrawal of a skill level.</summary>
    public const ushort MsgSkillRestoreReq = 0x7202;
    /// <summary>MSG_SKILL_RESTORE2_REQ: the withdrawal of a mastery level.</summary>
    public const ushort MsgSkillRestore2Req = 0x7203;

    /// <summary>SKILL_RESTORE_KIND_QSP: the QSP potion (gold and items, 80 % of the SP).</summary>
    public const uint RestoreKindQsp = 3;
    /// <summary>SKILL_RESTORE_KIND_MALL: the item mall and quest potions (items, every SP).</summary>
    public const uint RestoreKindMall = 6;

    /// <summary>Registers 0x7202 and 0x7203 in the player table.</summary>
    public static void Register(PlayerCommandTable table)
    {
        table.RegisterPlayer(MsgSkillRestoreReq, OnSkillRestoreRequest);
        table.RegisterPlayer(MsgSkillRestore2Req, OnSkillRestore2Request);
    }

    /// <summary>
    /// GetRestoreKind (GObjPC_MsgHandler.cpp:1289): 3 for ITEM_QSP_ALL_POTION_1_01, 6 for
    /// ITEM_MALL_SKILL_RESTORATION_POTION and ITEM_QNO_RM_OLDWOMAN_2_02, 0 for other items.
    /// </summary>
    /// <remarks>
    /// The original compares with CompareStringA (NORM_IGNORECASE | NORM_IGNOREKANATYPE); the
    /// code names are ASCII, so the port compares ignoring the case (ordinal).
    /// </remarks>
    public static uint GetRestoreKind(string codeName)
    {
        if (string.Equals(codeName, "ITEM_QSP_ALL_POTION_1_01", StringComparison.OrdinalIgnoreCase))
            return RestoreKindQsp;
        if (string.Equals(codeName, "ITEM_MALL_SKILL_RESTORATION_POTION", StringComparison.OrdinalIgnoreCase)
            || string.Equals(codeName, "ITEM_QNO_RM_OLDWOMAN_2_02", StringComparison.OrdinalIgnoreCase))
            return RestoreKindMall;
        return 0;
    }

    // The restoration item of the request: its code name, or null for an unknown object or another item.
    private static string? ReadRestoreItem(Game game, Msg msg, out uint dwValue, out byte byValue, out uint dwKind)
    {
        uint dwRefItemID = msg.ReadUInt32();
        dwValue = msg.ReadUInt32();
        byValue = msg.ReadByte();
        dwKind = 0;
        if (game.Services.RefData.FindRefObj(unchecked((int)dwRefItemID)) is not { } refObj)
            return null;
        dwKind = GetRestoreKind(refObj.CodeName128);
        return dwKind == 0 ? null : refObj.CodeName128;
    }

    /// <summary>
    /// CGObjPC::OnSkillRestoreReq (0x7202 {item ref ID, skill ID, level}): an unknown object or an
    /// item that is no restoration item is ignored; otherwise the skill is withdrawn to the level
    /// (<see cref="PlayerSkills.WithdrawSkill"/>, the restore kind as its flags); a result other than
    /// posted answers 0xB202 {2, result} (SendRestoreError).
    /// </summary>
    public static void OnSkillRestoreRequest(Game game, PlayerCharacter player, Msg msg)
    {
        if (ReadRestoreItem(game, msg, out uint dwSkillID, out byte byLevel, out uint dwKind) is not { } codeName)
            return;
        ushort wResult = player.Skills.WithdrawSkill(game, player, codeName, dwSkillID, byLevel, dwKind);
        if (wResult != PlayerSkills.WithdrawResult.Posted)
            player.SendError(SkillEngine.MsgWithdrawSkillAck, wResult);
    }

    /// <summary>
    /// CGObjPC::OnSkillRestore2Req (0x7203 {item ref ID, mastery ID, level}): as 0x7202 for a
    /// mastery (<see cref="PlayerSkills.WithdrawMastery"/>); posted notifies the relations
    /// (NOTIFY_SKILLS 0x20), otherwise 0xB203 {2, result}.
    /// </summary>
    public static void OnSkillRestore2Request(Game game, PlayerCharacter player, Msg msg)
    {
        if (ReadRestoreItem(game, msg, out uint dwMasteryID, out byte byLevel, out uint dwKind) is not { } codeName)
            return;
        ushort wResult = player.Skills.WithdrawMastery(game, player, dwKind, codeName, dwMasteryID, byLevel);
        if (wResult == PlayerSkills.WithdrawResult.Posted)
            player.NotifySkillsChanged();
        else
            player.SendError(SkillEngine.MsgWithdrawMasteryAck, wResult);
    }
}
