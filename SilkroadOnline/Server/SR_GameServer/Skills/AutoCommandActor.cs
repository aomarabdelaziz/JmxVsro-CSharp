using JmxVsro.GameServer.Commands;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Params;
using JmxVsro.GameServer.Util;
using JmxVsro.NavMesh;

namespace JmxVsro.GameServer.Skills;

/// <summary>
/// CGCharAutoCommandActor (GCharAutoCommandActor.cpp, CGObjChar +0x1BC0): the automatic commands
/// (attack, pick up, trace, skill, buff cancel) that the client queues with 0x7074 and the server
/// carries out over several updates: the actor walks its owner into range with the
/// <see cref="AutoNavigator"/> and casts by pushing 0x7070 to the owner's command source.
/// </summary>
/// <remarks>
/// <para>The calls that look up objects or casts take the <see cref="Game"/>; the actor keeps no
/// reference to it. Deviation: <see cref="RefreshRange"/>, called by the equipment code that has
/// no game, marks the ranges and the next <see cref="Update"/> computes them (at most one frame
/// later; the original computes them at once).</para>
/// <para>The ride's move command 0x70C5 is the navigator's (<see cref="AutoNavigator"/>).</para>
/// </remarks>
public sealed class AutoCommandActor
{
    /// <summary>The answer to 0x7074: result (1 queued, 2 ended, 3 refused), the count, [error].</summary>
    public const ushort MsgResult = 0xB074;
    /// <summary>The request.</summary>
    public const ushort MsgRequest = 0x7074;
    /// <summary>The refusal of a request.</summary>
    public const ushort ErrorRefused = 0x4004;

    private readonly CharacterObject _owner;
    // +04 m_listCmd: at most two commands (a running one and the next).
    private readonly List<AutoCommand> _commands = [];
    // +14 m_dwLastUpdate: Update runs every 30 ms.
    private uint _lastUpdate;
    // RefreshRange waits for the next Update (see the remarks).
    private bool _refreshRange;

    internal AutoCommandActor(CharacterObject owner) => _owner = owner;

    /// <summary>+18 m_dwRequestTime: the tick of the last request.</summary>
    public uint RequestTime { get; private set; }

    /// <summary>The queued commands, the running one first.</summary>
    public IReadOnlyList<AutoCommand> Commands => _commands;

    /// <summary>CGCharAutoCommandActor::IsChainRunning (j_STL_list_Xran_60): the first command runs a skill chain.</summary>
    public bool IsChainRunning => _commands.Count != 0 && _commands[0].ChainSkill != null;

    // ------------------------------------------------------------------------------------------
    // The queue

    private void PopFront()
    {
        if (_commands.Count == 0)
            Diagnostics.AssertFail("CGCharAutoCommandActor::PopFront");
        else
            _commands.RemoveAt(0);
    }

    private void PopBack()
    {
        if (_commands.Count == 0)
            Diagnostics.AssertFail("CGCharAutoCommandActor::PopBack");
        else
            _commands.RemoveAt(_commands.Count - 1);
    }

    /// <summary>CGCharAutoCommandActor::SendResult (sub_4AD270): 0xB074 {result, count, [error for 3]} to a player.</summary>
    private void SendResult(byte byResult, ushort wError)
    {
        if (_owner is not PlayerCharacter player)
        {
            Diagnostics.AssertFail("CGCharAutoCommandActor::SendResult: not a player");
            return;
        }
        if (player.AllocClientMsg(MsgResult) is not { } msg)
            return;
        msg.WriteByte(byResult).WriteByte(unchecked((byte)_commands.Count));
        if (byResult == 3)
            msg.WriteUInt16(wError);
        player.SendClientMsg(msg);
    }

    /// <summary>CGCharAutoCommandActor::EndFirst (sub_4AD390): the first command ends, the navigator stops, 0xB074 {2}.</summary>
    private void EndFirst()
    {
        if (_commands.Count == 0)
            return;
        PopFront();
        _owner.Navigator.Stop(true);
        if (_owner is PlayerCharacter)
            SendResult(2, 0);
    }

    /// <summary>
    /// CGCharAutoCommandActor::Stop (sub_4AD320): every command ends (0xB074 {2} to a player); with
    /// a command source: it hears event 0x10 (a player's answers nothing, an NPC's tactics passes it
    /// to its state, <see cref="CommandEvent"/>) and with <paramref name="bStopMove"/> the
    /// navigator stops too.
    /// </summary>
    public void Stop(bool bStopMove)
    {
        if (_commands.Count != 0)
        {
            _commands.Clear();
            if (_owner is PlayerCharacter)
                SendResult(2, 0);
        }
        if (_owner is PlayerCharacter { CommandSource: not null } || _owner is Objects.Npc.NpcObject { Tactics: not null })
        {
            CommandEvent(0x10, null, 0);
            if (bStopMove)
                _owner.Navigator.Stop(true);
        }
    }

    // m_pCmdSource->OnEvent of the owner: a player's net source answers nothing; an NPC's tactics
    // passes the event (with the command) to its state.
    private void CommandEvent(int nEvent, AutoCommand? cmd, uint dwParam2)
    {
        if (_owner is Objects.Npc.NpcObject { Tactics: { } tactics })
            tactics.OnEvent(nEvent, 0, dwParam2, cmd);
    }

    /// <summary>CGCharAutoCommandActor::OnMotionChange (sub_4AD300): sitting down (motion 4) ends the commands.</summary>
    public void OnMotionChange(byte byMotion)
    {
        if (byMotion == 4 && _commands.Count != 0)
            Stop(true);
    }

    /// <summary>
    /// CGCharAutoCommandActor::RefreshRange (sub_4AEE20, after a weapon change): the ranges of the
    /// first command again; a navigator on its target gets them. Computed by the next
    /// <see cref="Update"/> (see the remarks of the class).
    /// </summary>
    public void RefreshRange() => _refreshRange = true;

    // ------------------------------------------------------------------------------------------
    // The request

    /// <summary>CGObjPC::OnCmd's 0x7074 (OnRequest with bReject): the request is skipped and refused.</summary>
    public void Reject(Msg msg)
    {
        msg.SkipRemaining();
        SendResult(3, ErrorRefused);
    }

    /// <summary>
    /// CGCharAutoCommandActor::OnRequest (sub_4ACC40): operation 2 cancels (the second command, or
    /// all unless a skill waits or chains: 0x4004); operation 3 stops the commands first. Then the
    /// kind (more than 5, or an attack / skill of a riding player: 0x4004), the skill (usable, or
    /// any for a cancel with its 'lnks' action ID), the target block (body mode 6 adds flag 0x10).
    /// A skill without 'onff' is checked at once (0x37; its error goes as 0xB070); the same skill
    /// running, or the same item picked up, is refused. The command is queued
    /// (<see cref="Push"/>), 0xB074 {1}.
    /// </summary>
    public void OnRequest(Game game, Msg msg)
    {
        SkillEngine engine = game.SkillEngine;
        uint dwNow = game.TickCount;
        byte byOp = msg.ReadByte();
        if (byOp == 2)
        {
            int nCount = _commands.Count;
            if (nCount != 0)
            {
                if (nCount != 1)
                {
                    PopBack();
                    SendResult(2, 0);
                    return;
                }
                AutoCommand first = _commands[0];
                if (first.Type == AutoCommandType.Skill && (first.State == AutoCommandState.Wait || first.ChainSkill != null))
                {
                    SendResult(3, ErrorRefused);
                    return;
                }
            }
            Stop(true);
            SendResult(2, 0);
            return;
        }
        if (byOp == 3)
            Stop(false);

        byte byType = msg.ReadByte();
        if (byType > 5)
        {
            Diagnostics.AssertFail("CGCharAutoCommandActor::OnRequest: kind " + byType);
            msg.SkipRemaining();
            SendResult(3, ErrorRefused);
            return;
        }
        if (byType is AutoCommandType.Attack or AutoCommandType.Skill && _owner.IsRiding)
        {
            msg.SkipRemaining();
            SendResult(3, ErrorRefused);
            return;
        }

        AutoCommand cmd = new() { Type = byType };
        RequestTime = dwNow;
        if (byType is AutoCommandType.Skill or AutoCommandType.CancelBuff)
        {
            uint dwSkillID = msg.ReadUInt32();
            SkillData? skill;
            if (byType == AutoCommandType.Skill)
            {
                skill = engine.FindUsableSkill(_owner, dwSkillID);
            }
            else
            {
                skill = game.Skills.Find(dwSkillID);
                if (skill == null)
                {
                    SendResult(3, ErrorRefused);
                    return;
                }
                if (skill.Params.Has(SkillSlot.Lnks))
                    cmd.BuffArg = msg.ReadUInt32();
            }
            if (skill == null)
            {
                SendResult(3, ErrorRefused);
                return;
            }
            cmd.Skill = skill;
        }

        cmd.Target = new SkillTargetBlock();
        cmd.Target.Read(msg, true);
        if ((cmd.Target.Flag & SkillTargetFlags.Target) != 0 && cmd.Target.Targets.Count > 1)
            Diagnostics.AssertFail("CGCharAutoCommandActor::OnRequest: targets");
        cmd.SetState(AutoCommandState.New, dwNow);
        if (_owner.BodyMode == 6)
            cmd.Target.Flag |= SkillTargetFlags.BodyMode6;

        if (byType == AutoCommandType.Skill)
        {
            SkillData skill = cmd.Skill!;
            if (!skill.Params.Has(SkillSlot.Onff))
            {
                ushort wError = engine.CheckPreEngage(_owner, cmd.Target, 0x37, skill);
                if (wError != 0)
                {
                    SkillEngine.SendError(_owner, wError);
                    SendResult(3, ErrorRefused);
                    return;
                }
            }
            if (_commands.Count != 0)
            {
                AutoCommand first = _commands[0];
                if (first.Type == AutoCommandType.Skill && first.Skill?.ID == skill.ID
                    && first.State is AutoCommandState.New or AutoCommandState.Approach or AutoCommandState.Execute or AutoCommandState.Wait)
                {
                    SendResult(3, ErrorRefused);
                    return;
                }
            }
        }
        else if (byType == AutoCommandType.Pickup && _commands.Count != 0)
        {
            AutoCommand first = _commands[0];
            if (first.Type == AutoCommandType.Pickup && first.Target?.TargetID == cmd.Target.TargetID)
            {
                if (_owner is PlayerCharacter)
                    SendResult(3, ErrorRefused);
                return;
            }
        }

        ushort wPushError = Push(game, cmd);
        if (wPushError != 0)
        {
            SendResult(3, wPushError);
            return;
        }
        if (_owner is PlayerCharacter)
            SendResult(1, 0);
    }

    /// <summary>
    /// CGCharAutoCommandActor::RunInstant (sub_4AD870): a skill that is not of activity 2 runs at
    /// once (Init, then Execute); true when the command is done, with the error (0x4002 without a
    /// skill, 0x4004 when Init refuses).
    /// </summary>
    private bool RunInstant(Game game, AutoCommand cmd, ref ushort wError)
    {
        if (cmd.Type != AutoCommandType.Skill)
            return false;
        if (cmd.Skill == null)
        {
            wError = 0x4002;
            return true;
        }
        if (cmd.Skill.Ref.BasicActivity == 2)
            return false;
        cmd.SetState(AutoCommandState.Init, game.TickCount);
        if (!Handle(game, cmd, ref wError))
        {
            wError = ErrorRefused;
            return true;
        }
        cmd.SetState(AutoCommandState.Execute, game.TickCount);
        Handle(game, cmd, ref wError);
        return true;
    }

    /// <summary>
    /// CGCharAutoCommandActor::Push (sub_4AD630): an instant skill runs (<see cref="RunInstant"/>);
    /// else the command is queued: alone, after a trace (which ends with the navigator), replacing
    /// commands not yet executing, or as the second behind an executing / waiting one (a second
    /// already there goes). 0 or the error (1 for a first command in another state).
    /// </summary>
    private ushort Push(Game game, AutoCommand cmd)
    {
        ushort wError = 0;
        if (RunInstant(game, cmd, ref wError))
            return wError;
        if (_commands.Count == 0)
        {
            _commands.Add(cmd);
            return 0;
        }
        AutoCommand first = _commands[0];
        if (first.Type == AutoCommandType.Trace)
        {
            _owner.Navigator.Stop(true);
            _commands.Clear();
            _commands.Add(cmd);
            return 0;
        }
        switch (first.State)
        {
            case AutoCommandState.New:
            case AutoCommandState.Approach:
                _commands.Clear();
                _commands.Add(cmd);
                return 0;
            case AutoCommandState.Execute:
            case AutoCommandState.Wait:
                if (_commands.Count == 2)
                    PopBack();
                _commands.Add(cmd);
                return 0;
            default:
                return 1;
        }
    }

    // ------------------------------------------------------------------------------------------
    // The update

    /// <summary>
    /// CGCharAutoCommandActor::Update (sub_4AD7A0, every 30 ms; not in motion 11): a new first
    /// command is initialised by its handler, then the handler runs for its state. A handler that
    /// fails ends the command (<see cref="EndFirst"/>). 0 nothing to do or ended, 1 running, 2 the
    /// handler failed.
    /// </summary>
    public int Update(Game game, out ushort wError)
    {
        wError = 0;
        if (_refreshRange)
        {
            _refreshRange = false;
            ApplyRefreshRange(game);
        }
        if (_commands.Count == 0)
            return 0;
        uint dwNow = game.TickCount;
        if (unchecked(dwNow - _lastUpdate) < 30)
            return 1;
        _lastUpdate = dwNow;
        if (_owner.MotionState == 11)
            return 1;

        AutoCommand cmd = _commands[0];
        if (cmd.State == AutoCommandState.New)
        {
            cmd.State = AutoCommandState.Init;
            if (cmd.Target == null || cmd.Type is < 1 or > 5)
            {
                EndFirst();
                return 0;
            }
            if (!Handle(game, cmd, ref wError))
            {
                EndFirst();
                return 2;
            }
        }
        // A handler may have changed the queue (a trace or an attack pushed); the original goes on
        // with the command it took.
        if (cmd.Target == null || cmd.Type is < 1 or > 5)
        {
            EndFirst();
            return 0;
        }
        if (!Handle(game, cmd, ref wError))
        {
            EndFirst();
            return 2;
        }
        return 1;
    }

    // The handler of the kind (m_apfnHandler).
    private bool Handle(Game game, AutoCommand cmd, ref ushort wError) => cmd.Type switch
    {
        AutoCommandType.Attack => HandleAttack(game, cmd),
        AutoCommandType.Pickup => HandlePickup(game, cmd, ref wError),
        AutoCommandType.Trace => HandleTrace(game, cmd),
        AutoCommandType.Skill => HandleSkill(game, cmd),
        _ => HandleCancelBuff(cmd),
    };

    // ------------------------------------------------------------------------------------------
    // The checks

    /// <summary>
    /// CGCharAutoCommandActor::CheckTarget (sub_4AD030): an attack / skill's targets
    /// (Skill_CheckTargets with the basic attack or the skill; the error goes as 0xB070 in state
    /// Init); a picked item that nobody holds, or a living traced player, near the owner.
    /// </summary>
    private bool CheckTarget(Game game, AutoCommand cmd)
    {
        SkillTargetBlock? target = cmd.Target;
        if (target == null)
            return false;
        SkillEngine engine = game.SkillEngine;
        switch (cmd.Type)
        {
            case AutoCommandType.Attack:
            case AutoCommandType.Skill:
            {
                SkillData? skill;
                if (cmd.Type == AutoCommandType.Attack)
                {
                    target.SkillID = SkillEngine.GetBasicAttackSkillID(_owner);
                    skill = game.Skills.Find(target.SkillID);
                }
                else
                {
                    skill = cmd.Skill!;
                    target.SkillID = skill.ID;
                }
                ushort wError = skill == null ? (ushort)0x3003 : engine.CheckTargets(_owner, target, skill);
                if (wError == 0)
                    return true;
                if (cmd.State == AutoCommandState.Init)
                    SkillEngine.SendError(_owner, wError);
                return false;
            }
            case AutoCommandType.Pickup:
            {
                if (target.Targets.Count == 0)
                    return false;
                // +0x14C of an item: its owner (being picked up).
                if (game.FindObject(target.Targets[0].GameID) is not Items.Ground.GroundItem { Owner: null } item)
                    return false;
                return RegionId.IsNear(_owner.Place.Region, item.Place.Region);
            }
            case AutoCommandType.Trace:
            {
                if (target.Targets.Count == 0)
                    return false;
                if (game.FindObject(target.Targets[0].GameID) is not PlayerCharacter traced)
                    return false;
                if (traced.LifeState is 3 or 2)
                    return false;
                return RegionId.IsNear(_owner.Place.Region, traced.Place.Region);
            }
            default:
                return true;
        }
    }

    /// <summary>CGCharAutoCommandActor::HasSkill (sub_4AD230): a skill command's skill is still learned.</summary>
    private bool HasSkill(AutoCommand cmd) =>
        cmd.Type != AutoCommandType.Skill || cmd.Skill == null || SkillEngine.HasLearned(_owner, cmd.Skill.ID);

    /// <summary>CGCharAutoCommandActor::GetDistanceTo (sub_4AD3E0): the distance of the owner to the object.</summary>
    private float GetDistanceTo(GameObject target)
    {
        System.Numerics.Vector3 offset = RegionId.Offset(_owner.Place.Position, _owner.Place.Region, target.Place.Position, target.Place.Region);
        float fSquare = offset.Y * offset.Y + offset.X * offset.X + offset.Z * offset.Z;
        return (float)Math.Sqrt(fSquare);
    }

    /// <summary>
    /// CGCharAutoCommandActor::IsInRange (sub_4AD4A0): the target is a character near the owner, at
    /// most <paramref name="nRange"/> + 2 away (the distance truncated); a player measures a siege
    /// structure from its structure place (+0x2284, <see cref="PlayerCharacter.StructurePlace"/>).
    /// </summary>
    private bool IsInRange(Game game, uint dwTargetID, int nRange)
    {
        if (game.FindObject(dwTargetID) is not CharacterObject target)
            return false;
        if (!RegionId.IsNear(_owner.Place.Region, target.Place.Region))
            return false;
        NavPlace to = _owner is PlayerCharacter pc ? pc.ChasePlaceOf(target) : target.Place;
        System.Numerics.Vector3 offset = RegionId.Offset(_owner.Place.Position, _owner.Place.Region, to.Position, to.Region);
        float fSquare = offset.Y * offset.Y + offset.X * offset.X + offset.Z * offset.Z;
        int nDist = (int)Math.Sqrt(fSquare);
        return nDist <= nRange + 2;
    }

    /// <summary>
    /// CGCharAutoCommandActor::SetWeaponRange: the fixed ranges against a siege structure by the
    /// weapon kind (TypeID bits 11+): 6 / 12 at 91 .. 130, 10 / 11 / 14 / 15 at 70 .. 100.
    /// </summary>
    private void SetWeaponRange(AutoCommand cmd)
    {
        switch (_owner.WeaponTypeID >> 11)
        {
            case 6:
            case 12:
                cmd.MinRange = 91.0f;
                cmd.MaxRange = 130.0f;
                break;
            case 10:
            case 11:
            case 14:
            case 15:
                cmd.MinRange = 70.0f;
                cmd.MaxRange = 100.0f;
                break;
        }
    }

    /// <summary>
    /// CGCharAutoCommandActor::ScaleWeaponRange: in a siege world the ranges of a skill against a
    /// monster shrink to 60 % (weapon kind 12) or 70 % (kind 6).
    /// </summary>
    private void ScaleWeaponRange(AutoCommand cmd)
    {
        int nKind = _owner.WeaponTypeID >> 11;
        if (nKind == 12)
        {
            cmd.MinRange = (float)(cmd.MinRange * (double)0.6f);
            cmd.MaxRange = (float)((double)0.6f * cmd.MaxRange);
        }
        else if (nKind == 6)
        {
            cmd.MinRange = (float)(cmd.MinRange * (double)0.7f);
            cmd.MaxRange = (float)((double)0.7f * cmd.MaxRange);
        }
    }

    // The radius sum of two characters (slot 344 of each).
    private static int RadiusSum(CharacterObject first, CharacterObject second) => first.BCRadius + second.BCRadius;

    /// <summary>
    /// The range of a skill (inlined four times in the original): the skill range (or the default
    /// range, with 'ru' when <paramref name="bWithExtra"/>), the active values of 'GET_CBRA' and
    /// 'GET_WIRU', less parameter 183 percent; then added to the command's ranges (the minimum: the
    /// range up to 4, 2 less up to 10, 70 % above).
    /// </summary>
    private void AddSkillRange(AutoCommand cmd, SkillData skill, bool bWithExtra)
    {
        float fRange;
        ushort wRange = unchecked((ushort)skill.Ref.ActionRange);
        if (wRange != 0)
        {
            fRange = wRange;
        }
        else
        {
            fRange = _owner.DefaultRange;
            if (bWithExtra && skill.Params.Has(SkillSlot.Ru))
                fRange = skill.Params.GetU(SkillSlot.Ru) + fRange;
        }
        if (skill.Params.Has(SkillSlot.GetCBRA) && _owner.TryGetSkillParamValue(skill.Params.GetU(SkillSlot.GetCBRA), out uint dwBonus))
            fRange = dwBonus + fRange;
        if (skill.Params.Has(SkillSlot.GetWIRU) && _owner.TryGetSkillParamValue(skill.Params.GetU(SkillSlot.GetWIRU), out dwBonus))
            fRange = dwBonus + fRange;
        fRange = (float)((1.0 - _owner.GetParam(ParamID.SkillRangeReduce) / 100.0) * fRange);

        if (fRange <= 4.0f)
        {
            cmd.MinRange = fRange + cmd.MinRange;
            cmd.MaxRange = fRange + cmd.MaxRange;
        }
        else if (fRange > 2.0f && fRange < 10.0f)
        {
            cmd.MinRange = (float)(fRange - 2.0 + cmd.MinRange);
            cmd.MaxRange = fRange + cmd.MaxRange;
        }
        else if (fRange >= 10.0f)
        {
            cmd.MinRange = (float)(0.7f * (double)fRange + cmd.MinRange);
            cmd.MaxRange = fRange + cmd.MaxRange;
        }
    }

    // The navigator follows the target when it does not already.
    private void Approach(Game game, AutoCommand cmd, uint dwTargetID)
    {
        if (_owner.Navigator.TargetID != dwTargetID)
            _owner.Navigator.SetTarget(game, dwTargetID, unchecked((ushort)cmd.MinRange), unchecked((ushort)cmd.MaxRange));
    }

    /// <summary>The 0x7070 cast of the target block, pushed to the owner's command source (PushCast).</summary>
    private bool PushCast(SkillTargetBlock target)
    {
        Msg msg = new(SkillCommands.MsgSkillRequest);
        target.Write(msg);
        return PushCommand(_owner, msg);
    }

    /// <summary>
    /// m_pCmdSource->PushCmd of a command the server makes for a character: the message is queued
    /// for the next pump. A player's command source (false, the message dropped, without one or
    /// when its queue is full); an NPC's is its tactics (a pet's navigator walking to an item,
    /// <see cref="Ai.Tactics.AiStatePickItem"/>; false without tactics).
    /// </summary>
    internal static bool PushCommand(CharacterObject owner, Msg msg)
    {
        if (owner is Objects.Npc.NpcObject npc)
            return npc.Tactics?.PushCmd(msg) ?? false;
        if (owner is not PlayerCharacter { CommandSource: { } source })
            return false;
        msg.ReadPos = Msg.HeaderSize;
        if (!source.Push(msg))
        {
            msg.SkipRemaining();
            return false;
        }
        msg.Retained = true;
        return true;
    }

    // The summoned hawk of the skill block attacks the command's target.
    private void AimHawk(SkillTargetBlock target, uint dwNow)
    {
        if (_owner.SkillBlock.SummonAction is not { } summon)
            return;
        if (summon.Data.HawkAttack is not { } hawk)
        {
            _owner.SkillBlock.SummonAction = null;
            return;
        }
        hawk.StartTick = dwNow;
        hawk.TargetID = target.TargetID;
    }

    // ------------------------------------------------------------------------------------------
    // The handlers

    /// <summary>
    /// CGCharAutoCommandActor::HandleAttack (sub_4AD8E0), a player's basic attack: Init checks
    /// (not casting, the target, not motion 15, the basic attack, 100) and sets the ranges (the
    /// radii plus the skill range); Approach walks until in range (0x24 each time; 0x81 in range
    /// to execute); Execute aims the hawk and pushes the cast; Wait waits for the cool time (1),
    /// then approaches again for the next blow unless a second command waits.
    /// </summary>
    private bool HandleAttack(Game game, AutoCommand cmd)
    {
        if (_owner is not PlayerCharacter)
        {
            Diagnostics.AssertFail("CGCharAutoCommandActor::HandleAttack: not a player");
            return false;
        }
        SkillEngine engine = game.SkillEngine;
        SkillTargetBlock target = cmd.Target!;
        uint dwNow = game.TickCount;
        switch (cmd.State)
        {
            case AutoCommandState.Init:
            {
                if (_owner.IsCasting)
                    return false;
                if (!CheckTarget(game, cmd))
                    return false;
                if (_owner.MotionState == 15)
                    return false;
                target.SkillID = SkillEngine.GetBasicAttackSkillID(_owner);
                if (game.Skills.Find(target.SkillID) is not { } skill)
                {
                    SkillEngine.SendError(_owner, 0x3003);
                    return false;
                }
                ushort wError = engine.CheckPreEngage(_owner, target, 100, null);
                if (wError != 0)
                {
                    SkillEngine.SendError(_owner, wError);
                    return false;
                }
                if (game.FindObject(target.TargetID) is not CharacterObject victim)
                    return false;
                if (victim.IsSiegeStruct)
                {
                    cmd.MinRange = 0f;
                    cmd.MaxRange = 0f;
                    if (_owner is not PlayerCharacter pc || victim is not Objects.Siege.SiegeStructObject siegeStruct
                        || !pc.CanUseStructure(game, siegeStruct.RefEventStructID))
                        return false;
                }
                else
                {
                    cmd.MinRange = RadiusSum(_owner, victim);
                    cmd.MaxRange = RadiusSum(_owner, victim);
                }
                AddSkillRange(cmd, skill, false);
                if (victim.IsSiegeStruct)
                    SetWeaponRange(cmd);
                cmd.SetState(AutoCommandState.Approach, dwNow);
                return true;
            }
            case AutoCommandState.Approach:
            {
                if (_commands.Count == 2 && _commands[^1].Type == AutoCommandType.Skill)
                    return false;
                if (!CheckTarget(game, cmd))
                {
                    EndFirst();
                    return false;
                }
                ushort wError = engine.CheckPreEngage(_owner, target, 0x24, null);
                if (wError != 0)
                {
                    SkillEngine.SendError(_owner, wError);
                    return false;
                }
                if (IsInRange(game, target.TargetID, (int)cmd.MaxRange))
                {
                    _owner.Navigator.Stop(false);
                    if (engine.CheckPreEngage(_owner, target, 0x81, null) == 0)
                        cmd.SetState(AutoCommandState.Execute, dwNow);
                    return true;
                }
                Approach(game, cmd, target.TargetID);
                return true;
            }
            case AutoCommandState.Execute:
            {
                if (_owner.SkillBlock.SummonAction is { Data.HawkAttack: { } hawk })
                {
                    hawk.StartTick = dwNow;
                    hawk.TargetID = target.TargetID;
                }
                if (!PushCast(target))
                    return false;
                cmd.SetState(AutoCommandState.Wait, dwNow);
                return true;
            }
            case AutoCommandState.Wait:
            {
                SkillData? skill = engine.FindUsableSkill(_owner, target.SkillID);
                if (skill == null)
                {
                    Diagnostics.Log(0x2000001, $"[HANDLE_ATTACK-KeepUp] Name:{(_owner as PlayerCharacter)?.Name},SkilID:{(int)target.SkillID},DeafultID:{(int)SkillEngine.GetBasicAttackSkillID(_owner)}");
                    return false;
                }
                if (engine.CheckPreEngage(_owner, target, 1, null) != 0)
                    return true;
                if (_commands.Count == 2)
                    return false;
                if (game.FindObject(target.TargetID) is not CharacterObject victim)
                    return false;
                cmd.MinRange = RadiusSum(victim, _owner);
                cmd.MaxRange = RadiusSum(victim, _owner);
                AddSkillRange(cmd, skill, false);
                if (victim.IsSiegeStruct)
                    SetWeaponRange(cmd);
                if ((target.Flag & SkillTargetFlags.BodyMode6) != 0)
                    target.Flag ^= SkillTargetFlags.BodyMode6;
                cmd.SetState(AutoCommandState.Approach, dwNow);
                return true;
            }
            default:
                Diagnostics.AssertFail("CGCharAutoCommandActor::HandleAttack: state " + cmd.State);
                return false;
        }
    }

    /// <summary>
    /// CGCharAutoCommandActor::HandlePickup (sub_4AE0C0): Init checks the item (CheckPickItem; a
    /// result other than 1 / 4 answers 0xB034 with it) and sets the ranges 2 / 10; Approach ends
    /// without the item (3) or when someone holds it (0x1812), executes within 10 (the navigator
    /// stopped) and else follows it; Execute pushes 0x7034 {6, the item's game ID} (2 when the
    /// command source is full); Wait ends the command.
    /// </summary>
    /// <remarks>
    /// A silk pet (the only other owner; another asserts) checks with its own CheckPickItem, hears
    /// event 0x10 with the command and the error on a failed check (its state answers the owner,
    /// <see cref="Ai.Tactics.AiState"/>.OnCSNM16) and goes on, as in the original (only a player is
    /// answered and stopped); it pushes 0x7034 {0x11, the pet's game ID, the item} to its tactics
    /// and its command source hears event 0x11. A player's net source answers the events nothing.
    /// </remarks>
    private bool HandlePickup(Game game, AutoCommand cmd, ref ushort wError)
    {
        SkillTargetBlock target = cmd.Target!;
        uint dwNow = game.TickCount;
        switch (cmd.State)
        {
            case AutoCommandState.Init:
            {
                ushort wResult = _owner switch
                {
                    PlayerCharacter player => player.CheckPickItem(game, target.TargetID),
                    Objects.Cos.PetObject pet => pet.CheckPickItem(game, target.TargetID),
                    _ => 0,
                };
                wError = wResult;
                if (wResult != 1 && wResult != 4)
                {
                    CommandEvent(0x10, cmd, wResult);
                    if (_owner is PlayerCharacter pc)
                    {
                        pc.SendError(PlayerCharacter.MsgStorageUpdate, wError);
                        return false;
                    }
                }
                cmd.MinRange = 2.0f;
                cmd.MaxRange = 10.0f;
                cmd.SetState(AutoCommandState.Approach, dwNow);
                return true;
            }
            case AutoCommandState.Approach:
            {
                if (game.FindObject(target.TargetID) is not { } item)
                {
                    wError = 3;
                    return false;
                }
                // +0x14C of an item: its owner (being picked up).
                if (item is Items.Ground.GroundItem { Owner: not null })
                {
                    wError = 0x1812;
                    return false;
                }
                float fDist = GetDistanceTo(item);
                if (!(fDist > 10.0f))
                {
                    _owner.Navigator.Stop(true);
                    cmd.SetState(AutoCommandState.Execute, dwNow);
                    return true;
                }
                if (_owner.Navigator.TargetID == 0)
                    _owner.Navigator.SetTarget(game, target.TargetID, unchecked((ushort)cmd.MinRange), unchecked((ushort)cmd.MaxRange));
                return true;
            }
            case AutoCommandState.Execute:
            {
                if (!CheckTarget(game, cmd))
                {
                    wError = 3;
                    return false;
                }
                Msg msg = new(StorageCommands.MsgStorageReq);
                bool bPushed;
                if (_owner is PlayerCharacter)
                {
                    msg.WriteByte((byte)Items.StorageOp.Pick);
                    msg.WriteUInt32(target.TargetID);
                    bPushed = PushCommand(_owner, msg);
                }
                else
                {
                    if (!_owner.IsSilkPet)
                        Diagnostics.AssertFail("CGCharAutoCommandActor::HandlePickup: not a silk pet");
                    msg.WriteByte(Items.StorageOp.PetPick).WriteUInt32(_owner.GameID).WriteUInt32(target.TargetID);
                    bPushed = _owner is Objects.Npc.NpcObject { Tactics: { } tactics } && tactics.PushCmd(msg);
                }
                if (!bPushed)
                {
                    wError = 2;
                    return false;
                }
                CommandEvent(0x11, cmd, 0);
                cmd.SetState(AutoCommandState.Wait, dwNow);
                return true;
            }
            case AutoCommandState.Wait:
                return false;
            default:
                Diagnostics.AssertFail("CGCharAutoCommandActor::HandlePickup: state " + cmd.State);
                return false;
        }
    }

    /// <summary>
    /// CGCharAutoCommandActor::HandleTrace (sub_4AE3D0): Init checks the traced player and sets the
    /// ranges (the radii plus 50 / 80); Approach follows it with the navigator.
    /// </summary>
    private bool HandleTrace(Game game, AutoCommand cmd)
    {
        switch (cmd.State)
        {
            case AutoCommandState.Init:
            {
                if (!CheckTarget(game, cmd))
                    return false;
                // CheckTarget tested the first entry of the target list, not the target ID.
                if (game.FindObject(cmd.Target!.TargetID) is not CharacterObject traced)
                    return false;
                cmd.MinRange = (float)(RadiusSum(_owner, traced) + 50.0);
                cmd.MaxRange = (float)(RadiusSum(traced, _owner) + 80.0);
                cmd.SetState(AutoCommandState.Approach, game.TickCount);
                return true;
            }
            case AutoCommandState.Approach:
                if (!CheckTarget(game, cmd))
                    return false;
                if (_owner.Navigator.TargetID != 0)
                    return true;
                return _owner.Navigator.SetTarget(game, cmd.Target!.TargetID, unchecked((ushort)cmd.MinRange), unchecked((ushort)cmd.MaxRange));
            default:
                Diagnostics.AssertFail("CGCharAutoCommandActor::HandleTrace: state " + cmd.State);
                return false;
        }
    }

    /// <summary>
    /// CGCharAutoCommandActor::HandleCancelBuff (sub_4AE520): a player's buff of the skill (and the
    /// action ID) ends; the command is done.
    /// </summary>
    private bool HandleCancelBuff(AutoCommand cmd)
    {
        if (_owner is not PlayerCharacter || cmd.State != AutoCommandState.Init)
        {
            Diagnostics.AssertFail("CGCharAutoCommandActor::HandleCancelBuff");
            return false;
        }
        if (cmd.Skill == null)
        {
            SkillEngine.SendError(_owner, 0x3003);
            return false;
        }
        _owner.SkillBlock.FindBuff(cmd.Skill.ID, cmd.BuffArg)?.End(0);
        return false;
    }

    /// <summary>
    /// CGCharAutoCommandActor::HandleSkill (sub_4AE590), a player's skill: Init refuses a transformed
    /// caster (0x3030), toggles an 'onff' buff off, checks (0x17) and, for activity 2, the targets
    /// and the ranges (the radii; 'reqc' bit 1 from 0; plus the skill range); Approach walks until in
    /// range (0x91); Execute pushes the cast (a chain skill keeps the chain and its times); Wait
    /// waits for the action (and the cast) to end, then the next chain skill executes, or a skill
    /// with Action_AutoAttackType 1 queues an attack on its living target.
    /// </summary>
    private bool HandleSkill(Game game, AutoCommand cmd)
    {
        if (_owner is not PlayerCharacter)
        {
            Diagnostics.AssertFail("CGCharAutoCommandActor::HandleSkill: not a player");
            return false;
        }
        SkillEngine engine = game.SkillEngine;
        uint dwNow = game.TickCount;
        switch (cmd.State)
        {
            case AutoCommandState.Init:
            {
                SkillData? skill = cmd.Skill;
                if (skill == null)
                {
                    SkillEngine.SendError(_owner, 0x3003);
                    return false;
                }
                if (_owner.SkillBlock.TransformKind == 1)
                {
                    SkillEngine.SendError(_owner, 0x3030);
                    return false;
                }
                if (skill.Params.Has(SkillSlot.Onff))
                {
                    // A toggled buff of the skill ends instead.
                    if (_owner.SkillBlock.FindBuff(skill.ID, 0) is { } buff && buff.Data.Holder == SkillHolder.Caster)
                    {
                        buff.End(0);
                        return false;
                    }
                }
                if (cmd.Target is not { } target)
                    return false;
                if (_owner.MotionState == 15)
                    return false;
                if (!skill.Params.Has(SkillSlot.Nmf) && _owner.MotionState == 0x13)
                    return false;
                target.SkillID = skill.ID;
                cmd.ChainExtra = 0;
                ushort wError = engine.CheckPreEngage(_owner, target, 0x17, skill);
                if (wError != 0)
                {
                    SkillEngine.SendError(_owner, wError);
                    return false;
                }
                if (skill.Ref.BasicActivity != 2)
                    return true;
                if (skill.Ref.TargetRequired == 0)
                {
                    target.Flag = 0;
                    target.Targets.Clear();
                }
                if (!CheckTarget(game, cmd))
                    return false;
                if (!HasSkill(cmd))
                    return false;
                byte byRequired = skill.Ref.TargetRequired;
                if (byRequired == 0 || (byRequired == 1 && skill.Ref.TargetTypeLand == 1))
                {
                    cmd.SetState(AutoCommandState.Execute, dwNow);
                    return true;
                }
                if (game.FindObject(target.TargetID) is not CharacterObject victim)
                    return false;
                if (skill.Params.Has(SkillSlot.Reqc) && (skill.Params.Get(SkillSlot.Reqc) & 1) != 0)
                {
                    cmd.MinRange = 0f;
                    cmd.MaxRange = RadiusSum(victim, _owner);
                    cmd.SetState(AutoCommandState.Approach, dwNow);
                    return true;
                }
                cmd.MinRange = RadiusSum(victim, _owner);
                cmd.MaxRange = RadiusSum(victim, _owner);
                AddSkillRange(cmd, skill, true);
                if (victim.IsMonsterType1 && game.IsSiegeWorld(_owner.WorldID))
                    ScaleWeaponRange(cmd);
                cmd.SetState(AutoCommandState.Approach, dwNow);
                return true;
            }
            case AutoCommandState.Approach:
            {
                if (!CheckTarget(game, cmd) || !HasSkill(cmd))
                    return false;
                SkillTargetBlock target = cmd.Target!;
                if (engine.CheckPreEngage(_owner, target, 0x91, null) != 0)
                    return false;
                if (IsInRange(game, target.TargetID, (int)cmd.MaxRange))
                {
                    _owner.Navigator.Stop(false);
                    cmd.SetState(AutoCommandState.Execute, dwNow);
                    return true;
                }
                Approach(game, cmd, target.TargetID);
                return true;
            }
            case AutoCommandState.Execute:
            {
                if (!CheckTarget(game, cmd))
                    return false;
                if (cmd.ChainSkill == null && !HasSkill(cmd))
                    return false;
                SkillTargetBlock target = cmd.Target!;
                if (engine.CheckPreEngage(_owner, target, 0x91, null) != 0)
                    return false;
                SkillData? skill = cmd.ChainSkill != null
                    ? game.Skills.Find(cmd.Skill!.ID)
                    : engine.FindUsableSkill(_owner, cmd.Skill!.ID);
                if (skill == null)
                    return false;
                if (skill.Params.Has(SkillSlot.Att))
                    AimHawk(target, dwNow);
                if (!PushCast(target))
                    return false;
                cmd.SetState(AutoCommandState.Wait, dwNow);
                if (unchecked((uint)skill.Ref.BasicChainCode) > 0)
                {
                    cmd.ChainSkill = skill;
                    cmd.ChainWait = unchecked((uint)skill.Ref.ActionActionDuration);
                    if (cmd.ChainTime > 0)
                    {
                        if (cmd.ChainWait > cmd.ChainTime)
                        {
                            cmd.ChainWait -= cmd.ChainTime;
                            cmd.ChainExtra += cmd.ChainTime;
                            cmd.ChainTime = 0;
                        }
                        else
                        {
                            cmd.ChainTime -= cmd.ChainWait;
                            cmd.ChainWait = 0;
                        }
                    }
                    return true;
                }
                cmd.ChainSkill = null;
                return true;
            }
            case AutoCommandState.Wait:
            {
                SkillData? skill = cmd.Skill;
                if (skill == null)
                    return false;
                uint dwWait;
                if (cmd.ChainSkill != null)
                {
                    dwWait = cmd.ChainWait;
                }
                else
                {
                    dwWait = unchecked((uint)skill.Ref.ActionActionDuration + (uint)skill.Ref.ActionCastingTime);
                    if (skill.Ref.ActionAutoAttackType != 0 && _commands.Count == 1)
                        dwWait += cmd.ChainExtra;
                }
                if (_owner.SkillBlock.Casting != null && !skill.Params.Has(SkillSlot.Onff))
                    return true;
                if (unchecked(dwNow - cmd.StateTime) <= dwWait)
                    return true;
                if (cmd.ChainSkill != null)
                {
                    cmd.Skill = game.Skills.Find(unchecked((uint)cmd.ChainSkill.Ref.BasicChainCode));
                    cmd.SetState(AutoCommandState.Execute, dwNow);
                    return true;
                }
                if (skill.Ref.ActionAutoAttackType != 1)
                    return false;
                // The auto attack after the skill: a living target that is not in motion 8.
                SkillTargetBlock target = cmd.Target!;
                if (target.Targets.Count == 0)
                    return false;
                if (game.FindObject(target.Targets[0].GameID) is not CharacterObject victim)
                    return false;
                if (victim.LifeState != 1 || victim.MotionState == 8)
                    return false;
                if (_commands.Count != 1)
                    return false;
                AutoCommand attack = new() { Type = AutoCommandType.Attack, Target = target };
                attack.SetState(AutoCommandState.New, dwNow);
                cmd.Target = null;
                Push(game, attack);
                return false;
            }
            default:
                Diagnostics.AssertFail("CGCharAutoCommandActor::HandleSkill: state " + cmd.State);
                return false;
        }
    }

    // ------------------------------------------------------------------------------------------
    // The range refresh

    // CGCharAutoCommandActor::RefreshRange (sub_4AEE20): an attack's or a skill's ranges again (not
    // for a new command); a navigator on the target takes them.
    private void ApplyRefreshRange(Game game)
    {
        if (_commands.Count == 0)
            return;
        AutoCommand cmd = _commands[0];
        if (cmd.Target is not { } target || cmd.State == AutoCommandState.New)
            return;
        if (cmd.Type == AutoCommandType.Attack)
        {
            target.SkillID = SkillEngine.GetBasicAttackSkillID(_owner);
            if (game.Skills.Find(target.SkillID) is not { } skill)
                return;
            if (game.FindObject(target.TargetID) is not CharacterObject victim)
                return;
            cmd.MinRange = RadiusSum(victim, _owner);
            cmd.MaxRange = RadiusSum(_owner, victim);
            AddSkillRange(cmd, skill, false);
        }
        else if (cmd.Type == AutoCommandType.Skill)
        {
            if (cmd.Skill is not { } skill)
                return;
            if (game.FindObject(target.TargetID) is not CharacterObject victim)
                return;
            if (skill.Params.Has(SkillSlot.Reqc) && (skill.Params.Get(SkillSlot.Reqc) & 1) != 0)
            {
                cmd.MinRange = 0f;
                cmd.MaxRange = RadiusSum(victim, _owner);
            }
            else
            {
                cmd.MinRange = RadiusSum(_owner, victim);
                cmd.MaxRange = RadiusSum(_owner, victim);
                AddSkillRange(cmd, skill, true);
            }
        }
        else
        {
            return;
        }
        if (_owner.Navigator.TargetID == target.TargetID)
            _owner.Navigator.SetRange(unchecked((ushort)cmd.MinRange), unchecked((ushort)cmd.MaxRange));
    }
}
