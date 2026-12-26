using JmxVsro.GameServer.Skills;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.Tests;

// Phase 4: the parsed skill parameters (RefSkill::ParseParams) and the skill system start (sub_5893E0).
internal static partial class GameServerTests
{
    private static RefSkill SkillWithParams(int nID, params int[] values)
    {
        RefSkill skill = new() { ID = nID, ReqCastWeapon1 = 0xFF, ReqCastWeapon2 = 0xFF };
        for (int i = 0; i < values.Length; i++)
            skill.SetParam(i, values[i]);
        return skill;
    }

    private static int C(string code) => unchecked((int)SkillParams.Code(code));

    public static void SkillParamParse()
    {
        Check(SkillParams.Code("att") == 0x617474 && SkillParams.Code("getv") == 0x67657476, "multi-character codes");

        RefSkill skill = SkillWithParams(1,
            3,                                  // Param1: the action kind
            C("att"), 4, 10, 20, 30, 40,        // 'att' (6, flags): 4 becomes 7
            0,                                  // skipped
            C("getv"), C("MAAT"),               // 'getv' MAAT: the pointer to its second value
            C("setv"), C("pd"), 5, 6,           // 'setv' (4)
            C("setv"), C("md"), 7, 8,           // the second 'setv' place
            C("efr"), 2, 11, 12, 13, 14, 15,    // 'efr' (7): efr2
            C("zzzz"),                          // unknown: logged, skipped
            C("pw"), 2, 1, 1, 1,                // 'pw' (5, flags): 2 becomes 14
            C("ssou"), 77,                      // the end
            C("hste"), 9);                      // not parsed
        SkillParams p = SkillParams.Parse(skill);
        Check(p.Has(SkillSlot.Att) && p.Get(SkillSlot.Att) == 7 && p.Get(SkillSlot.Att, 1) == 10 && p.Get(SkillSlot.Att, 4) == 40, "att with its flags");
        Check(p.Has(SkillSlot.GetMAAT) && p.Get(SkillSlot.GetMAAT) == C("MAAT"), "getv MAAT points at its code");
        Check(p.Get(SkillParams.SetvSlot(0)) == C("pd") && p.Get(SkillParams.SetvSlot(0), 2) == 6
              && p.Get(SkillParams.SetvSlot(1)) == C("md") && !p.Has(SkillParams.SetvSlot(2)), "two setv places");
        Check(p.Has(SkillSlot.Efr2) && p.Get(SkillSlot.Efr2) == 2 && p.Get(SkillSlot.Efr2, 5) == 15 && !p.Has(SkillSlot.Efr1), "efr 2");
        Check(p.Get(SkillSlot.Pw) == 14 && p.Get(SkillSlot.Pw, 1) == 1, "pw with its flags");
        Check(p.Has(SkillSlot.Ssou) && p.Get(SkillSlot.Ssou) == 77 && !p.Has(SkillSlot.Hste), "ssou ends the parse");
        Check(!p.Has(SkillSlot.Bu) && p.Get(SkillSlot.Bu, 2) == 0 && p.Param(0) == 3, "no bu; Param1 kept");

        // The parse stops at 50 DWORDs; a code at the end reads zeros past Param50.
        int[] full = new int[50];
        full[48] = C("hst2");
        full[49] = 123;
        SkillParams q = SkillParams.Parse(SkillWithParams(2, full));
        Check(q.Get(SkillSlot.Hst2) == 123 && q.Get(SkillSlot.Hst2, 1) == 0, "the last code");
    }

    public static void SkillTableBuild()
    {
        ReferenceData refData = new();
        refData.AddSkill(new RefSkill { ID = 10, GroupID = 1, BasicLevel = 1, BasicCode = "SKILL_CH_SWORD_BASE_01", ReqCastWeapon1 = 2, ReqCastWeapon2 = 3, ActionCastingTime = 100, ActionPreparingTime = 50 });
        refData.AddSkill(new RefSkill { ID = 11, GroupID = 1, BasicLevel = 2, BasicCode = "SKILL_CH_SWORD_BASE_02", ReqCastWeapon1 = 2, ReqCastWeapon2 = 3, BasicChainCode = 12 });
        refData.AddSkill(new RefSkill { ID = 12, GroupID = 2, BasicLevel = 1, BasicCode = "SKILL_CH_SWORD_CHAIN", ReqCastWeapon1 = 2, ReqCastWeapon2 = 3 });
        refData.AddSkill(new RefSkill { ID = 13, GroupID = 1, BasicLevel = 2, BasicCode = "SKILL_CH_SWORD_BASE_02B", ReqCastWeapon1 = 2, ReqCastWeapon2 = 3 });
        refData.AddSkill(new RefSkill { ID = 20, GroupID = 3, BasicLevel = 1, BasicCode = "SKILL_PUNCH_01", ReqCastWeapon1 = 0xFF, ReqCastWeapon2 = 0xFF });
        refData.AddSkill(new RefSkill { ID = 30, GroupID = 4, BasicCode = "SKILL_CH_FORTRESSWEAPON", ReqCastWeapon1 = 0xFF, ReqCastWeapon2 = 0xFF });
        refData.AddSkill(new RefSkill { ID = 40, BasicCode = "SKILL_OP_HARMONY_A_01", ReqCastWeapon1 = 0xFF, ReqCastWeapon2 = 0xFF });
        refData.AddRefObj(new RefObjChar { ID = 3333, CodeName128 = "MOB_AUTOMOB", TypeID = RefTypeID.Pack(0, 1, 1, 2, 1, 0) });

        SkillTable table = SkillTable.Build(refData);
        SkillData s10 = table.Find(10)!, s11 = table.Find(11)!, s12 = table.Find(12)!;
        Check(s10.CastingTime == 150 && s10.Ref.ActionCastingTime == 100, "casting time with the preparing time");
        Check(s10.NextLevel == s11 && s11.PrevLevel == s10 && table.Find(13)!.PrevLevel == s10 && s10.PrevLevel == null, "the levels: the first in ID order");
        Check(s11.Chain == s12 && s12.ChainedFrom == s11, "the chain both ways");
        Check(table.BasicAttackSkillID(2) == 10 && table.BasicAttackSkillID(3) == 10 && table.BasicAttackSkillID(1) == 20 && table.BasicAttackSkillID(6) == 0, "the basic attacks");
        Check(table.ChFortressWeaponSkillID == 30 && table.EuFortressWeaponSkillID == 0, "the fortress weapon (a skill of a group)");
        Check(table.HarmonySkills.Single() == table.Find(40) && table.AutoMobRefObjID == 3333, "harmony and MOB_AUTOMOB");
    }
}
