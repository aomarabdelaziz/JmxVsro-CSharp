using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Objects;

// The IGObj slots the quest code calls on any object (GObj.cpp, GObjChar.cpp, GObjMob.cpp,
// GameWorldContextEX.cpp): the world layer values, the users of the object's layer, the event
// result, the active state, the AI. The player's slots are PlayerCharacter.QuestSlots.cs.
public abstract partial class GameObject
{
    /// <summary>
    /// CGObj::vf150 (0x4850D0, GetWorldLayerData): the named value of the object's layer
    /// (CGameWorldLayer::GetData; an unknown name gets 0).
    /// </summary>
    /// <remarks>
    /// The original returns the address of the value, which the scripts write through and then
    /// pass to slot 151; here the value is returned and written back with
    /// <see cref="SetWorldLayerData"/>. Outside a layer the original asserts and crashes; here it
    /// asserts and answers 0.
    /// </remarks>
    public long GetWorldLayerData(string name)
    {
        if (Layer is not { } layer)
        {
            Diagnostics.AssertFail("CGObj::GetWorldLayerData: no layer");
            return 0;
        }
        return layer.GetData(name);
    }

    /// <summary>
    /// CGObj::vf151 (0x485100, SetWorldLayerData): the named value of the object's layer set
    /// (CGameWorldLayer::SetData). Outside a layer asserted (the original crashes), nothing set.
    /// </summary>
    public void SetWorldLayerData(string name, long value)
    {
        if (Layer is not { } layer)
        {
            Diagnostics.AssertFail("CGObj::SetWorldLayerData: no layer");
            return;
        }
        layer.SetData(name, value);
    }

    /// <summary>
    /// The low DWORD of the named value set, the high DWORD kept (the scripts' 32-bit store through
    /// the address of slot 150, then slot 151).
    /// </summary>
    public void SetWorldLayerDataLow(string name, uint dwValue)
    {
        long nValue = GetWorldLayerData(name);
        SetWorldLayerData(name, unchecked((long)(((ulong)nValue & 0xFFFFFFFF00000000UL) | dwValue)));
    }

    /// <summary>The low DWORD of the named value (the scripts' 32-bit read through the address of slot 150).</summary>
    public uint GetWorldLayerDataLow(string name) => unchecked((uint)GetWorldLayerData(name));

    /// <summary>
    /// CGObj::vf152 (0x485130, GetInstanceWorldUsers): the players of the object's layer by JID.
    /// Outside a layer the original asserts and crashes; here it asserts and answers no player.
    /// </summary>
    public IReadOnlyDictionary<uint, PlayerObject> GetInstanceWorldUsers()
    {
        if (Layer is not { } layer)
        {
            Diagnostics.AssertFail("CGObj::GetInstanceWorldUsers: no layer");
            return s_noUsers;
        }
        return layer.Users;
    }

    private static readonly IReadOnlyDictionary<uint, PlayerObject> s_noUsers = new Dictionary<uint, PlayerObject>();

    /// <summary>CGObj::vf82 (0x484030, SetEventResult): the event result (+0x13C) set; the value.</summary>
    public uint SetEventResult(uint dwValue)
    {
        EventResult = dwValue;
        return dwValue;
    }

    /// <summary>CGObj::vf58 (GetCodeName): the code name of the reference object, "" without one.</summary>
    public string QuestCodeName => Ref?.CodeName128 ?? string.Empty;

    /// <summary>
    /// CGObj::vf195 (0x486EA0, IsChinsTombMonster): a monster whose reference has bit 0 of
    /// SpecialFlag2 set.
    /// </summary>
    public bool IsChinsTombMonster => IsMonster && Ref is { } refObj && (refObj.SpecialFlag2 & 1) != 0;
}

public abstract partial class CharacterObject
{
    /// <summary>CGObjChar::GetGender (slot 147): CharGender of the reference character, 0 without one.</summary>
    public byte GetGender() => (Ref as RefObjChar)?.CharGender ?? 0;

    /// <summary>
    /// CGObjChar::SetChangeObjActiveState (slot 125): an object that is not a player tells its
    /// command source (event 15).
    /// </summary>
    public void SetChangeObjActiveState()
    {
        if (!IsPlayer)
            OnCommandEvent(15, 0, 0);
    }

    /// <summary>
    /// CGObjChar::Zoe (slot 130): the skill block's roll of the chance (the fourth argument) with
    /// the key (the third argument's low 24 bits, the first two arguments in the high byte).
    /// </summary>
    public bool Zoe(byte by1, byte by2, uint dw3, int nChance)
    {
        uint dwFlags = (dw3 & 0xFFFFFF) | (uint)(((by1 << 6) | by2) & 0xFF) << 24;
        return SkillBlock.Roll(nChance, dwFlags);
    }
}
