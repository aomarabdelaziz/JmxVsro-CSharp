namespace JmxVsro.ServerCommon.Reference;

/// <summary>A _RefSkillMastery row (RefSkillMasteryData, the CRefSkillMastery record columns; slot 4).</summary>
public sealed class RefSkillMastery
{
    /// <summary>ID: the key.</summary>
    public int ID { get; internal set; }
    /// <summary>Code.</summary>
    public string Code { get; internal set; } = string.Empty;
    /// <summary>Weapon.</summary>
    public byte Weapon { get; internal set; }

    /// <summary>RefData_AddRowRefSkillMastery (0x4d29f0): the columns; the ID.</summary>
    internal int Read(ref RefRowReader row)
    {
        ID = row.ReadInt32();
        Code = row.ReadString();
        Weapon = row.ReadByte();
        return ID;
    }
}

/// <summary>
/// A _RefSkill row (RefSkillRow, 560 bytes, the CRefSkill record columns; slot 5). The game
/// server's parsed skill data that follows the row in RefSkill is not part of the shard data.
/// </summary>
public sealed class RefSkill
{
    private readonly int[] _param = new int[50];

    /// <summary>Service (+0).</summary>
    public byte Service { get; internal set; }
    /// <summary>ID (+4).</summary>
    public int ID { get; internal set; }
    /// <summary>GroupID (+8).</summary>
    public int GroupID { get; internal set; }
    /// <summary>Basic_Code (+C).</summary>
    public string BasicCode { get; internal set; } = string.Empty;
    /// <summary>Basic_Name (+28).</summary>
    public string BasicName { get; internal set; } = string.Empty;
    /// <summary>Basic_Group (+44).</summary>
    public string BasicGroup { get; internal set; } = string.Empty;
    /// <summary>Basic_Original (+60).</summary>
    public int BasicOriginal { get; internal set; }
    /// <summary>Basic_Level (+64).</summary>
    public byte BasicLevel { get; internal set; }
    /// <summary>Basic_Activity (+65).</summary>
    public byte BasicActivity { get; internal set; }
    /// <summary>Basic_ChainCode (+68).</summary>
    public int BasicChainCode { get; internal set; }
    /// <summary>Basic_RecycleCost (+6C).</summary>
    public int BasicRecycleCost { get; internal set; }
    /// <summary>Action_PreparingTime (+70).</summary>
    public int ActionPreparingTime { get; internal set; }
    /// <summary>Action_CastingTime (+74).</summary>
    public int ActionCastingTime { get; internal set; }
    /// <summary>Action_ActionDuration (+78).</summary>
    public int ActionActionDuration { get; internal set; }
    /// <summary>Action_ReuseDelay (+7C).</summary>
    public int ActionReuseDelay { get; internal set; }
    /// <summary>Action_CoolTime (+80).</summary>
    public int ActionCoolTime { get; internal set; }
    /// <summary>Action_FlyingSpeed (+84).</summary>
    public int ActionFlyingSpeed { get; internal set; }
    /// <summary>Action_Interruptable (+88).</summary>
    public byte ActionInterruptable { get; internal set; }
    /// <summary>Action_Overlap (+8C).</summary>
    public int ActionOverlap { get; internal set; }
    /// <summary>Action_AutoAttackType (+90).</summary>
    public byte ActionAutoAttackType { get; internal set; }
    /// <summary>Action_InTown (+91).</summary>
    public byte ActionInTown { get; internal set; }
    /// <summary>Action_Range (+92).</summary>
    public short ActionRange { get; internal set; }
    /// <summary>Target_Required (+94).</summary>
    public byte TargetRequired { get; internal set; }
    /// <summary>TargetType_Animal (+95).</summary>
    public byte TargetTypeAnimal { get; internal set; }
    /// <summary>TargetType_Land (+96).</summary>
    public byte TargetTypeLand { get; internal set; }
    /// <summary>TargetType_Building (+97).</summary>
    public byte TargetTypeBuilding { get; internal set; }
    /// <summary>TargetGroup_Self (+98).</summary>
    public byte TargetGroupSelf { get; internal set; }
    /// <summary>TargetGroup_Ally (+99).</summary>
    public byte TargetGroupAlly { get; internal set; }
    /// <summary>TargetGroup_Party (+9A).</summary>
    public byte TargetGroupParty { get; internal set; }
    /// <summary>TargetGroup_Enemy_M (+9B).</summary>
    public byte TargetGroupEnemyM { get; internal set; }
    /// <summary>TargetGroup_Enemy_P (+9C).</summary>
    public byte TargetGroupEnemyP { get; internal set; }
    /// <summary>TargetGroup_Neutral (+9D).</summary>
    public byte TargetGroupNeutral { get; internal set; }
    /// <summary>TargetGroup_DontCare (+9E).</summary>
    public byte TargetGroupDontCare { get; internal set; }
    /// <summary>TargetEtc_SelectDeadBody (+9F).</summary>
    public byte TargetEtcSelectDeadBody { get; internal set; }
    /// <summary>ReqCommon_Mastery1 (+A0).</summary>
    public int ReqCommonMastery1 { get; internal set; }
    /// <summary>ReqCommon_Mastery2 (+A4).</summary>
    public int ReqCommonMastery2 { get; internal set; }
    /// <summary>ReqCommon_MasteryLevel1 (+A8).</summary>
    public byte ReqCommonMasteryLevel1 { get; internal set; }
    /// <summary>ReqCommon_MasteryLevel2 (+A9).</summary>
    public byte ReqCommonMasteryLevel2 { get; internal set; }
    /// <summary>ReqCommon_Str (+AA).</summary>
    public short ReqCommonStr { get; internal set; }
    /// <summary>ReqCommon_Int (+AC).</summary>
    public short ReqCommonInt { get; internal set; }
    /// <summary>ReqLearn_Skill1 (+B0).</summary>
    public int ReqLearnSkill1 { get; internal set; }
    /// <summary>ReqLearn_Skill2 (+B4).</summary>
    public int ReqLearnSkill2 { get; internal set; }
    /// <summary>ReqLearn_Skill3 (+B8).</summary>
    public int ReqLearnSkill3 { get; internal set; }
    /// <summary>ReqLearn_SkillLevel1 (+BC).</summary>
    public byte ReqLearnSkillLevel1 { get; internal set; }
    /// <summary>ReqLearn_SkillLevel2 (+BD).</summary>
    public byte ReqLearnSkillLevel2 { get; internal set; }
    /// <summary>ReqLearn_SkillLevel3 (+BE).</summary>
    public byte ReqLearnSkillLevel3 { get; internal set; }
    /// <summary>ReqLearn_SP (+C0).</summary>
    public int ReqLearnSP { get; internal set; }
    /// <summary>ReqLearn_Race (+C4).</summary>
    public byte ReqLearnRace { get; internal set; }
    /// <summary>Req_Restriction1 (+C5).</summary>
    public byte ReqRestriction1 { get; internal set; }
    /// <summary>Req_Restriction2 (+C6).</summary>
    public byte ReqRestriction2 { get; internal set; }
    /// <summary>ReqCast_Weapon1 (+C7).</summary>
    public byte ReqCastWeapon1 { get; internal set; }
    /// <summary>ReqCast_Weapon2 (+C8).</summary>
    public byte ReqCastWeapon2 { get; internal set; }
    /// <summary>Consume_HP (+CA).</summary>
    public short ConsumeHP { get; internal set; }
    /// <summary>Consume_MP (+CC).</summary>
    public short ConsumeMP { get; internal set; }
    /// <summary>Consume_HPRatio (+CE).</summary>
    public short ConsumeHPRatio { get; internal set; }
    /// <summary>Consume_MPRatio (+D0).</summary>
    public short ConsumeMPRatio { get; internal set; }
    /// <summary>Consume_WHAN (+D2).</summary>
    public byte ConsumeWHAN { get; internal set; }
    /// <summary>UI_SkillTab (+D3).</summary>
    public byte UISkillTab { get; internal set; }
    /// <summary>UI_SkillPage (+D4).</summary>
    public byte UISkillPage { get; internal set; }
    /// <summary>UI_SkillColumn (+D5).</summary>
    public byte UISkillColumn { get; internal set; }
    /// <summary>UI_SkillRow (+D6).</summary>
    public byte UISkillRow { get; internal set; }
    /// <summary>UI_IconFile (+D8).</summary>
    public string UIIconFile { get; internal set; } = string.Empty;
    /// <summary>UI_SkillName (+F4).</summary>
    public string UISkillName { get; internal set; } = string.Empty;
    /// <summary>UI_SkillToolTip (+110).</summary>
    public string UISkillToolTip { get; internal set; } = string.Empty;
    /// <summary>UI_SkillToolTip_Desc (+12C).</summary>
    public string UISkillToolTipDesc { get; internal set; } = string.Empty;
    /// <summary>UI_SkillStudy_Desc (+148).</summary>
    public string UISkillStudyDesc { get; internal set; } = string.Empty;
    /// <summary>AI_AttackChance (+164).</summary>
    public short AIAttackChance { get; internal set; }
    /// <summary>AI_SkillType (+166).</summary>
    public byte AISkillType { get; internal set; }
    /// <summary>Param1..Param50 (+168).</summary>
    public IReadOnlyList<int> Param => _param;

    /// <summary>Test hook: sets Param<paramref name="nIndex"/> + 1.</summary>
    internal void SetParam(int nIndex, int nValue) => _param[nIndex] = nValue;

    /// <summary>RefSkill_LoadRow_4971B0 + RefSkill::CopyFrom (0x4971d0): the row; 0 for a skill out of service.</summary>
    internal int Read(ref RefRowReader row)
    {
        Service = row.ReadByte();
        if (Service == 0)
            return 0;
        ID = row.ReadInt32();
        GroupID = row.ReadInt32();
        BasicCode = row.ReadString();
        BasicName = row.ReadString();
        BasicGroup = row.ReadString();
        BasicOriginal = row.ReadInt32();
        BasicLevel = row.ReadByte();
        BasicActivity = row.ReadByte();
        BasicChainCode = row.ReadInt32();
        BasicRecycleCost = row.ReadInt32();
        ActionPreparingTime = row.ReadInt32();
        ActionCastingTime = row.ReadInt32();
        ActionActionDuration = row.ReadInt32();
        ActionReuseDelay = row.ReadInt32();
        ActionCoolTime = row.ReadInt32();
        ActionFlyingSpeed = row.ReadInt32();
        ActionInterruptable = row.ReadByte();
        ActionOverlap = row.ReadInt32();
        ActionAutoAttackType = row.ReadByte();
        ActionInTown = row.ReadByte();
        ActionRange = row.ReadInt16();
        TargetRequired = row.ReadByte();
        TargetTypeAnimal = row.ReadByte();
        TargetTypeLand = row.ReadByte();
        TargetTypeBuilding = row.ReadByte();
        TargetGroupSelf = row.ReadByte();
        TargetGroupAlly = row.ReadByte();
        TargetGroupParty = row.ReadByte();
        TargetGroupEnemyM = row.ReadByte();
        TargetGroupEnemyP = row.ReadByte();
        TargetGroupNeutral = row.ReadByte();
        TargetGroupDontCare = row.ReadByte();
        TargetEtcSelectDeadBody = row.ReadByte();
        ReqCommonMastery1 = row.ReadInt32();
        ReqCommonMastery2 = row.ReadInt32();
        ReqCommonMasteryLevel1 = row.ReadByte();
        ReqCommonMasteryLevel2 = row.ReadByte();
        ReqCommonStr = row.ReadInt16();
        ReqCommonInt = row.ReadInt16();
        ReqLearnSkill1 = row.ReadInt32();
        ReqLearnSkill2 = row.ReadInt32();
        ReqLearnSkill3 = row.ReadInt32();
        ReqLearnSkillLevel1 = row.ReadByte();
        ReqLearnSkillLevel2 = row.ReadByte();
        ReqLearnSkillLevel3 = row.ReadByte();
        ReqLearnSP = row.ReadInt32();
        ReqLearnRace = row.ReadByte();
        ReqRestriction1 = row.ReadByte();
        ReqRestriction2 = row.ReadByte();
        ReqCastWeapon1 = row.ReadByte();
        ReqCastWeapon2 = row.ReadByte();
        ConsumeHP = row.ReadInt16();
        ConsumeMP = row.ReadInt16();
        ConsumeHPRatio = row.ReadInt16();
        ConsumeMPRatio = row.ReadInt16();
        ConsumeWHAN = row.ReadByte();
        UISkillTab = row.ReadByte();
        UISkillPage = row.ReadByte();
        UISkillColumn = row.ReadByte();
        UISkillRow = row.ReadByte();
        UIIconFile = row.ReadString();
        UISkillName = row.ReadString();
        UISkillToolTip = row.ReadString();
        UISkillToolTipDesc = row.ReadString();
        UISkillStudyDesc = row.ReadString();
        AIAttackChance = row.ReadInt16();
        AISkillType = row.ReadByte();
        for (int i = 0; i < _param.Length; ++i)
            _param[i] = row.ReadInt32();
        return ID;
    }

    /// <inheritdoc/>
    public override string ToString() => $"{ID} {BasicCode}";
}
