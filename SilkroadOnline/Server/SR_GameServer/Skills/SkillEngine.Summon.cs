using JmxVsro.GameServer.Ai.Tactics;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Util;
using JmxVsro.NavMesh;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Skills;

// The monsters a monster's 'ssou' skill summons (sSkillActor::SummonMonsters sub_596E50,
// ZoeZoeRnd.cpp; FindSummonPoint).
public sealed partial class SkillEngine
{
    // The entries of a 'ssou' table (SKILL_SUMMON_ENTRY[9], 4 DWORDs each).
    private const int SummonEntryCount = 9;
    private const int SummonEntrySize = 4;
    // The most monsters one entry spawns.
    private const int SummonMaxCount = 50;
    // EngineAngle::TwoPi, widened to double.
    private const double SummonTwoPi = 2.0 * Math.PI;
    // The group of the boss summon points in _RefGameWorldNPC.
    private const string SummonPointGroup = "INS_DEFAULT";

    /// <summary>
    /// sSkillActor::SummonMonsters (sub_596E50): each of the nine 'ssou' entries with a reference
    /// object (a monster 1-2-3-1, else an assert) spawns min .. max monsters (at most 50) at a
    /// random angle, within the caster's radius plus the reference's BCRadius plus 30. The bosses
    /// MOB_SD_HAROERIS / MOB_SD_SETH use their INS_DEFAULT points. The drop monsters spawn in body
    /// mode 2 and are linked to the boss, which shares its death with them. Each summon gets event
    /// 11 of its command source {2, the summoner}.
    /// </summary>
    /// <remarks>
    /// The original reads the point through REF_AA4_RECORD (its offsets +0x1E .. +0x24). The port's
    /// _RefGameWorldNPC row (string, aw1C[4], adw24[10]) puts those at Words[1 .. 3] and
    /// Values[0], and the name at <see cref="RefGameWorldNpc.Name"/>. An unknown reference ID
    /// asserts and is skipped (the original reads through null). The flags DWORD of the spawn
    /// has only its low byte set in the original, and the place's WORD +0x0A is 0; neither
    /// exists in the port.
    /// </remarks>
    private void SummonMonsters(CharacterObject chr, SkillData skill)
    {
        if (chr is not MonsterObject summoner)
            return;
        SkillParams p = skill.Params;
        if (!p.Has(SkillSlot.Ssou))
            Diagnostics.AssertFail("sSkillActor::SummonMonsters: no ssou");
        for (int i = 0; i < SummonEntryCount; ++i)
        {
            int nBase = i * SummonEntrySize;
            uint dwRefObjID = p.GetU(SkillSlot.Ssou, nBase);
            if (dwRefObjID == 0)
                continue;
            if (_game.Services.RefData.FindRefObj(unchecked((int)dwRefObjID)) is not RefObjChar refChar)
            {
                Diagnostics.AssertFail("sSkillActor::SummonMonsters: unknown reference object");
                continue;
            }
            ushort wTypeID = refChar.TypeID;
            if ((wTypeID & 2) == 0 || (wTypeID & 0x1C) != 4 || (wTypeID & 0x60) != 0x40 || (wTypeID & 0x780) != 0x80)
            {
                Diagnostics.AssertFail("sSkillActor::SummonMonsters: not a monster");
                continue;
            }
            if (IsSameCode(refChar.CodeName128, "MOB_RM_WINGTRIBEKNIGHT") || IsSameCode(refChar.CodeName128, "MOB_RM_TAHOMET_ROC"))
                Diagnostics.Log(0x3000000, $"DoSummonSkillOfUnique is Execute [ {refChar.CodeName128} ]");

            NavPlace place = new(chr.Place.Region, chr.Place.Position);
            float fRand = (float)(Random.Shared.Next(0x8000) / 32767.0);
            byte byFlags = (byte)(p.GetU(SkillSlot.Ssou, nBase + 1) & 0x0F);
            float fAngle = (float)(fRand * SummonTwoPi + 0.0);
            uint dwMin = p.GetU(SkillSlot.Ssou, nBase + 2);
            uint dwMax = p.GetU(SkillSlot.Ssou, nBase + 3);
            if (dwMax < dwMin)
                Diagnostics.AssertFail("sSkillActor::SummonMonsters: max below min");
            int nCount = unchecked((int)((uint)Math.Abs(Random.Shared.Next(0x8000)) % (dwMax - dwMin + 1) + dwMin));
            float fRadius = (float)(int)(chr.BCRadius + refChar.BCRadius + 30);

            // The bosses of the dungeons spawn at their points (the drop monsters are linked).
            bool bDrop = false;
            bool bPoint = false;
            RefGameWorldNpc? point = null;
            string skillCode = skill.Ref.BasicCode;
            string ownCode = summoner.Ref?.CodeName128 ?? string.Empty;
            if (IsSameCode(ownCode, "MOB_SD_HAROERIS"))
            {
                bPoint = true;
                if (IsSameCode(refChar.CodeName128, "MOB_SD_HAROERIS_DROP"))
                {
                    bDrop = true;
                    point = FindSummonPoint("MOB_SD_HAROERIS_DROP");
                }
                else if (IsSameCode(skillCode, "MSKILL_SD_HAROERIS_ATTACK08"))
                    point = FindSummonPoint("MOB_SD_HAROERIS_SUMMON2");
                else
                    point = FindSummonPoint("MOB_SD_HAROERIS_SUMMON1");
            }
            else if (IsSameCode(ownCode, "MOB_SD_SETH"))
            {
                bPoint = true;
                if (IsSameCode(refChar.CodeName128, "MOB_SD_SETH_DROP"))
                {
                    bDrop = true;
                    point = FindSummonPoint("MOB_SD_SETH_DROP");
                }
                // Util_StrCmpNoCase is nonzero when the codes differ: every skill but ATTACK16.
                else if (!IsSameCode(skillCode, "MSKILL_SD_SETH_ATTACK16"))
                    point = FindSummonPoint("MOB_SD_SETH_SUMMON1");
                else if (i == 0)
                    point = FindSummonPoint("MOB_SD_SETH_SUMMON1");
                else if (i == 1)
                    point = FindSummonPoint("MOB_SD_SETH_SUMMON2");
                else
                    point = FindSummonPoint("MOB_SD_SETH_SUMMON3");
            }
            if (bPoint)
            {
                if (point != null)
                {
                    // The offsets (shorts +0x1E .. +0x22) and the radius (+0x24) of the point.
                    place.Position.X = (float)(unchecked((short)point.Words[1]) + (double)place.Position.X);
                    place.Position.Y = (float)(unchecked((short)point.Words[2]) + (double)place.Position.Y);
                    place.Position.Z = (float)(unchecked((short)point.Words[3]) + (double)place.Position.Z);
                    fRadius = point.Values[0];
                }
                else
                {
                    Diagnostics.AssertFail("sSkillActor::SummonMonsters: no summon point");
                }
            }

            if (nCount > SummonMaxCount)
            {
                Diagnostics.Log(0x2000000, $"Oooops!!!! Spawn Monster Count is over 50!!!! SkillID[{dwRefObjID}]");
                nCount = SummonMaxCount;
            }
            else if (nCount <= 0)
            {
                continue;
            }
            for (int n = nCount; n != 0; --n)
            {
                NpcObject? spawned = _game.SpawnMonster(place, chr.WorldID, chr.LayerID, refChar, null, null, fAngle, fRadius, byFlags, out _, true);
                if (spawned == null)
                    continue;
                spawned.Tactics?.OnEvent(11, 0, 0, new AiLeaderEvent(2, chr.GameID));
                if (bDrop && spawned is MonsterObject drop)
                {
                    drop.SetBodyMode(2);
                    summoner.LinkMob(MobLinkType.ShareDeath, drop);
                    drop.LinkMob(MobLinkType.Unlink, summoner);
                }
            }
        }
    }

    /// <summary>FindSummonPoint: the boss summon point of the name in the INS_DEFAULT group of _RefGameWorldNPC (CReferenceData::FindAA4Record), null without one.</summary>
    private RefGameWorldNpc? FindSummonPoint(string name)
    {
        if (!_game.Services.RefData.GameWorldNpcs.TryGetValue(SummonPointGroup, out List<RefGameWorldNpc>? rows))
            return null;
        foreach (RefGameWorldNpc row in rows)
        {
            if (string.Equals(row.Name, name, StringComparison.OrdinalIgnoreCase))
                return row;
        }
        return null;
    }

    // IsSameCode: CompareStringA ignoring case (NORM_IGNORECASE | SORT_STRINGSORT).
    private static bool IsSameCode(string code, string constant) => string.Equals(code, constant, StringComparison.OrdinalIgnoreCase);
}
