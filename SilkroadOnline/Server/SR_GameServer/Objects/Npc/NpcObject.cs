using JmxVsro.GameServer.Objects.Params;
using JmxVsro.GameServer.Skills;
using JmxVsro.GameServer.Util;
using JmxVsro.GameServer.World;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;
using JmxVsro.ServerCommon.Util;

namespace JmxVsro.GameServer.Objects.Npc;

/// <summary>The bits of an NPC's spawn flags (CGObjNPC +0x1CAC m_byNPCFlags, GOBJNPC_FLAG_*).</summary>
public static class NpcFlags
{
    /// <summary>0x01 SetCharName: the name follows in the spawn data.</summary>
    public const byte Name = 0x01;
    /// <summary>0x02 AddAvailableInteraction: the interactions follow.</summary>
    public const byte Interaction = 0x02;
    /// <summary>0x04: a special kind follows (a monster: 1 pandora box, 2 summoned).</summary>
    public const byte Special = 0x04;
}

/// <summary>
/// A non-player character (CGObjNPC, GObjNPC.cpp): the base of the monsters
/// (<see cref="MonsterObject"/>), the town NPCs (<see cref="NpcNpcObject"/>) and the COS
/// (<see cref="Cos.CosObject"/>). Its record is an <see cref="InstanceCOS"/> made for it (HP / MP), its state block has 6
/// bytes, its parameters come from the reference character (<see cref="LoadRefParams"/>).
/// </summary>
/// <remarks>
/// The command source (the AI tactics) and the learned skills are in NpcObject.Ai.cs. Not there
/// yet: the resistances of the reference as item resistances, the inventory of
/// drops (CreateInventory) with the death, the damage map and the experience (slice c and the
/// drops of the fan-out), the event handlers. Each is noted where it belongs.
/// </remarks>
public abstract partial class NpcObject : CharacterObject
{
    /// <summary>The size of an NPC's state block (+0x1CCD m_abLifeState[6]).</summary>
    public const int StateBytes = CharStateByte.NpcCount;

    // The 4 s schedule of CGObjChar::Reset (OnSchedule4s: the regeneration).
    private const float RegenPeriod = 4f;
    private float _regenElapsed;
    // The 0.3 s schedule of CGObjChar::Reset (UpdateStates: the skill block and abnormal states).
    private const float StatesPeriod = 0.3f;
    private float _statesElapsed;

    /// <summary>An NPC with its record.</summary>
    protected NpcObject(InstanceCOS record) : base(StateBytes) => Record = record;

    /// <summary>+0x34 the record (a CInstanceCOS made by the spawn).</summary>
    public InstanceCOS Record { get; }

    /// <summary>The reference character.</summary>
    public RefObjChar? RefChar => Ref as RefObjChar;

    /// <summary>+0x1CAC m_byNPCFlags (<see cref="NpcFlags"/>).</summary>
    public byte Flags { get; protected set; }

    /// <summary>+0x1CB0 m_strName: the name of the spawn data (<see cref="NpcFlags.Name"/>).</summary>
    public string Name { get; private set; } = string.Empty;

    /// <summary>+0x1CCC m_bySpecialKind (with <see cref="NpcFlags.Special"/>).</summary>
    public byte SpecialKind { get; protected set; }

    /// <summary>The reference tactics of the object (CTactics::m_pRef; the tactics object is <see cref="Tactics"/>).</summary>
    public RefTactics? TacticsRef { get; internal set; }
    /// <summary>The nest that spawned it (CTactics::m_pNest), until it leaves the nest.</summary>
    public Ai.Nest? Nest { get; internal set; }

    /// <summary>CGObjChar::GetRefObjDword250 (slot 332): ExpToGive of the record's reference.</summary>
    public override int GetRefObjDword250() => Record.GetRefObjDword250();

    /// <inheritdoc/>
    public override int CurHP => Record.HP;
    /// <inheritdoc/>
    public override int CurMP => Record.MP;
    /// <inheritdoc/>
    protected override void StoreHP(int nHP) => Record.HP = nHP;
    /// <inheritdoc/>
    protected override void StoreMP(int nMP) => Record.MP = nMP;

    /// <summary>
    /// CGObjFactory::CreateItem with CGObjNPC::Initialize (slot 212): the game ID and the reference
    /// character of the record in the world / layer. False without a reference character.
    /// </summary>
    public virtual bool Initialize(GameMap map, uint dwGameID, ushort wWorldID, ushort wLayerID)
    {
        if (Record.RefObj is not RefObjChar refChar)
        {
            Diagnostics.Log(LogFlags.FatalToFile, $"someone about to create unknown object [reference id: {Record.RefCharID}]");
            return false;
        }
        return Initialize(map, dwGameID, refChar, wWorldID, wLayerID);
    }

    /// <summary>CGObjNPC::vf88 (0x4C3F20): the name goes into the spawn data.</summary>
    public void SetCharName(string name)
    {
        Flags |= NpcFlags.Name;
        Name = name;
    }

    /// <summary>CGObjNPC::vf89 (0x4C3F50): the interaction, and the interactions go into the spawn data.</summary>
    public void AddAvailableInteraction(byte byKind)
    {
        Flags |= NpcFlags.Interaction;
        AddInteraction(byKind);
    }

    /// <summary>
    /// CGObjNPC::vf346 (0x4C3730): level, speeds, HP / MP, defences, rates and the six resistance
    /// parameters of the reference character (its DWORD columns read unsigned), range 15; with
    /// <paramref name="dwArg1"/> 1 the keeper is updated; parameter 140 is 100.
    /// </summary>
    /// <remarks>The 17 status resistances of the skill block are the reference's Resist columns of s_anResistIndex (AddItemResist, the NPC as the source).</remarks>
    protected override void LoadRefParams(uint dwArg1)
    {
        RefObjChar? refChar = RefChar;
        if (refChar == null || Record.RefCharID != refChar.ID)
            Diagnostics.AssertFail("CGObjNPC::LoadRefParams: the record's reference");
        ParamKeeper p = Params;
        p.Set(ParamID.Level, ParamCategory.Base, 0, Record.GetLevel());
        p.Set(ParamID.WalkSpeed, ParamCategory.Base, 0, refChar?.Speed1 ?? 0);
        p.Set(ParamID.RunSpeed, ParamCategory.Base, 0, refChar?.Speed2 ?? 0);
        if (refChar != null)
        {
            p.Set(ParamID.MaxHP, ParamCategory.Base, 0, Unsigned(refChar.MaxHP));
            p.Set(ParamID.MaxMP, ParamCategory.Base, 0, Unsigned(refChar.MaxMP));
            p.Set(5, ParamCategory.Base, 0, Unsigned(refChar.PD));
            p.Set(6, ParamCategory.Base, 0, Unsigned(refChar.MD));
            p.Set(0x0B, ParamCategory.Base, 0, Unsigned(refChar.HR));
            p.Set(0x0C, ParamCategory.Base, 0, Unsigned(refChar.CHR));
            p.Set(9, ParamCategory.Base, 0, Unsigned(refChar.ER));
            p.Set(0x0A, ParamCategory.Base, 0, Unsigned(refChar.BR));
            p.Set(7, ParamCategory.Base, 0, Unsigned(refChar.PAR));
            p.Set(8, ParamCategory.Base, 0, Unsigned(refChar.MAR));
            p.Set(0x21, ParamCategory.Base, 0, 15f);
            p.Set(0x1B, ParamCategory.Base, 0, Unsigned(refChar.Resist[0]));
            p.Set(0x1C, ParamCategory.Base, 0, Unsigned(refChar.Resist[1]));
            p.Set(0x1E, ParamCategory.Base, 0, Unsigned(refChar.Resist[2]));
            p.Set(0x1D, ParamCategory.Base, 0, Unsigned(refChar.Resist[3]));
            p.Set(0x1F, ParamCategory.Base, 0, Unsigned(refChar.Resist[4]));
            p.Set(0x20, ParamCategory.Base, 0, Unsigned(refChar.Resist[5]));
            for (int i = 0; i < Skills.SkillBlock.StatusResistCount; ++i)
            {
                // A monster loads its parameters once: a resistance of 0 adds nothing to the sum and is not kept.
                uint dwResist = unchecked((uint)refChar.Resist[s_anResistIndex[i]]);
                if (dwResist != 0 || this is not MonsterObject)
                    SkillBlock.AddItemResist(i, dwResist, this);
            }
        }
        if (dwArg1 == 1)
            p.Update();
        p.Set(ParamID.Param140, ParamCategory.Base, 0, 100f);
    }

    // s_anResistIndex: the Resist column of each status resistance.
    private static readonly int[] s_anResistIndex = [6, 7, 8, 9, 10, 11, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 24];

    // RefDword_ToFloat: a DWORD column as an unsigned value.
    private static float Unsigned(int nValue) => unchecked((uint)nValue);

    /// <summary>
    /// CGObjChar::PostInitialize of an NPC (CGObjMobile::PostInitialize, 0x4AC... GObjMoverByCmd.cpp):
    /// the speeds of the reference, a random direction, the run mode (CGObjChar::SetSpeedMode:
    /// <see cref="CharacterObject.UpdateSpeed"/>), then the last HP / MP.
    /// </summary>
    protected virtual void PostInitialize()
    {
        Movement.WalkSpeed = Ref?.Speed1 ?? 0;
        Movement.RunSpeed = Ref?.Speed2 ?? 0;
        float fRandom = (float)(Random.Shared.Next(0x8000) / 32767.0);
        Movement.SetDirection((float)(fRandom * (2.0 * Math.PI) + 0.0));
        Movement.SetSpeedMode(1);
        UpdateSpeed();
        SyncLastVitals();
    }

    /// <summary>
    /// CGObjChar::SetLifeState (slot 124) of an NPC: the byte and its time; dead stops a move
    /// (CGObjMobile::SetLifeState). The state message between alive and dead needs a command
    /// source, which an NPC gets with the AI.
    /// </summary>
    public override void SetLifeState(byte byState)
    {
        if (byState == _state[CharStateByte.Life])
            return;
        SetLifeStateTime(byState);
        _state[CharStateByte.Life] = byState;
        if (byState == 2)
            StopMove(Movement.MoveAngle, false);
    }

    /// <summary>CGObj::SetSpawnLifeState (slot 226): alive.</summary>
    protected override void OnSpawn() => SetLifeState(1);

    private readonly Dictionary<uint, uint> _damageMap = [];

    /// <summary>+m_mapDamage: the damage of each attacker (its game ID) on the NPC.</summary>
    public IReadOnlyDictionary<uint, uint> DamageMap => _damageMap;

    /// <summary>
    /// CGObjNPC::TakeDamageDefault (slot 317, 0x52A940): the attacker's damage joins the damage map
    /// (AddToDamageMap), then the character's damage.
    /// </summary>
    /// <remarks>
    /// A monster under abnormal status 16 counts for the status's caster (the slot's caster ID is
    /// read when the mask bit is set). A COS attacker counts for its owner (none without one: no
    /// damage and a null attacker for the character's damage).
    /// </remarks>
    protected internal override void TakeDamageDefault(Game game, CharacterObject? attacker, int nDamage, int nThreat, ushort wHitKind)
    {
        if (attacker != null && attacker.IsCos)
            attacker = Cos.CosObject.OwnerOf(attacker);
        if (attacker != null)
        {
            uint dwKey = attacker.GameID;
            if (attacker.IsMonster && (attacker.AbnormalMask & 0x10000) != 0)
                dwKey = attacker.Abnormal[16].CasterID;
            _damageMap[dwKey] = _damageMap.GetValueOrDefault(dwKey) + unchecked((uint)nDamage);
        }
        base.TakeDamageDefault(game, attacker, nDamage, nThreat, wHitKind);
    }

    /// <summary>
    /// CGObjChar::StopMove (slot 300) of an NPC: only a moving NPC stops; the movers stop facing the
    /// angle, the region gets 0xB023 with <paramref name="bNotify"/>, a walking / running NPC stands,
    /// the tactics gets event 8.
    /// </summary>
    public override void StopMove(float fAngle, bool bNotify)
    {
        if (!Movement.IsMoving)
            return;
        Movement.StopMovers(fAngle);
        if (bNotify)
        {
            Msg msg = new(MsgStopAck);
            msg.WriteUInt32(GameID);
            WritePosition(msg);
            SendToBlock(msg);
        }
        if (MotionState is MotionStates.Walking or MotionStates.Running)
            _state[CharStateByte.Motion] = MotionStates.Standing;
        Tactics?.OnEvent(8, 0, 0);
    }

    /// <summary>
    /// CGObjChar::Update (slot 211) of an NPC: while a cast holds a moving NPC (motion 8 / 16) it
    /// stops (UpdateCast) and nothing else runs; a moving NPC whose cast has activity 2 stops; the
    /// movers step, the 4 s schedule regenerates, the 0.3 s one updates the skill block
    /// and the abnormal states (<see cref="Skills.SkillEngine.UpdateStates"/>, with
    /// <paramref name="game"/>) and runs the timed motion states (UpdateAsyncJobs), the vital
    /// changes go out.
    /// </summary>
    public virtual void Update(float fElapsed, Game? game = null)
    {
        if (MotionState is MotionStates.Casting8 or MotionStates.Casting16 && Movement.IsMoving)
        {
            SkillEngine.UpdateCast(this);
            return;
        }
        if (Movement.IsMoving && SkillBlock.Casting?.Data.Skill.Ref.BasicActivity == 2)
            StopMove(Movement.MoveAngle, true);
        UpdateDecay(game, fElapsed);
        Movement.Update(fElapsed);
        _regenElapsed += fElapsed;
        if (_regenElapsed >= RegenPeriod)
        {
            _regenElapsed -= RegenPeriod;
            RegenerateHPMP();
        }
        _statesElapsed += fElapsed;
        if (_statesElapsed >= StatesPeriod)
        {
            _statesElapsed -= StatesPeriod;
            game?.SkillEngine.UpdateStates(this);
            // The 0.3 s UpdateAsyncJobs schedule (same period, same start): the timed motion states.
            if (game != null)
                UpdateMotionJobs(game.TickCount);
        }
        OnScheduleTick(fElapsed);
        FlushVitalChange();
    }

    /// <summary>The schedules of the kind (CGObjChar::Init's 1 s / 60 s ones of a monster).</summary>
    protected virtual void OnScheduleTick(float fElapsed)
    {
    }

    /// <summary>
    /// CGObjNPC::vf362 (0x4C3E70): a living NPC without the abnormal state 0x20, standing or
    /// sitting, recovers 1.6 % of its maximum HP / MP (<see cref="VitalFlags.Regen"/>).
    /// </summary>
    protected override void RegenerateHPMP()
    {
        if (LifeState != 1 || (AbnormalMask & 0x20) != 0)
            return;
        if (MotionState != 0 && MotionState != 4)
            return;
        int nHP = 0, nMP = 0;
        if (RegenHP)
            nHP = (int)(MaxHP * (double)0.016f);
        if (RegenMP)
            nMP = (int)(MaxMP * (double)0.016f);
        Recover(nHP, nMP, VitalFlags.Regen);
    }

    /// <summary>CGObjNPC::vf310 (0x4C3E00): the mode without bit 1, HP (bit 0), the abnormal states (bit 2).</summary>
    protected override void WriteVitalInfo(byte byMode, Msg msg)
    {
        byMode &= 0xFD;
        msg.WriteByte(byMode);
        if ((byMode & 1) != 0)
            msg.WriteUInt32(unchecked((uint)CurHP));
        if ((byMode & 4) != 0)
            WriteAbnormalVitalInfo(msg);
    }

    /// <inheritdoc/>
    /// <remarks>A monster of type 5 (TypeID 1-2-1-5): 1 when it is a pandora box (special kind 1), else 0.</remarks>
    protected override byte? MonsterVitalMode =>
        RefTypeID.Is(TypeID, 1, 1, 2, 1, 5) ? ((Flags & NpcFlags.Special) != 0 && SpecialKind == 1 ? (byte)1 : (byte)0) : null;

    /// <summary>
    /// CGObjNPC::WriteToStream (slot 294, mode 2 only): the record, the state chain
    /// (<see cref="CharacterObject.WriteCharState"/>), the flags, the name, the interactions.
    /// </summary>
    public virtual void WriteData(ByteStream stream, int nMode)
    {
        if (nMode != 2)
            Diagnostics.AssertFail("CGObjNPC::WriteToStream: mode " + nMode);
        Record.Write(stream, nMode);
        WriteCharState(stream, nMode);
        WriteNpcPart(stream);
    }

    /// <summary>
    /// CGObjNPC::WriteSiegeNPCPart (the stream part of CGObjNPC::WriteToStream after the state
    /// chain, inlined in the siege classes): the flags, the name (bit 0), the interactions (bit 1).
    /// </summary>
    protected void WriteNpcPart(ByteStream stream)
    {
        stream.WriteByte(Flags);
        if ((Flags & NpcFlags.Name) != 0)
            stream.WriteString(Name);
        if ((Flags & NpcFlags.Interaction) != 0)
        {
            stream.WriteByte((byte)Interactions.Count);
            foreach (byte byKind in Interactions)
                stream.WriteByte(byKind);
        }
    }

    /// <inheritdoc/>
    public override void WriteSpawn(SpawnWriter writer)
    {
        ByteStream stream = writer.BeginStream();
        WriteData(stream, 2);
        writer.EndStream();
    }

    /// <inheritdoc/>
    public override bool CanChangeRegion(Region from, Region to) => true;
}
