using JmxVsro.GameServer.Objects.Params;
using JmxVsro.GameServer.Skills;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Objects;

/// <summary>The skill block of a character and the values the skill engine reads from it.</summary>
public abstract partial class CharacterObject
{
    /// <summary>The inventory slots of the weapon and the shield (INVENTORY_SLOT_WEAPON / _SHIELD).</summary>
    public const int WeaponSlot = 6, ShieldSlot = 7;

    // s_anArmorSlot (GObjPC.cpp): the inventory slot of each equipment kind 1 .. 6 (kind 0 reads
    // the slot 0x80000000, which has no item).
    private static readonly int[] s_armorSlots = [int.MinValue, 0, 2, 1, 4, 3, 5];

    /// <summary>+A30 m_SkillBlock: the casts, buffs and passives of the character.</summary>
    public SkillBlock SkillBlock { get; } = new();

    private AutoCommandActor? _autoCommands;
    private AutoNavigator? _navigator;

    /// <summary>+1BC0 m_AutoCommandActor: the automatic commands of 0x7074.</summary>
    public AutoCommandActor AutoCommands => _autoCommands ??= new AutoCommandActor(this);
    /// <summary>+1BF4 m_AutoNavigator: walks the character to the target of its command.</summary>
    public AutoNavigator Navigator => _navigator ??= new AutoNavigator(this);

    /// <summary>CGObjChar::GetBCRadius (slot 344): the radius of the reference object.</summary>
    public virtual ushort BCRadius => Ref is { } refObj ? unchecked((ushort)refObj.BCRadius) : (ushort)0;

    /// <summary>CGObjChar::GetDefaultRange: parameter 33 (the attack range of the weapon).</summary>
    public ushort DefaultRange => unchecked((ushort)(int)GetParam(ParamID.AttackRange));

    /// <summary>CGObjChar::IsRiding (slot 336): false; a player rides a COS (<see cref="PlayerCharacter.IsRiding"/>).</summary>
    public virtual bool IsRiding => false;

    // The AJStateChanger jobs of kind AJ_STATE_SLOT343 (m_AsyncJobMgr) of a character that is not
    // a player: the next motion state and the seconds left; the player keeps its own jobs.
    private readonly List<(byte Next, float Timer)> _motionJobs = [];
    // CAsyncJobMgr::m_dwLastTick, and the tick of the last update (the clock of a first job).
    private uint _motionJobTick;
    private uint _motionUpdateTick;

    /// <summary>m_AsyncJobMgr.FindJob(1): a timed change of the motion state (AJ_STATE_SLOT343) waits.</summary>
    public virtual bool HasMotionStateChange => _motionJobs.Count != 0;

    /// <summary>
    /// CGObjChar::SetMotionState (slot 343, 0x4A9E30 ..): standing becomes the restricting abnormal
    /// state when there is one (<see cref="RestrictState"/>); then the motion state byte; a next
    /// state with a time is set after it by an async job (<paramref name="byNext"/> 0xFF: none; 21
    /// or more asserts; <see cref="UpdateMotionJobs"/>). The player's override keeps its own jobs.
    /// </summary>
    /// <remarks>
    /// CAsyncJobMgr::AddJob starts the clock of a first job at GetTickCount; here at the tick of the
    /// last job update (at most one 0.3 s period earlier), as the player's jobs do.
    /// </remarks>
    public virtual void SetMotionState(byte byState, byte byNext = 0xFF, float fTime = 0f)
    {
        if (_state[CharStateByte.Motion] == byState && byNext == 0xFF)
            return;
        if (byState == MotionStates.Standing)
        {
            byte byRestrict = RestrictState;
            if (byRestrict != MotionStates.NoRestriction)
                byState = byRestrict;
        }
        _state[CharStateByte.Motion] = byState;
        if (byNext != 0xFF && fTime > 0f)
        {
            if (byNext >= 21)
                Diagnostics.AssertFail("CGObjChar::SetMotionState: next " + byNext);
            if (_motionJobs.Count == 0)
                _motionJobTick = _motionUpdateTick;
            _motionJobs.Add((byNext, fTime));
        }
    }

    /// <summary>
    /// CAsyncJobMgr::Update (CGObjChar::UpdateAsyncJobs, every 0.3 s) of the motion jobs: the
    /// seconds since the last update; a job whose time ran out sets its motion state
    /// (AJStateChanger::Update, AJ_STATE_SLOT343) and goes.
    /// </summary>
    protected void UpdateMotionJobs(uint dwNow)
    {
        _motionUpdateTick = dwNow;
        if (_motionJobs.Count == 0)
            return;
        float fElapsed = (float)(unchecked(dwNow - _motionJobTick) / 1000.0);
        _motionJobTick = dwNow;
        for (int i = 0; i < _motionJobs.Count;)
        {
            (byte byNext, float fTimer) = _motionJobs[i];
            fTimer -= fElapsed;
            if (fTimer > 0f)
            {
                _motionJobs[i++] = (byNext, fTimer);
                continue;
            }
            _motionJobs.RemoveAt(i);
            SetMotionState(byNext);
        }
    }

    /// <summary>CGObjChar::IsCasting (slot 360): a cast in progress or the stone state.</summary>
    public virtual bool IsCasting => SkillBlock.Casting != null || SkillBlock.StoneBuff != null;

    /// <summary>
    /// The TypeID of the equipment in an inventory slot (GetEquipTypeID, GObjPC.cpp): 0 for an empty
    /// slot or a broken equipment.
    /// </summary>
    private ushort GetEquipTypeID(int nSlot) =>
        GetInventoryItem(nSlot) is { } item && !item.IsBroken ? item.TypeID : (ushort)0;

    /// <summary>CGObjChar::GetWeaponTypeID (sub_4EAD40): the weapon's TypeID, 0 without one.</summary>
    public ushort WeaponTypeID => GetEquipTypeID(WeaponSlot);

    /// <summary>CGObjChar::GetSlot7TypeID (sub_4EAD80): the shield slot's TypeID, 0 without one.</summary>
    public ushort ShieldTypeID => GetEquipTypeID(ShieldSlot);

    /// <summary>
    /// CGObjChar::GetArmorTypeID (sub_4EADC0): the TypeID of the equipment of kind 1 .. 6 (an equip
    /// that is not broken), 0 otherwise; a kind above 6 reads 0.
    /// </summary>
    public ushort GetArmorTypeID(int nIndex)
    {
        if (nIndex > 6 || nIndex < 0)
            return 0;
        int nSlot = s_armorSlots[nIndex];
        if (nSlot < 0)
            return 0;
        return GetInventoryItem(nSlot) is { IsEquip: true, IsBroken: false } item ? item.TypeID : (ushort)0;
    }

    /// <summary>CGObjChar::vf372 (1): the weapon can be used (a player: missing or not broken).</summary>
    public virtual bool IsWeaponUsable => true;
    /// <summary>CGObjPC::vf399: the shield slot can be used (a player: missing or not broken).</summary>
    public virtual bool IsShieldUsable => true;
    /// <summary>CGObjPC::vf400: the equipment slot of the kind can be used (0 above kind 6).</summary>
    public virtual bool IsArmorUsable(int nKind) => true;

    /// <summary>
    /// CCmdSource::OnEvent (vf07) of the character's command source: 0 for a player's net source;
    /// an AI's tactics pass it to their state (the AI fan-out).
    /// </summary>
    public virtual int OnCommandEvent(int nEvent, uint dwParam1, uint dwParam2) => 0;

    /// <summary>
    /// CGObjChar::CheckAttackableDefault (vf394, 0x5291D0, also NPCs): no skill object, silk pet or
    /// COS 1-2-3-7, no safe body mode of the target; a target of body mode 6 / 7 only when its skill
    /// block lets the character through; the free battle teams and a COS owner's safe modes.
    /// </summary>
    /// <remarks>
    /// Two players of one free battle team (5: none) are friends (0x3020). A target in body mode
    /// 6 / 7 is refused (0x3006) unless its skill block lets the character through
    /// (<see cref="Skills.SkillBlock.IsIncompatibleWith"/>: no hide buff, or a 'dttp' / 'dtt'
    /// detection that beats it).
    /// </remarks>
    public virtual bool CheckAttackableDefault(CharacterObject? target, int nFlags, out ushort wError)
    {
        wError = 0;
        // A skill object is no character here (SkillObject), so the original's IsSkillObject test
        // has nothing to refuse.
        if (target == null || target == this || target.IsSilkPet)
        {
            wError = 0x3006;
            return false;
        }
        if (RefTypeID.Is(target.TypeID, 1, 1, 2, 3, 7))
        {
            wError = 0x3006;
            return false;
        }
        // CGObjChar::IsSafeBodyMode: the character 2, the target 2 .. 4.
        if (BodyMode == 2 || target.BodyMode is 2 or 3 or 4)
        {
            wError = 0x3020;
            return false;
        }
        if (target.BodyMode is 6 or 7 && !target.SkillBlock.IsIncompatibleWith(this))
        {
            wError = 0x3006;
            return false;
        }
        if (target is PlayerCharacter targetPC && this is PlayerCharacter { IsInFreeBattleTeam: true } pc
            && pc.FreeBattleTeam != 5 && pc.FreeBattleTeam == targetPC.FreeBattleTeam)
        {
            wError = 0x3020;
            return false;
        }
        // A COS whose owner is in a safe body mode (2 .. 4). The original's free battle team test
        // that follows needs the COS to be a player, so it never refuses.
        if (target is Cos.CosObject { Owner.BodyMode: 2 or 3 or 4 })
        {
            wError = 0x3020;
            return false;
        }
        return true;
    }

    /// <summary>
    /// CGObjChar::IsEnemy (CallController3, the world context controller's slot 3): the world's
    /// enemy rule with the monster filter <paramref name="byFilter"/> (CGObjChar +m_byAllowFilter,
    /// 1 again after the call).
    /// </summary>
    public bool IsEnemy(CharacterObject? target, byte byFilter) => Controller.IsEnemy(this, target, byFilter);

    /// <summary>
    /// CGObjChar::IsEnemyDefault (vf356, 0x5299E0, also NPCs and players): not a silk pet, not in a
    /// safe body mode (2 .. 4); body modes 6 / 7 only for a monster whose AI takes them; not the
    /// caster of abnormal status 9 on the character, and the 'hitm' caster when there is one.
    /// </summary>
    /// <remarks>
    /// The AI flags of a monster's command source (GetAIFlags) are its reference tactics' Dw90.
    /// </remarks>
    public virtual bool IsEnemyDefault(CharacterObject? target, byte byFilter)
    {
        if (target == null || Items.CosSummonerItem.IsSilkPet(target.TypeID))
            return false;
        byte byMode = target.BodyMode;
        if (byMode is >= 2 and <= 4)
            return false;
        if (byMode is 6 or 7)
        {
            if (IsMonster)
            {
                if (this is not Npc.NpcObject { Tactics.Ref: { } tactics })
                {
                    Diagnostics.AssertFail("CGObjChar::IsEnemyDefault: no command source");
                    return false;
                }
                if ((tactics.Dw90 & 0x200) != 0)
                    return true;
            }
            return false;
        }
        // The caster of status 9 (sleep) on the character is spared.
        if (Abnormal.IsActive(9) && target.GameID == Abnormal[9].CasterID)
            return false;
        return SkillBlock.HitmBuff is not { } forced || forced.Data.CasterID == target.GameID;
    }

    /// <summary>CGObjChar::CheckAttackable (the world context controller's slot 5): the world's attack rule.</summary>
    public bool CheckAttackable(CharacterObject? target, int nFlags, out ushort wError) =>
        Controller.CheckAttackable(this, target, nFlags, out wError);

    /// <summary>
    /// The world context controller of the character's world (GameWorldContextEX +0x64, set by
    /// CGObj::EnterWorld from CGameWorld::GetWorldContextController).
    /// </summary>
    /// <remarks>
    /// A character outside any world (the original asserts) gets the forwarding rule of the
    /// field (<see cref="World.Controllers.WorldContextController.Detached"/>).
    /// </remarks>
    public World.Controllers.WorldContextController Controller =>
        World?.Controller ?? JmxVsro.GameServer.World.Controllers.WorldContextController.Detached;

    /// <summary>
    /// CGObjChar::Despawn (slot 219, GObjChar.cpp:667): the world context controller's slot 9, the
    /// death of the world (<see cref="DieDefault"/> outside the siege worlds; a cart then leaves its
    /// owner).
    /// </summary>
    public void Despawn(Game game) => Controller.Die(game, this);
}
