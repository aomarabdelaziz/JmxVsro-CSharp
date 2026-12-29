using System.Numerics;
using System.Reflection;
using JmxVsro.BSNet;
using JmxVsro.GameServer;
using JmxVsro.GameServer.Ai;
using JmxVsro.GameServer.Ai.Tactics;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Skills;
using JmxVsro.NavMesh;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.Tests;

// Phase 4 (the AI fan-out): the monsters' tactics (AI::CTactics), their states, actions, timers
// and squads, the commands they push and the NPC pump that runs them.
internal static partial class GameServerTests
{
    private const int AiMobRef = 9260, AiAttackSkill = 9261, AiSelfSkill = 9262;

    // The default skills of a reference character (read from the database; set here for the tests).
    private static void SetDefaultSkills(RefObjChar refChar, params int[] skills)
    {
        int[] arr = (int[])typeof(RefObjChar).GetField("_defaultSkill", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(refChar)!;
        for (int i = 0; i < skills.Length; i++)
            arr[i] = skills[i];
    }

    public static void AiTimersAndDirections()
    {
        // The timers of the first list fire at their first check, then every interval.
        AiTimeManager timers = new();
        timers.Initialize();
        timers.SetTimer(1000, 1, 0, 5000, false);
        Check(timers.CheckTimer(1, 5000), "a timer just set fires at once");
        Check(!timers.CheckTimer(1, 5999) && timers.CheckTimer(1, 6000), "then every 1000 ms");

        // The 36 obstacle directions (5 + 10 n degrees) and their index.
        for (int n = 0; n < 36; n++)
        {
            Vector3 dir = SquadManager.MakeYawDirection(5 + 10 * n);
            Check(Math.Abs(dir.Length() - 1f) < 1e-5f && dir.Y == 0f, "a unit yaw direction " + n);
        }
        // The index is the angle of the reversed vector: +X reversed is 180 degrees (18).
        Check(GameAI.GetDirectionIndex(new Vector3(1f, 0f, 0f)) == 18, "+X: 18");
        Check(GameAI.GetDirectionIndex(new Vector3(-1f, 0f, 0f)) == 0, "-X: 0");
        // The squad slot of an offset (45 degree sectors, GS-1050).
        Check(Squad.GetDirectionSlot(Vector3.Zero) == 0, "no offset: slot 0");
        Check(Squad.GetDirectionSlot(new Vector3(-1f, 0f, 0f)) == 0 && Squad.GetDirectionSlot(new Vector3(1f, 0f, 0f)) == 4,
              "the offset reversed: -X slot 0, +X slot 4");
        // The custom states of the summoning tactics.
        Check(AiStateManager.HasCustomStates(241) && AiStateManager.HasCustomStates(2928) && !AiStateManager.HasCustomStates(9300),
              "the SHYTAN tactics");
        Check(AiTactics.GetRandomDelay(4) is >= 3000 and <= 5000 && AiTactics.GetRandomDelay(5) == 50000, "the random delays");
    }

    // A game with a player at x 1000 and a monster reference with an attack and a self skill.
    private static (Game Game, RecordingLink Blocks, TradePlayer Who, RefObjChar MobRef) AiGame(Func<uint> tick)
    {
        var (game, services, _, blocks, _) = TradeGame(tick);
        ReferenceData refData = services.RefData;
        EnsureLevelRows(refData);
        if (refData.FindSkill(AiAttackSkill) == null)
        {
            refData.AddSkill(new RefSkill
            {
                ID = AiAttackSkill, BasicCode = "SKILL_MOB_AI_TEST", BasicActivity = 1, ActionRange = 30, AIAttackChance = 10,
                ActionReuseDelay = 1000, TargetGroupEnemyP = 1, ReqCastWeapon1 = 0xFF, ReqCastWeapon2 = 0xFF,
            });
            refData.AddSkill(new RefSkill
            {
                ID = AiSelfSkill, BasicCode = "SKILL_MOB_AI_SELF", BasicActivity = 1, AISkillType = (byte)'S',
                ReqCastWeapon1 = 0xFF, ReqCastWeapon2 = 0xFF,
            });
        }
        RefObjChar mobRef = new()
        {
            ID = AiMobRef, CodeName128 = "MOB_AI_TEST", TypeID = RefTypeID.Pack(0, 1, 1, 2, 1, 1), Lvl = 1, MaxHP = 1000,
            ExpToGive = 1, Speed1 = 20, Speed2 = 60,
        };
        SetDefaultSkills(mobRef, AiAttackSkill, AiSelfSkill);
        refData.AddRefObj(mobRef);
        TradePlayer who = TradeEnter(game, services, 1, "Target", 1000f, 0);
        who.Pc.UpdateLevelData(refData);
        return (game, blocks, who, mobRef);
    }

    // No assert but the skill system's (the test data has no MOB_AUTOMOB).
    private static void CheckNoAiAsserts(DiagScope diag)
    {
        var asserts = diag.Asserts.Where(a => !a.StartsWith("SkillSystem_Initialize")).ToList();
        Check(asserts.Count == 0, "no asserts: " + string.Join(" | ", asserts));
    }

    // The commands the tactics queued since the last call (taken out of the queue).
    private static List<Msg> AiCommands(AiTactics tactics)
    {
        List<Msg> list = [];
        while (tactics.TryPopCommand(out Msg msg))
            list.Add(msg);
        return list;
    }

    public static void AiSpawnIdleAndLeave()
    {
        if (!HasLocalMapData())
            return;
        using DiagScope diag = new();
        uint dwNow = 200000;
        var (game, blocks, who, mobRef) = AiGame(() => dwNow);
        game.AI.Update();
        RefTactics tactics = new() { TacticsID = 9301, Dw04 = AiMobRef };
        MonsterObject mob = (MonsterObject)game.SpawnObject(1, 1, mobRef, null, tactics, who.Pc.Place, 0f, 0)!;
        AiTactics ai = mob.Tactics!;
        Check(ai.Owner == mob && ai.Ref == tactics && game.AI.Tactics[ai.ID] == ai, "the monster has its tactics");
        Check(mob.LearnedSkills.Contains((uint)AiAttackSkill) && mob.LearnedSkills.Contains((uint)AiSelfSkill), "the default skills are learned");
        Check(ai.CurrentState!.GetStateID() == AiStateID.Spawn && ai.Started, "SPAWN after Start");
        Check(ai.GetAction(4) == ActionKind.None && ai.GetAction(0) == ActionKind.Act_5472A0 && ai.GetAction(11) == ActionKind.Act_548BE0,
              "the actions (no scan range: no scan)");
        Check(ai.HomeRadius == 200f && ai.HomePlace.SamePosition(who.Pc.Place), "the home of a monster without a nest");

        // SPAWN's self skills: 0x7070 {skill, 0}.
        List<Msg> cmds = AiCommands(ai);
        Check(cmds.Count == 1 && cmds[0].Opcode == 0x7070, "one self skill command");
        Check(cmds[0].ReadUInt32() == AiSelfSkill && cmds[0].ReadByte() == 0 && cmds[0].UnreadSize == 0, "{self skill, 0}");

        // Three seconds later SPAWN goes to IDLE.
        dwNow += 2000;
        game.AI.Update();
        Check(ai.CurrentState!.GetStateID() == AiStateID.Spawn, "still SPAWN at 2 s");
        dwNow += 1500;
        game.AI.Update();
        Check(ai.CurrentState!.GetStateID() == AiStateID.Idle, "IDLE after 3 s");

        // The emotion command of the tactics runs through the NPC pump: 0x3091 {game ID, emotion}.
        TradeBlocks(blocks);
        ai.PushByteCmd(0x3091, 1);
        game.PumpNpcCommands(mob);
        var block = TradeBlocks(blocks).Where(m => m.Opcode == 0x3091).ToList();
        Check(block.Count == 1 && BitConverter.ToUInt32(block[0].Payload, 0) == mob.GameID && block[0].Payload[4] == 1, "0x3091 to the region");

        // A command without a handler: logged, the monster leaves.
        ai.PushCmd(new Msg(0x7099));
        game.PumpNpcCommands(mob);
        Check(mob.LifeState == 3 && diag.Logs.Any(l => l.StartsWith("Unhandled Game SR_MSG: 0x7099")), "an unhandled command");

        // The update removes it: the tactics is destroyed (reset) and goes at the next AI pass.
        game.Update(0.05f);
        Check(mob.Tactics == null && ai.Owner == null && game.AI.Tactics.ContainsKey(ai.ID), "destroyed, still in the map");
        game.AI.Update();
        Check(!game.AI.Tactics.ContainsKey(ai.ID), "deleted at the next AI pass");
        CheckNoAiAsserts(diag);
    }

    public static void AiScanBattleAndSkill()
    {
        if (!HasLocalMapData())
            return;
        using DiagScope diag = new();
        uint dwNow = 300000;
        var (game, blocks, who, mobRef) = AiGame(() => dwNow);
        game.AI.Update();
        PlayerCharacter pc = who.Pc;
        RefTactics tactics = new() { TacticsID = 9302, Dw04 = AiMobRef, Dw14 = 150, B18 = 0, B79 = 1, Dw7C = 400 };
        NavPlace place = pc.Place;
        MonsterObject mob = (MonsterObject)game.SpawnObject(1, 1, mobRef, null, tactics, place, 0f, 0)!;
        AiTactics ai = mob.Tactics!;
        Check(ai.GetAction(4) == ActionKind.Act_5478F0 && ai.HomeRange == mob.BCRadius + 150f, "a scan range: the scan action");
        AiCommands(ai);

        // SPAWN, then IDLE scans: the player in range becomes the target, BATTLE with a squad.
        dwNow += 3100;
        game.AI.Update();
        Check(ai.CurrentState!.GetStateID() == AiStateID.Idle, "IDLE");
        dwNow += 100;
        game.AI.Update();
        Check(ai.CurrentState!.GetStateID() == AiStateID.Battle && ai.Targets[0].ID == pc.GameID, "the scan finds the player: BATTLE");
        Squad squad = game.AI.SquadManager.FindSquad(pc.GameID)!;
        Check(ai.Squad == squad && squad.Members.ContainsKey(ai.ID), "the tactics joined the player's squad");

        // BATTLE: the attack skill at the target, 0x7070 {skill, 1, target}.
        List<Msg> skillCmds = [];
        for (int i = 0; i < 5 && skillCmds.Count == 0; i++)
        {
            dwNow += 300;
            game.AI.Update();
            skillCmds = [.. AiCommands(ai).Where(m => m.Opcode == 0x7070)];
        }
        Check(skillCmds.Count == 1, "an attack command");
        Msg cmd = skillCmds[0];
        Check(cmd.ReadUInt32() == AiAttackSkill && cmd.ReadByte() == 1 && cmd.ReadUInt32() == pc.GameID && cmd.UnreadSize == 0,
              "{attack skill, 1, the player}");
        Check(ai.Skill.Current?.ID == AiAttackSkill && ai.Skill.Delay >= 1000, "the current skill and its delay");
        // The pump runs it: the cast of the monster at the player (0xB070 {1, ...} to the region).
        TradeBlocks(blocks);
        ai.PushCmd(cmd);
        game.PumpNpcCommands(mob);
        var casts = TradeBlocks(blocks).Where(m => m.Opcode == 0xB070).ToList();
        Check(casts.Count == 1 && casts[0].Payload[0] == 1 && BitConverter.ToUInt32(casts[0].Payload, 3) == AiAttackSkill
              && BitConverter.ToUInt32(casts[0].Payload, 7) == mob.GameID, "the monster's cast " + string.Join(",", casts.Select(c => Convert.ToHexString(c.Payload))));

        // The squad area of a monster's skill takes the other members of the target's squad.
        MonsterObject mob2 = (MonsterObject)game.SpawnObject(1, 1, mobRef, null, tactics, place, 0f, 0)!;
        Check(mob2.Tactics!.SetTarget(pc.GameID, 1) && squad.Members.Count == 2, "a second member");
        Check(game.AI.SquadManager.FindSquad(pc.GameID) == squad, "one squad per target");

        // The monster's IsEnemy of a target in body mode 6: only with the AI flag 0x200.
        pc.SetStateByte(PlayerStateByte.BodyMode, 6);
        Check(!mob.IsEnemyDefault(pc, 0), "body mode 6: no enemy without the flag");
        RefTactics flagged = new() { TacticsID = 9303, Dw04 = AiMobRef, Dw90 = 0x200 };
        MonsterObject mob3 = (MonsterObject)game.SpawnObject(1, 1, mobRef, null, flagged, place, 0f, 0)!;
        Check(mob3.IsEnemyDefault(pc, 0) && ai.IsValidTarget(pc) == false && mob3.Tactics!.IsValidTarget(pc), "the flag 0x200 takes it");
        pc.SetStateByte(PlayerStateByte.BodyMode, 0);

        // The damage event (event 2) of an attack on the monster in BATTLE: the aggro of the attacker.
        int nAggro = ai.Targets[0].Aggro;
        ai.OnEvent(2, 0, 0, new AiDamageEvent { SourceID = pc.GameID, Damage = 10, Aggro = 25 });
        Check(ai.Targets[0].Aggro == nAggro + 25 && ai.Targets[0].Dw04 >= 10 && ai.DamageSum >= 10, "the aggro and the damage of the attacker");

        // The death: event 0 of the tactics (DEAD) and the squad left.
        mob2.TakeDamage(game, pc, mob2.MaxHP, 0, CharacterObject.HitKindSkill);
        Check(mob2.LifeState == 2 && mob2.Tactics!.CurrentState!.GetStateID() == AiStateID.Dead, "a dead monster's tactics is DEAD");
        Check(!squad.Members.ContainsKey(mob2.Tactics!.ID), "the dead monster left the squad");
        CheckNoAiAsserts(diag);
    }

    public static void AiCallForHelpAndMove()
    {
        if (!HasLocalMapData())
            return;
        using DiagScope diag = new();
        uint dwNow = 400000;
        var (game, blocks, who, mobRef) = AiGame(() => dwNow);
        game.AI.Update();
        PlayerCharacter pc = who.Pc;
        RefTactics tactics = new() { TacticsID = 9304, Dw04 = AiMobRef };
        NavPlace place = pc.Place;
        MonsterObject caller = (MonsterObject)game.SpawnObject(1, 1, mobRef, null, tactics, place, 0f, 0)!;
        MonsterObject helper = (MonsterObject)game.SpawnObject(1, 1, mobRef, null, tactics, place, 0f, 0)!;
        AiTactics callerAi = caller.Tactics!, helperAi = helper.Tactics!;
        AiCommands(callerAi);
        AiCommands(helperAi);

        // The call for help: AI message 1 to the monsters around, the emotion 12 of the caller.
        Check(callerAi.SetTarget(pc.GameID, 1), "the caller's target");
        callerAi.CallForHelp();
        List<Msg> cmds = AiCommands(callerAi);
        Check(cmds.Count == 1 && cmds[0].Opcode == 0x704F && cmds[0].ReadByte() == 12, "0x704F {12}");
        AiMsg? msg = helperAi.PendingMsg;
        Check(msg != null && msg.Type == 1 && callerAi.PendingMsg == null, "the helper has AI message 1");
        msg!.BeginRead();
        Check(msg.ReadByte() == 0 && msg.ReadUInt32() == caller.GameID && msg.ReadUInt32() == 9304 && msg.ReadByte() == caller.Level
              && msg.ReadUInt32() == pc.GameID, "{Ab20[1], caller, TacticsID, level, target}");
        // The helper (100 % HP, same tactics) takes the target at its next pass.
        dwNow += 100;
        game.AI.Update();
        Check(helperAi.CurrentState!.GetStateID() == AiStateID.Battle && helperAi.Targets[0].ID == pc.GameID && helperAi.CalledHelp,
              "the helper joins the battle");

        // A move command through the pump: 0xB021 to the region and event 6 (MOVING keeps its state).
        TradeBlocks(blocks);
        helperAi.SendMoveCmd(new Vector3(1f, 0f, 0f), 20f);
        game.PumpNpcCommands(helper);
        var moves = TradeBlocks(blocks).Where(m => m.Opcode == 0xB021).ToList();
        Check(moves.Count == 1 && BitConverter.ToUInt32(moves[0].Payload, 0) == helper.GameID && helper.Movement.IsMoving, "0xB021 of the move");
        // The stop: 0x7023 is skipped while moving by destination.
        helperAi.SendTurnCmd(new Vector3(0f, 0f, 1f));
        game.PumpNpcCommands(helper);
        Check(helper.Movement.IsMoving, "a stop does not end a move by destination");
        CheckNoAiAsserts(diag);
    }
}

internal static partial class GameServerTests
{
    // The navigator's and the auto command actor's commands of an NPC go to its tactics (its
    // m_pCmdSource): a pet's walk to an item was dropped before, the pet stood in PICKITEM.
    public static void AiNpcPushCommand()
    {
        if (!HasLocalMapData())
            return;
        using DiagScope diag = new();
        uint dwNow = 200000;
        var (game, _, who, mobRef) = AiGame(() => dwNow);
        game.AI.Update();
        RefTactics tactics = new() { TacticsID = 9302, Dw04 = AiMobRef };
        MonsterObject mob = (MonsterObject)game.SpawnObject(1, 1, mobRef, null, tactics, who.Pc.Place, 0f, 0)!;
        AiTactics ai = mob.Tactics!;
        AiCommands(ai);
        Msg move = new(0x7021);
        move.WriteByte(1);
        Check(AutoCommandActor.PushCommand(mob, move), "an NPC's command is pushed");
        List<Msg> cmds = AiCommands(ai);
        Check(cmds.Count == 1 && ReferenceEquals(cmds[0], move) && cmds[0].ReadPos == Msg.HeaderSize, "queued on its tactics");
        mob.Tactics = null;
        Check(!AutoCommandActor.PushCommand(mob, new Msg(0x7021)), "no tactics: dropped");
        mob.Tactics = ai;
    }
}
