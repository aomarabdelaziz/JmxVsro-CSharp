namespace JmxVsro.GameServer.Items.Enchant;

/// <summary>The kinds of a make-stuff job (PC_MAKESTUFF_STATE +01; Enchant_SocketStoneInserter.h, MakeStuff.h).</summary>
public static class MakeStuffKind
{
    /// <summary>MAKESTUFF_KIND_RESOLVE_MATERIAL: CMakeStuff_ResolveMaterial (0x7155, not ported).</summary>
    public const byte ResolveMaterial = 1;
    /// <summary>MAKESTUFF_KIND_COMPOUND: CMakeStuff_Compound (0x7155, not ported).</summary>
    public const byte Compound = 2;
    /// <summary>MAKESTUFF_KIND_REINFORCE: CEnchant_Reinforce.</summary>
    public const byte Reinforce = 3;
    /// <summary>MAKESTUFF_KIND_MAGIC_STONE: CEnchant_EnchantMagicStone.</summary>
    public const byte MagicStone = 4;
    /// <summary>MAKESTUFF_KIND_ATTR_STONE: CEnchant_EnchantAttrStone.</summary>
    public const byte AttrStone = 5;
    /// <summary>MAKESTUFF_KIND_AVATAR: CEnchant_EnchantAvatarItem.</summary>
    public const byte Avatar = 7;
    /// <summary>MAKESTUFF_KIND_UPPER_REINFORCE: CEnchant_UpperReinforce (also MAKESTUFF_KIND_SOCKET_MAKE of 0x716A).</summary>
    public const byte UpperReinforce = 8;
    /// <summary>MAKESTUFF_KIND_SOCKET_MAKE: the socket maker of 0x716A operation 3.</summary>
    public const byte SocketMake = 8;
    /// <summary>MAKESTUFF_KIND_SOCKET_INSERT: CEnchant_SocketStoneInserter.</summary>
    public const byte SocketInsert = 9;
    /// <summary>MAKESTUFF_KIND_SOCKET_ERASE: the socket stone eraser of 0x716A operation 4.</summary>
    public const byte SocketErase = 10;
}

/// <summary>The results of the stone / avatar enchantments and the make-stuff requests (Enchant_EnchantAvatarItem.h, Enchant_SocketStoneInserter.cpp).</summary>
public static class EnchantError
{
    /// <summary>ENCHANT_ERR_NO_TARGET: entry 0 has no item.</summary>
    public const ushort NoTarget = 0x5406;
    /// <summary>ENCHANT_ERR_NO_STONE: entry 1 has no item.</summary>
    public const ushort NoStone = 0x5407;
    /// <summary>ENCHANT_ERR_NOT_EQUIP: the target is no equipment.</summary>
    public const ushort NotEquip = 0x5408;
    /// <summary>ENCHANT_ERR_MAGOPT_UNAVAILABLE: the magic option does not apply to the target.</summary>
    public const ushort MagOptUnavailable = 0x5409;
    /// <summary>ENCHANT_ERR_MAGIC_DEGREE: the magic stone has another degree.</summary>
    public const ushort MagicDegree = 0x540F;
    /// <summary>ENCHANT_ERR_DEVIL_SPIRIT: a devil spirit that may not be enchanted (CMakeStuff::CheckTarget).</summary>
    public const ushort DevilSpirit = 0x540F;
    /// <summary>ENCHANT_ERR_WRONG_ITEM: a rent item, or no item of the stone's type.</summary>
    public const ushort WrongItem = 0x5410;
    /// <summary>ENCHANT_ERR_ENTRY_USED: the entry of the item is taken.</summary>
    public const ushort EntryUsed = 0x5412;
    /// <summary>ENCHANT_ERR_NO_COUNT: a request with no item.</summary>
    public const ushort NoCount = 0x5413;
    /// <summary>ENCHANT_ERR_INVALID_SLOT.</summary>
    public const ushort InvalidSlot = 0x5414;
    /// <summary>ENCHANT_ERR_ATTR_MISMATCH: the attribute stone has another degree / type.</summary>
    public const ushort AttrMismatch = 0x5421;
    /// <summary>ENCHANT_ERR_MAX_VALUE: the parameter is at its maximum.</summary>
    public const ushort MaxValue = 0x5422;
    /// <summary>ENCHANT_ERR_FAILED: the success roll failed.</summary>
    public const ushort Failed = 0x5423;
    /// <summary>ENCHANT_ERR_ASTR_ABOVE_ATHA: 'astr' may not reach the 'atha' value.</summary>
    public const ushort AstrAboveAtha = 0x5424;
    /// <summary>ENCHANT_ERR_NO_REP: 'rep' needs the parameter on the item.</summary>
    public const ushort NoRep = 0x5425;
    /// <summary>ENCHANT_ERR_DB_JOB / MAKESTUFF_ERR_DB_JOB: result flag 0x40.</summary>
    public const ushort DbJob = 0x5428;
}

/// <summary>The results of the reinforcement (Enchant_Reinforce.cpp).</summary>
public static class ReinforceError
{
    /// <summary>REINFORCE_ERR_NO_ITEMS: the storage item holds nothing.</summary>
    public const ushort NoItems = 0x5407;
    /// <summary>REINFORCE_ERR_KIND: the elixir does not fit the item kind.</summary>
    public const ushort Kind = 0x5409;
    /// <summary>REINFORCE_ERR_DEGREE: the probability item has another degree.</summary>
    public const ushort Degree = 0x540A;
    /// <summary>REINFORCE_ERR_MAX_PLUS: the plus is 250.</summary>
    public const ushort MaxPlus = 0x540F;
    /// <summary>REINFORCE_ERR_WRONG_ITEM.</summary>
    public const ushort WrongItem = 0x5410;
    /// <summary>REINFORCE_ERR_ENTRY_USED.</summary>
    public const ushort EntryUsed = 0x5412;
    /// <summary>REINFORCE_ERR_NO_ATHA.</summary>
    public const ushort NoAtha = 0x5420;
    /// <summary>REINFORCE_ERR_HAS_OPTION: the item has a type 2 binding option.</summary>
    public const ushort HasOption = 0x5426;
    /// <summary>REINFORCE_ERR_GRADE: the stone's ItemClass is below the grade.</summary>
    public const ushort Grade = 0x5427;
}

/// <summary>The results of the socket operations (Enchant_SocketMaker.h).</summary>
public static class SocketEnchantError
{
    /// <summary>SOCKET_ERR_INVALID_SLOT: an inventory slot or a socket out of range.</summary>
    public const ushort InvalidSlot = 0x6C06;
    /// <summary>SOCKET_ERR_NO_TARGET.</summary>
    public const ushort NoTarget = 0x6C07;
    /// <summary>SOCKET_ERR_NO_STONE.</summary>
    public const ushort NoStone = 0x6C08;
    /// <summary>SOCKET_ERR_SOCKETS_FULL: as many sockets as the reference allows.</summary>
    public const ushort SocketsFull = 0x6C09;
    /// <summary>SOCKET_ERR_NO_SOCKETS: the reference allows no socket.</summary>
    public const ushort NoSockets = 0x6C0A;
    /// <summary>SOCKET_ERR_SOCKET_EXISTS.</summary>
    public const ushort SocketExists = 0x6C0B;
    /// <summary>SOCKET_ERR_SAME_STONE: a stone of this reference object is inserted.</summary>
    public const ushort SameStone = 0x6C0C;
    /// <summary>SOCKET_ERR_NO_SOCKET.</summary>
    public const ushort NoSocket = 0x6C0D;
    /// <summary>SOCKET_ERR_STONE_KIND: the stone does not fit the item kind.</summary>
    public const ushort StoneKind = 0x6C0E;
    /// <summary>SOCKET_ERR_SOCKET_USED.</summary>
    public const ushort SocketUsed = 0x6C0F;
    /// <summary>SOCKET_ERR_DEGREE: the item's degree is below the stone's.</summary>
    public const ushort Degree = 0x6C10;
    /// <summary>SOCKET_ERR_SOCKET_EMPTY.</summary>
    public const ushort SocketEmpty = 0x6C11;
    /// <summary>SOCKET_ERR_ENTRY_USED.</summary>
    public const ushort EntryUsed = 0x6C12;
    /// <summary>SOCKET_ERR_WRONG_ITEM.</summary>
    public const ushort WrongItem = 0x6C13;
}

/// <summary>The results of the avatar bless (Bless_AvatarItemWithNPC.h, OnBlessAvatarItemReq).</summary>
public static class BlessAvatarError
{
    /// <summary>BLESS_AVATAR_ERR_FAILED.</summary>
    public const ushort Failed = 2;
    /// <summary>BLESS_AVATAR_ERR_NO_ITEM: no item (slot 9) / a rent item not in use (slot 1); also the empty slot of the request.</summary>
    public const ushort NoItem = 3;
    /// <summary>BLESS_AVATAR_ERR_MAX: the parameters are full or at their maximum.</summary>
    public const ushort Max = 6;
    /// <summary>BLESS_AVATAR_ERR_ROLL: the roll failed, or no item after the bless.</summary>
    public const ushort Roll = 7;
    /// <summary>The request's item is no avatar item.</summary>
    public const ushort NotAvatar = 8;
    /// <summary>The request's slot is no inventory slot.</summary>
    public const ushort InvalidSlot = 9;
    /// <summary>BLESS_AVATAR_ERR_NO_OPTION: no such magic option, or not for this item.</summary>
    public const ushort NoOption = 10;
    /// <summary>BLESS_AVATAR_ERR_NO_LEVEL.</summary>
    public const ushort NoLevel = 11;
}

/// <summary>The magic parameter codes (RefMagicOpt Param1 / mfunc_desc::m_dwCode) the enchantments test.</summary>
public static class EnchantMagCode
{
    /// <summary>'atha': keeps the item when it would be destroyed.</summary>
    public const uint Atha = 0x61746861;
    /// <summary>'luck': +5 to the ratio.</summary>
    public const uint Luck = 0x6C75636B;
    /// <summary>'soli': keeps the durability.</summary>
    public const uint Soli = 0x736F6C69;
    /// <summary>'astr': the plus falls to 4 instead of 0.</summary>
    public const uint Astr = 0x61737472;
    /// <summary>'dura'.</summary>
    public const uint Dura = 0x64757261;
    /// <summary>'rep'.</summary>
    public const uint Rep = 0x726570;
    /// <summary>'ape'.</summary>
    public const uint Ape = 0x617065;
}

/// <summary>The _LogItem operations of the enchantments.</summary>
public static class EnchantLogOp
{
    /// <summary>LOG_ITEM_REINFORCE_SUCCESS.</summary>
    public const byte ReinforceSuccess = 0x5A;
    /// <summary>LOG_ITEM_REINFORCE_FAIL.</summary>
    public const byte ReinforceFail = 0x5B;
    /// <summary>LOG_ENCHANT_MAGIC_STONE.</summary>
    public const byte MagicStone = 0x82;
    /// <summary>LOG_ENCHANT_MAGIC_STONE_FAIL.</summary>
    public const byte MagicStoneFail = 0x83;
    /// <summary>LOG_ENCHANT_MAGIC_ASSIM.</summary>
    public const byte MagicAssim = 0x84;
    /// <summary>LOG_ENCHANT_ATTR_STONE.</summary>
    public const byte AttrStone = 0x85;
    /// <summary>LOG_ENCHANT_ATTR_STONE_FAIL.</summary>
    public const byte AttrStoneFail = 0x86;
    /// <summary>LOG_ENCHANT_ATTR_ASSIM.</summary>
    public const byte AttrAssim = 0x87;
    /// <summary>LOG_ITEM_BLESS_AVATAR.</summary>
    public const byte BlessAvatar = 0x94;
    /// <summary>LOG_ITEM_SOCKET: the parameter is the kind (1 new socket, 2 stone inserted, 3 stone erased).</summary>
    public const byte Socket = 0x9F;
    /// <summary>LOG_ITEM_UPPER_REINFORCE.</summary>
    public const byte UpperReinforce = 0xA0;
}

/// <summary>
/// MagParamCodeList (MakeStuff.h:157): the parameter codes whose index the magic stone logs
/// (0x82 / 0x84) write.
/// </summary>
public static class MagParamCodeList
{
    private static readonly uint[] s_codes =
    [
        0x00737472, 0x00696E74, 0x61746861, 0x736F6C69, 0x6C75636B, 0x0000667A, 0x00006573, 0x00006275,
        0x00007073, 0x00007A62, 0x64757261, 0x6E726570, 0x7265696E, 0x64757275, 0x00006872, 0x6576626C,
        0x65766372, 0x00006572, 0x00006870, 0x00006D70, 0x61737472, 0x00726570, 0x00637269, 0x00627269,
        0x68706D70, 0x72737469, 0x72637369, 0x72646969, 0x72736C69, 0x72666569, 0x756D6475, 0x00617065,
    ];

    /// <summary>MagParamCodeList::IndexOf (MakeStuff.cpp:268): the index of the code; an unknown code asserts (0).</summary>
    public static byte IndexOf(uint dwCode)
    {
        int nIndex = Array.IndexOf(s_codes, dwCode);
        if (nIndex >= 0)
            return (byte)nIndex;
        Util.Diagnostics.AssertFail("MagParamCodeList::IndexOf");
        return 0;
    }
}
