using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Items.Enchant;

/// <summary>
/// CBless_AvatarItemWithNPC (vftable 0xAF69E4, Bless_AvatarItemWithNPC.cpp): the magic option the
/// text of a 0x74A9 request names goes onto an avatar item. It is no CEnchant; the request
/// creates one, runs it and drops it. No NPC is involved in the code (only in the name).
/// </summary>
public sealed class BlessAvatarItem
{
    // sub_508170: the twelve parameter codes the 0x94 log writes by their index.
    private static readonly uint[] s_paramCodes =
    [
        0x73747261, 0x696E7461, 0x00687261, 0x00657261, 0x00687061, 0x006D7061,
        0x64727561, 0x64617261, 0x6D646961, 0x68707267, 0x6D707267, 0x6C756361,
    ];

    /// <summary>BLESS_MAX_PARAM_VALUE.</summary>
    private const uint MaxParamValue = 1700;

    private readonly Game _game;

    /// <summary>sub_5053F0: the player, slot 0, no item.</summary>
    public BlessAvatarItem(Game game, PlayerCharacter player)
    {
        _game = game;
        Player = player;
    }

    /// <summary>+04 m_pPC.</summary>
    public PlayerCharacter Player { get; }
    /// <summary>+08 m_strText: the code name of the magic option.</summary>
    public string Text { get; private set; } = string.Empty;
    /// <summary>+24 m_dwSlot: the inventory slot of the item.</summary>
    public uint Slot { get; private set; }
    /// <summary>+28 m_pItem.</summary>
    public InventoryItem? Item { get; private set; }

    private ReferenceData RefData => _game.Services.RefData;

    /// <summary>
    /// CBless_AvatarItemWithNPC::vf01 (0x5055A0): 2 for no item; a rent item must be in use (rent
    /// state 1, else 3); then the slot, the item and the text.
    /// </summary>
    public ushort Init(uint dwSlot, InventoryItem? item, string strText)
    {
        if (item == null)
            return BlessAvatarError.Failed;
        if (item.Record.GetRentType() != 0 && item.GetRentState(_game.LocalNow()) != 1)
            return BlessAvatarError.NoItem;
        Slot = dwSlot;
        Item = item;
        Text = strText;
        return 1;
    }

    /// <summary>
    /// CBless_AvatarItemWithNPC::vf00 (0x5056E0): the roll (5 .. 100) against slot 8 (100, so it
    /// cannot fail), slot 9, the stats and the UPDATE of the item; the flags 1 on success.
    /// </summary>
    public ushort Execute(ref uint dwFlags)
    {
        dwFlags = 0;
        int nRatio = GetSuccessRatio();
        if (nRatio < 5)
            nRatio = 5;
        else if (nRatio >= 100)
            nRatio = 100;
        if (_game.Services.Enchant.Rand() % 100 > nRatio)
        {
            // Unreachable (slot 8 is 100); the original passes the text as the format string.
            Diagnostics.Log(LogFlags.FatalToFile,
                "Avatar Item is 100% rate success. Because _GetTotalSuccessRatio() funcion was return 100L");
            Diagnostics.AssertFail("CBless_AvatarItemWithNPC::Execute");
            return BlessAvatarError.Roll;
        }
        ushort wResult = BlessItem();
        if (wResult != 1)
            return wResult;
        InventoryItem? item = Item;
        if (item == null)
            return BlessAvatarError.Roll;
        item.UpdateStats(RefData, 0);
        item.Record.BuildUpdate(out string sql, -1);
        if (sql.Length != 0)
            _game.Services.Enchant.PostBrutalQuery(sql);
        dwFlags = 1;
        return 1;
    }

    /// <summary>0x504D00: 100.</summary>
    public static int GetSuccessRatio() => 100;

    /// <summary>
    /// CBless_AvatarItemWithNPC::vf09 (0x505810): the magic option of the text at the item's
    /// degree is added or raised (only a parameter with the ID of the level counts as present;
    /// unlike the avatar enchantment no 'rep' / 'astr' rule); logged (0x94). 1 when the item
    /// changed, else 2 or the error.
    /// </summary>
    private ushort BlessItem()
    {
        InventoryItem? item = Item;
        if (item == null)
            return BlessAvatarError.NoItem;
        byte byMagParamNum = item.Record.MagParamNum;
        if (byMagParamNum > 12)
        {
            Diagnostics.Log(LogFlags.FatalToFile, $"Item's MagParamNum({byMagParamNum}) is out of range");
            Diagnostics.AssertFail("CBless_AvatarItemWithNPC::BlessItem");
        }
        if (byMagParamNum > item.GetMagParamCapacity(RefData))
            return BlessAvatarError.Max;
        string strName = Text;
        if (strName.Length == 0)
            return BlessAvatarError.NoOption;
        RefMagicOptGroupByName? group = RefData.MagicOpt.FindMagicOptByCodeName(strName);
        if (group == null)
        {
            Diagnostics.Log(LogFlags.FatalToFile,
                $"CBless_AvatarItemWithNPC::_BlessItem() Can't find Magic [{strName}] option from Ref Table!");
            return BlessAvatarError.NoOption;
        }
        int nDegree = item.GetDegree();
        if (!EnchantReinforce.IsApplicableByName(RefData, strName, item.Record.RefObj))
            return BlessAvatarError.NoOption;
        RefMagicOptLevel? level = group.FindByMLevel((uint)nDegree);
        if (level?.Desc == null)
            return BlessAvatarError.NoLevel;

        int nIndex = item.FindMagParamByCode(RefData, out ushort wFoundID, level.Desc.Code, level.ID, out _, out uint dwValue);
        ushort wID = nIndex == -1 ? level.ID : wFoundID;
        uint dwCode = level.Desc.Code;
        uint dwNew;
        if (dwCode is EnchantMagCode.Atha or EnchantMagCode.Luck or EnchantMagCode.Soli or EnchantMagCode.Astr)
        {
            dwNew = dwValue + 1;
            if (dwNew > 6)
                return BlessAvatarError.Max;
        }
        else if (dwCode == EnchantMagCode.Rep)
        {
            dwNew = dwValue + 1;
            if (dwNew > 7)
                return BlessAvatarError.Max;
        }
        else
        {
            dwNew = level.Desc.Random();
        }
        if (dwNew < 1)
            dwNew = 1;
        else if (dwNew >= MaxParamValue)
            dwNew = MaxParamValue;

        bool bResult;
        if (nIndex != -1)
            bResult = item.SetMagParam(RefData, nIndex, wID, dwNew);
        else if (byMagParamNum < item.GetMagParamCapacity(RefData))
            bResult = item.AddMagParam(RefData, wID, dwNew);
        else
            return 2;
        if (bResult)
        {
            uint wLogValue = (uint)(((byte)dwValue << 8) | (byte)dwNew);
            int nCodeIndex = Array.IndexOf(s_paramCodes, dwCode);
            if (nCodeIndex < 0)
            {
                Diagnostics.AssertFail("CBless_AvatarItemWithNPC::BlessItem: parameter code");
                nCodeIndex = 0;
            }
            uint dwLog = wLogValue | ((uint)nCodeIndex << 16);
            _game.Services.Log.LogItem(Player, null, EnchantLogOp.BlessAvatar, (byte)Slot, 0xFF, dwLog, 0, null, null, 0);
        }
        return bResult ? (ushort)1 : (ushort)2;
    }
}
