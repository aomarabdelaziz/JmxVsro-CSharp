using JmxVsro.GameServer;
using JmxVsro.GameServer.Ai;
using JmxVsro.GameServer.Ai.Tactics;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Cos;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.Tests;

// The AI leftovers: the AI navigation data of the dungeons (CAINavDataManager), the pet
// positioner (CPositioner), the summon skill kinds (CAISkill_Unique_Summon_*) and the monster
// link (CGObjMob::BreakMobLink).
internal static partial class GameServerTests
{
    // A synthetic AINavData file: version, header, region, blocks (ID, cells, edges, points,
    // portals), the fastest-cell table, then the end marker.
    private static byte[] AiNavDataFile(byte byVersion, ushort wRegionID, uint dwEnd, bool bTruncate = false)
    {
        using MemoryStream stream = new();
        using (BinaryWriter writer = new(stream, System.Text.Encoding.ASCII, true))
        {
            writer.Write(byVersion);
            writer.Write(0u);
            writer.Write(wRegionID);
            writer.Write(2u);
            for (uint b = 0; b < 2; ++b)
            {
                writer.Write(b);
                writer.Write(2u);
                writer.Write(1u);
                writer.Write(0u);
                writer.Write(0x00010002u);
                writer.Write(0u);
                writer.Write(0u);
                writer.Write(1u);
                writer.Write(1u);
                writer.Write((ushort)0);
                writer.Write((ushort)(1 - b));
                writer.Write((ushort)7);
            }
            writer.Write((ushort)0);
            writer.Write((ushort)1);
            writer.Write((ushort)0);
            writer.Write((ushort)0);
            writer.Write(dwEnd);
        }
        byte[] data = stream.ToArray();
        return bTruncate ? data[..(data.Length - 10)] : data;
    }

    public static void AiNavData()
    {
        using DiagScope diag = new();
        string dir = Path.Combine(Path.GetTempPath(), "JmxVsroAiNavData_" + Environment.ProcessId);
        Directory.CreateDirectory(dir);
        try
        {
            AiNavDataManager empty = new();
            Check(empty.LoadNavData(Path.Combine(dir, "none")) && diag.Logs.Contains("There are no AI_NAVIGATION data files.."), "no files: true");

            File.WriteAllBytes(Path.Combine(dir, "AINavData_1.dat"), AiNavDataFile(1, 0x8001, 0));
            AiNavDataManager mgr = new();
            Check(mgr.LoadNavData(dir) && diag.Logs.Contains("AI_NAVIGATION Data [AINavData_1.dat] Loaded"), "a file loaded");
            RefDungeon dungeon = mgr.FindDungeon(0x8001)!;
            Check(dungeon != null && dungeon.RegionID == 0x8001 && dungeon.BlockCount == 2, "the dungeon of the region");
            RefBlock block = dungeon!.GetBlock(1)!;
            Check(block.ID == 1 && block.CellCount == 2 && block.EdgeCount == 1, "the block");
            Check(block.GetPortalPoints(1, 0) == 0x00010002 && block.GetPortalPoints(0, 1) == 0, "the points (cur + dest * count)");
            Check(block.GetPortal(1) == new RefPortal(0, 0, 7) && block.GetPortal(0) == null, "the portal of cell 1");
            Check(dungeon.GetFastestCell(1, 0) == 1 && dungeon.GetFastestCell(0, 1) == 0, "the fastest cell");
            Check(diag.Asserts.Count == 0, "no asserts: " + string.Join(" | ", diag.Asserts));
            Check(dungeon.GetFastestCell(2, 0) == -1 && dungeon.GetBlock(2) == null && block.GetPortalPoints(2, 0) == 0xFFFFFFFF
                  && diag.Asserts.Count == 3, "out of range: asserted");
            diag.Asserts.Clear();

            // The same region twice, a wrong version, a wrong end marker, a short file.
            string twice = Path.Combine(dir, "twice.dat");
            File.WriteAllBytes(twice, AiNavDataFile(1, 0x8001, 0));
            Check(!mgr.LoadNavDataFile(twice) && diag.Logs.Contains($"Create New Dungeon failed!!! file [{twice}]"), "a region twice");
            File.WriteAllBytes(twice, AiNavDataFile(2, 0x8002, 0));
            Check(!mgr.LoadNavDataFile(twice) && diag.Logs.Contains("AINavData Version is not match!!!") && mgr.FindDungeon(0x8002) == null, "the version");
            File.WriteAllBytes(twice, AiNavDataFile(1, 0x8003, 5));
            Check(!mgr.LoadNavDataFile(twice) && diag.Logs.Contains($"Invalid NavDataFile [{twice}]") && mgr.FindDungeon(0x8003) != null, "the end marker");
            File.WriteAllBytes(twice, AiNavDataFile(1, 0x8004, 0, true));
            int nInvalid = diag.Logs.Count(l => l == $"Invalid NavDataFile [{twice}]");
            Check(!mgr.LoadNavDataFile(twice) && diag.Logs.Count(l => l == $"Invalid NavDataFile [{twice}]") == nInvalid + 1, "a short file");
            string missing = Path.Combine(dir, "missing.dat");
            Check(!mgr.LoadNavDataFile(missing) && diag.Logs.Contains($"Load NavData [{missing}] Failed!!!"), "a missing file");

            // LoadNavData stops at the first failure.
            File.WriteAllBytes(Path.Combine(dir, "AINavData_2.dat"), AiNavDataFile(3, 0x8005, 0));
            Check(!new AiNavDataManager().LoadNavData(dir) && diag.Logs.Contains("Failed To Load AI_NAVIGATION Data File! [AINavData_2.dat]"), "a failed file");
        }
        finally
        {
            foreach (string file in Directory.GetFiles(dir))
                File.Delete(file);
            Directory.Delete(dir);
        }
    }

    public static void AiPositionerSummonAndMobLink()
    {
        if (!HasLocalMapData())
            return;
        using DiagScope diag = new();
        uint dwNow = 400000;
        var (game, _, who, mobRef) = AiGame(() => dwNow);
        game.AI.Update();
        PlayerCharacter pc = who.Pc;
        RefTactics tactics = new() { TacticsID = 9311, Dw04 = AiMobRef };
        MonsterObject mob1 = (MonsterObject)game.SpawnObject(1, 1, mobRef, null, tactics, pc.Place, 0f, 0)!;
        MonsterObject mob2 = (MonsterObject)game.SpawnObject(1, 1, mobRef, null, tactics, pc.Place, 0f, 0)!;
        AiTactics ai1 = mob1.Tactics!, ai2 = mob2.Tactics!;

        // The positioner: a free direction slot, then the nearest free one; Leave frees only its own.
        Positioner positioner = pc.CosMgr.Positioner;
        Check(positioner.Count == 0, "an empty positioner");
        int nSlot1 = positioner.TakeAround(pc.Place, ai1);
        Check(nSlot1 is >= 0 and < Positioner.SlotCount && positioner.GetSlot(nSlot1) == ai1 && ai1.DwE4 == (uint)nSlot1 && positioner.Count == 1, "the first slot");
        int nSlot2 = positioner.TakeAround(pc.Place, ai2);
        Check(nSlot2 != nSlot1 && positioner.GetSlot(nSlot2) == ai2 && ai2.DwE4 == (uint)nSlot2 && positioner.Count == 2, "a second slot");
        int nStep = 0;
        int nFree = positioner.FindFreeSlot(ref nStep, nSlot1);
        Check(nStep == 1 && nFree != nSlot1 && nFree != nSlot2 && positioner.GetSlot(nFree) == null, "a free slot next to it");
        positioner.Leave((uint)nSlot1, ai2);
        Check(positioner.Count == 2, "another's slot is kept");
        positioner.Take((uint)nSlot1, ai1, pc.Place);
        Check(positioner.Count == 2 && positioner.GetSlot((int)ai1.DwE4) == ai1, "Take: left and taken again");
        positioner.Leave(ai1.DwE4, ai1).Leave(ai2.DwE4, ai2);
        Check(positioner.Count == 0, "both left");

        // The summon kinds of the summoning tactics.
        MonsterObject summonA = (MonsterObject)game.SpawnObject(1, 1, mobRef, null, new RefTactics { TacticsID = 0x21, Dw04 = AiMobRef }, pc.Place, 0f, 0)!;
        MonsterObject summonB = (MonsterObject)game.SpawnObject(1, 1, mobRef, null, new RefTactics { TacticsID = 0x9A, Dw04 = AiMobRef }, pc.Place, 0f, 0)!;
        MonsterObject summonC = (MonsterObject)game.SpawnObject(1, 1, mobRef, null, new RefTactics { TacticsID = 38690, Dw04 = AiMobRef }, pc.Place, 0f, 0)!;
        Check(summonA.Tactics!.Skill is AiSkillSummonA && summonB.Tactics!.Skill is AiSkillSummonB && summonC.Tactics!.Skill is AiSkillSummonC
              && ai1.Skill.GetType() == typeof(AiSkill), "the summon kind by tactics ID");
        AiSkillSummonA skillA = (AiSkillSummonA)summonA.Tactics!.Skill;
        Check(skillA.SummonSkills.Count == 4 && skillA.SummonSkills.All(s => s == null), "four empty grade slots (no summon skill)");

        // The monster link: a shared death kills the partner; kind 1 only unlinks.
        mob1.LinkMob(MobLinkType.ShareDeath, mob2);
        mob2.LinkMob(MobLinkType.ShareDeath, mob1);
        Check(mob1.HasLinkedMob && mob1.LinkedMob == mob2 && mob1.LinkType == MobLinkType.ShareDeath, "linked");
        mob1.TakeDamage(game, pc, mob1.MaxHP, 0, CharacterObject.HitKindSkill);
        Check(mob1.LifeState == 2 && mob2.LifeState == 2 && !mob1.HasLinkedMob && !mob2.HasLinkedMob, "the partner shares the death");

        MonsterObject mob3 = (MonsterObject)game.SpawnObject(1, 1, mobRef, null, tactics, pc.Place, 0f, 0)!;
        MonsterObject mob4 = (MonsterObject)game.SpawnObject(1, 1, mobRef, null, tactics, pc.Place, 0f, 0)!;
        mob3.LinkMob(MobLinkType.Unlink, mob4);
        mob4.LinkMob(MobLinkType.Unlink, mob3);
        mob3.TakeDamage(game, pc, mob3.MaxHP, 0, CharacterObject.HitKindSkill);
        Check(mob3.LifeState == 2 && mob4.LifeState != 2 && !mob3.HasLinkedMob && !mob4.HasLinkedMob, "kind 1: unlinked, alive");
        CheckNoAiAsserts(diag);
    }
}
