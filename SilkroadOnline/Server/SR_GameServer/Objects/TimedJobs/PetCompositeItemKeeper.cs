using JmxVsro.GameServer.Objects.Cos;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Objects.TimedJobs;

/// <summary>
/// CTJ_CompositeItemKeeperForPet (TJ_CompositeItemKeeperForPet.cpp; pool 0xD15E..; category 5 of a
/// pet): the player's <see cref="CompositeItemKeeper"/> whose only work is the pet's character
/// status buff (<see cref="PetCharacterStatusBuff"/>, the record's Data1 'BCS1') and whose
/// statements are the pet's (slots 6 / 7).
/// </summary>
public sealed class PetCompositeItemKeeper(TimedJobClock clock) : CompositeItemKeeper(clock)
{
    /// <summary>
    /// CTJ_CompositeItemKeeperForPet::vf15: only the character status buff; any other kind asserts
    /// and gives null.
    /// </summary>
    protected override CompositeItemWork? CreateWork(int nKind)
    {
        if (nKind != WorkBuffCharStatus)
        {
            Diagnostics.AssertFail("CTJ_CompositeItemKeeperForPet::CreateWork: kind " + nKind);
            return null;
        }
        return new PetCharacterStatusBuff();
    }

    /// <summary>Slot 6 (sub_6600F0): the pet's insert statement.</summary>
    public override string? BuildInsertQuery() => BuildPetInsertQuery(this);

    /// <summary>Slot 7 (DB_Delete_TIMEDJOBFORPET_wrap, 0x660100): the pet's delete statement.</summary>
    public override string? BuildDeleteQuery() => BuildPetDeleteQuery(this);
}

/// <summary>
/// CBuffCharacterStatusForPet (BuffCharacterStatusForPet.cpp; vftable 0xB05460): the
/// <see cref="BuffCharacterStatus"/> of a pet's composite job. A record with Data2 1 is the
/// inventory extension of the pet: Data3 slots are added at the start and taken off at the end.
/// </summary>
public sealed class PetCharacterStatusBuff : BuffCharacterStatus
{
    /// <summary>The pet's inventory size notice (0x30C9 kind 2).</summary>
    public const byte NoticeInventorySize = 2;

    /// <summary>
    /// CBuffCharacterStatusForPet::vf01 (0x6601F0): CBuffCharacterStatus::OnStart (0x325C); for
    /// Data2 1 the pet's inventory grows by Data3 (CGStorage::SetSize of the BYTE sum) and the
    /// manager sends 0x30C9 {the pet's game ID, 2, the new size, then the slots from the old size
    /// to the new one (WriteRangeToPCData)}.
    /// </summary>
    public override void OnStart(Game game)
    {
        base.OnStart(game);
        if (Record.Data2 != 1 || Job!.Owner is not CosObject pet)
            return;
        Items.ItemStorage inventory = pet.Inventory;
        int nOldSize = inventory.Size;
        byte byAdd = unchecked((byte)Record.Data3);
        inventory.SetSize(unchecked((byte)(nOldSize + byAdd)));
        if (AllocMsg(CosObject.MsgCosNotice) is not { } msg)
            return;
        msg.WriteUInt32(pet.GameID).WriteByte(NoticeInventorySize).WriteByte(unchecked((byte)inventory.Size));
        ServerCommon.Util.ByteStream stream = new(0x1000);
        inventory.WriteRange(stream, nOldSize, inventory.Size, 1);
        msg.WriteBytes(stream.Data);
        SendMsg(msg);
    }

    /// <summary>
    /// CBuffCharacterStatusForPet::vf04 (0x660300): CBuffCharacterStatus::OnEnd (0x325E); for Data2
    /// 1 the pet's inventory size goes down: a size (BYTE) not above Data3 (BYTE) asserts;
    /// otherwise the BYTE difference size - Data3 is subtracted from the size (0 when it is
    /// larger).
    /// </summary>
    /// <remarks>
    /// As the C++ source reads: the size minus (size - Data3), i.e. Data3, is what remains. The
    /// header of the C++ says "the size goes down by Data3"; the body is ported as it is.
    /// </remarks>
    public override void OnEnd(Game game)
    {
        base.OnEnd(game);
        if (Record.Data2 != 1 || Job!.Owner is not CosObject pet)
            return;
        Items.ItemStorage inventory = pet.Inventory;
        byte bySize = unchecked((byte)inventory.Size);
        byte bySub = unchecked((byte)Record.Data3);
        if (bySize <= bySub)
        {
            Diagnostics.AssertFail("CBuffCharacterStatusForPet::OnEnd: size");
            return;
        }
        byte byDiff = unchecked((byte)(bySize - bySub));
        inventory.SetUsableSize(inventory.Size >= byDiff ? inventory.Size - byDiff : 0);
    }
}

/// <summary>
/// CTJ_SkillKeeperForPet (TJ_SkillKeeperForPet.cpp; pool 0x65FE60; category 0 of a pet): the
/// player's <see cref="SkillKeeper"/> with the pet's statements (slots 6 / 7).
/// </summary>
public sealed class PetSkillKeeper(TimedJobClock clock) : SkillKeeper(clock)
{
    /// <summary>Slot 6 (sub_6600F0): the pet's insert statement.</summary>
    public override string? BuildInsertQuery() => BuildPetInsertQuery(this);

    /// <summary>Slot 7 (DB_Delete_TIMEDJOBFORPET_wrap, 0x660100): the pet's delete statement.</summary>
    public override string? BuildDeleteQuery() => BuildPetDeleteQuery(this);
}
