using System.Globalization;
using JmxVsro.GameServer.Objects.Params;
using JmxVsro.GameServer.Util;
using JmxVsro.GameServer.World;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;
using JmxVsro.ServerCommon.Util;

namespace JmxVsro.GameServer.Objects.Npc;

/// <summary>The classes of a monster (the low nibble of its rarity, CGObjMob::GetMonsterClass).</summary>
public static class MonsterClass
{
    /// <summary>0: a normal monster.</summary>
    public const byte Normal = 0;
    /// <summary>1: a champion.</summary>
    public const byte Champion = 1;
    /// <summary>3: a unique (MOB_CLASS_UNIQUE).</summary>
    public const byte Unique = 3;
    /// <summary>4: a giant.</summary>
    public const byte Giant = 4;
}

/// <summary>
/// A monster (CGObjMob, GObjMob.cpp; TypeID 1-2-1): an NPC with a rarity (the low nibble its class,
/// the high nibble its type: 1 a party monster), which scales its HP, speeds and size, a life time
/// (the auto monster, thieves and hunters) and the quest timers of two quest monsters.
/// </summary>
/// <remarks>
/// The drops are in MonsterObject.Drops.cs, the monster pair in MonsterObject.Link.cs, the tick
/// events in MonsterObject.Events.cs, ActivateAI and the trap in MonsterObject.QuestSlots*.cs; the
/// block change tells the tactics (event 13, <see cref="ChangeBlock"/>).
/// </remarks>
public sealed partial class MonsterObject : NpcObject
{
    // The source file the CLAMP line of the regeneration names (s_szGObjMobFile).
    private const string GObjMobFile = "D:\\WORK2005\\Source\\SilkroadOnline\\Server\\SR_GameServer\\GObjMob.cpp";

    /// <summary>A life time that never ends.</summary>
    public const uint NoLifeTime = 0xFFFFFFFF;

    private readonly byte _random;
    private int _questTimer;
    private bool _questTimerOn;

    /// <summary>
    /// CGObjMob::Reset (0x4C... GObjMob.cpp): scale 1, interaction 5 (the attack), no life time, a
    /// random byte for thieves and hunters; the rarity of the spawn (the byte +0x50 of its data).
    /// </summary>
    public MonsterObject(InstanceCOS record, byte byRarity) : base(record)
    {
        AddAvailableInteraction(5);
        _random = (byte)Random.Shared.Next(256);
        Rarity = byRarity;
    }

    /// <summary>+m_byRarity: the class (low nibble) and the type (high nibble).</summary>
    public byte Rarity { get; }
    /// <summary>+m_fRarityScale: the size and speed scale of the class.</summary>
    public float RarityScale { get; private set; } = 1f;
    /// <summary>+m_dwLifeTime: the milliseconds left (<see cref="NoLifeTime"/>: forever).</summary>
    public uint LifeTime { get; private set; } = NoLifeTime;
    /// <summary>+m_bySummonValue (special kind 2).</summary>
    public byte SummonValue { get; private set; }
    /// <summary>+0x1D20: the hive ID of the nest that spawned the monster (CGameWorld::SpawnObject).</summary>
    public uint HiveID { get; set; }

    /// <summary>CGObjMob::GetMonsterClass: the low nibble of the rarity.</summary>
    public byte Class => (byte)(Rarity & 0x0F);
    /// <summary>CGObjMob::GetMonsterType: the high nibble of the rarity.</summary>
    public byte Type => (byte)(Rarity >> 4);
    /// <summary>CGObjMob::IsPartySupportMonster: type 1.</summary>
    public bool IsPartyMonster => (Rarity & 0xF0) == 0x10;

    /// <summary>
    /// CGObjMob::vf359 (0x4C15C0): the experience factor of the kind: a party monster 7.5 (another
    /// type asserts and counts 1), times 2 for a champion, 15 a giant, 60 class 5, 4 class 6, 30 class
    /// 7; class 0 / 3 / 8 keep it; another class gives 1.
    /// </summary>
    public override float ExpKindFactor
    {
        get
        {
            float f = 1f;
            switch (Type)
            {
                case 0:
                    break;
                case 1:
                    f = 7.5f;
                    break;
                default:
                    Diagnostics.AssertFail("CGObjMob::vf359: type " + Type);
                    break;
            }
            return Class switch
            {
                0 or 3 or 8 => f,
                1 => f + f,
                4 => (float)(f * 15.0),
                5 => (float)(f * 60.0),
                6 => (float)(f * 4.0),
                7 => (float)(f * 30.0),
                _ => 1f,
            };
        }
    }
    /// <summary>CGObj::IsThiefMonster (slot 237): TypeID 1-2-1-2.</summary>
    public bool IsThief => RefTypeID.Is(TypeID, 1, 1, 2, 1, 2);
    /// <summary>CGObj::IsHunterMonster (slot 239): TypeID 1-2-1-3.</summary>
    public bool IsHunter => RefTypeID.Is(TypeID, 1, 1, 2, 1, 3);

    /// <summary>
    /// CGObjMob::Initialize (slot 212): the NPC's initialisation, the rarity scale, the parameters
    /// and the post initialisation; the life time (60 s for the auto monster
    /// <paramref name="dwAutoMobRefObjID"/>, 20 s for a thief or hunter); the quest timers of
    /// MOB_QT_01_WINGTRIBE (180 s) and MOB_QT_02_PUNISHER_CLON (300 s).
    /// </summary>
    public bool Initialize(GameMap map, uint dwGameID, ushort wWorldID, ushort wLayerID, uint dwAutoMobRefObjID)
    {
        if (!Initialize(map, dwGameID, wWorldID, wLayerID))
            return false;
        InitRarityScale();
        InitParams();
        PostInitialize();
        if (Ref!.ID == dwAutoMobRefObjID)
            LifeTime = 60000;
        else if (IsThief)
            LifeTime = 20000;
        else
            LifeTime = IsHunter ? 20000u : NoLifeTime;
        string code = Ref.CodeName128;
        if (string.Equals(code, "MOB_QT_01_WINGTRIBE", StringComparison.OrdinalIgnoreCase))
        {
            _questTimer = 180000;
            _questTimerOn = true;
        }
        if (string.Equals(code, "MOB_QT_02_PUNISHER_CLON", StringComparison.OrdinalIgnoreCase))
        {
            _questTimer = 300000;
            _questTimerOn = true;
        }
        return true;
    }

    // CGObjMob::InitRarityScale: champion 1.5, giant 3.0, class 6 1.7; 0 / 3 / 5 / 7 / 8 1.0, another asserts.
    private void InitRarityScale()
    {
        switch (Class)
        {
            case 1:
                RarityScale = 1.5f;
                return;
            case 4:
                RarityScale = 3.0f;
                return;
            case 6:
                RarityScale = 1.7f;
                return;
            case 0:
            case 3:
            case 5:
            case 7:
            case 8:
                break;
            default:
                Diagnostics.AssertFail("CGObjMob::InitRarityScale: class " + Class);
                break;
        }
        RarityScale = 1f;
    }

    /// <summary>
    /// CGObjMob::LoadRefParams: the NPC's parameters, then the HP percent of the type (1000 for a
    /// party monster, else 100) times the class factor (2, 20, 100, 4, 30) as the percent of HP;
    /// a unique (3) and class 8 keep their HP.
    /// </summary>
    protected override void LoadRefParams(uint dwArg1)
    {
        base.LoadRefParams(dwArg1);
        float fHP = 100f;
        switch (Type)
        {
            case 0:
                break;
            case 1:
                fHP = 1000f;
                break;
            default:
                Diagnostics.AssertFail("CGObjMob::LoadRefParams: type " + Type);
                break;
        }
        switch (Class)
        {
            case 0:
                break;
            case 1:
                fHP += fHP;
                break;
            case 4:
                fHP = (float)(fHP * 20.0);
                break;
            case 5:
                fHP = (float)(fHP * 100.0);
                break;
            case 6:
                fHP = (float)(fHP * 4.0);
                break;
            case 7:
                fHP = (float)(fHP * 30.0);
                break;
            case 3:
            case 8:
                return;
            default:
                Diagnostics.AssertFail("CGObjMob::LoadRefParams: class " + Class);
                return;
        }
        Params.Set(ParamID.MaxHP, ParamCategory.Percent, 0, fHP);
    }

    /// <summary>
    /// CGObjMob::PostInitialize: the NPC's, then the speeds scaled by the rarity, kept as the base
    /// of parameters 23 / 24 (the movers' speeds are set, not sent).
    /// </summary>
    protected override void PostInitialize()
    {
        base.PostInitialize();
        float fWalk = RarityScale * Movement.WalkSpeed;
        Movement.WalkSpeed = fWalk;
        Movement.RunSpeed *= RarityScale;
        Params.Set(ParamID.WalkSpeed, ParamCategory.Base, 0, fWalk);
        Params.Set(ParamID.RunSpeed, ParamCategory.Base, 0, Movement.RunSpeed);
    }

    /// <summary>CGObjMob::GetBCRadius: the reference's radius scaled by the rarity.</summary>
    public override ushort BCRadius => (ushort)(int)((Ref?.BCRadius ?? 0) * RarityScale);

    /// <summary>
    /// CGObjMob::IsEnemyDefault (vf356, 0x5298C0): the character's rule, then no player holding a
    /// stone buff and no mercenary. With the filter on, a monster of type 1 spares a modified
    /// character (a COS for its owner, <see cref="CharacterObject.SetModifier"/>) by its rarity
    /// class: 0 bit 0, 1 bit 1, 3 bit 2, 6 bit 3, while its level is not above the highest modifier.
    /// </summary>
    public override bool IsEnemyDefault(CharacterObject? target, byte byFilter)
    {
        if (!base.IsEnemyDefault(target, byFilter) || (target is PlayerCharacter && target.SkillBlock.StoneBuff != null)
            || target!.IsMercenary)
            return false;
        if (byFilter != 0)
        {
            CharacterObject? chr = target;
            if (target.IsCos && target is Cos.CosObject cos)
                chr = cos.Owner;
            if (IsMonsterType1 && chr is { IsModified: true })
            {
                uint dwMask = chr.ModifierMask;
                uint dwMax = chr.ModifierMax;
                bool bClear;
                switch (Rarity & 0xF)
                {
                    case 0:
                        return (dwMask & 1) == 0 || Level > dwMax;
                    case 1:
                        bClear = (dwMask & 2) == 0;
                        break;
                    case 3:
                        bClear = (dwMask & 4) == 0;
                        break;
                    case 6:
                        bClear = (dwMask & 8) == 0;
                        break;
                    default:
                        return true;
                }
                if (!bClear && Level <= dwMax)
                    return false;
            }
        }
        return true;
    }

    /// <summary>CGObjMob::OnDamageDealt (slot 322): a thief or hunter that hits lives 20 s more.</summary>
    public override void OnDamageDealt(Game game, CharacterObject hit, bool bKilled)
    {
        if (IsThief || IsHunter)
            LifeTime = 20000;
    }

    /// <summary>CGObjMob::TakeDamageDefault (slot 317, 0x52A8E0): the NPC's damage; a thief or hunter that is hit lives 20 s more.</summary>
    protected internal override void TakeDamageDefault(Game game, CharacterObject? attacker, int nDamage, int nThreat, ushort wHitKind)
    {
        base.TakeDamageDefault(game, attacker, nDamage, nThreat, wHitKind);
        if (IsThief || IsHunter)
            LifeTime = 20000;
    }

    /// <summary>
    /// CGObjMob::Update: the NPC's update; a living monster with a life time loses the elapsed
    /// milliseconds and leaves (3) when it runs out; a quest timer that ran out sets leaving at
    /// every later update; then the world timer of a class 7 monster (MonsterObject.WorldTimer.cs).
    /// </summary>
    public override void Update(float fElapsed, Game? game = null)
    {
        base.Update(fElapsed, game);
        if (LifeTime != NoLifeTime && LifeState == 1)
        {
            uint dwElapsed = unchecked((uint)(long)(fElapsed * 1000.0));
            if (LifeTime > dwElapsed)
            {
                LifeTime -= dwElapsed;
            }
            else
            {
                SetLifeState(3);
                LifeTime = 0;
            }
        }
        if (_questTimerOn)
        {
            _questTimer = (int)(_questTimer - fElapsed * 1000.0);
            if (_questTimer <= 0)
                SetLifeState(3);
        }
        TickWorldTimer(game, fElapsed);
    }

    /// <summary>
    /// CGObjMob::RegenerateHPMP: a living monster standing or sitting recovers MaxContain HP of the
    /// reference (at most its maximum; a negative maximum is logged, line 737).
    /// </summary>
    protected override void RegenerateHPMP()
    {
        if (LifeState != 1)
            return;
        if (MotionState != 0 && MotionState != 4)
            return;
        if (!RegenHP)
            return;
        int nHP = Ref?.MaxContain ?? 0;
        if (MaxHP < 0)
        {
            NetEngineLog.Write(LogFlags.FatalToFile, string.Create(CultureInfo.InvariantCulture,
                $"CLAMP() ==> min({0.0:F3}) exceeded max({(double)MaxHP:F3}) value), File: {GObjMobFile}, Line: 737"));
            nHP = 0;
        }
        else if (nHP < 0)
        {
            Recover(0, 0, VitalFlags.Regen);
            return;
        }
        if (nHP >= MaxHP)
            nHP = MaxHP;
        Recover(nHP, 0, VitalFlags.Regen);
    }

    /// <summary>CGObjMob::SetSummoned: the special kind 2 with its value.</summary>
    public void SetSummoned(byte byValue)
    {
        Flags |= NpcFlags.Special;
        SpecialKind = 2;
        SummonValue = byValue;
    }

    /// <summary>
    /// CGObjMob::WriteToStream: the NPC's spawn data; with the special flag the kind and its DWORD
    /// (1: HP per mille, 2: the summon value, else 0); the rarity; a thief or hunter adds its
    /// random byte.
    /// </summary>
    public override void WriteData(ByteStream stream, int nMode)
    {
        base.WriteData(stream, nMode);
        if ((Flags & NpcFlags.Special) != 0)
        {
            stream.WriteByte(SpecialKind);
            if (SpecialKind == 1)
                stream.WriteDword(unchecked((uint)(1000 * CurHP / MaxHP)));
            else if (SpecialKind == 2)
                stream.WriteDword(SummonValue);
            else
                stream.WriteDword(0);
        }
        stream.WriteByte(Rarity);
        if (IsThief || IsHunter)
            stream.WriteByte(_random);
    }
}

public sealed partial class MonsterObject
{
    /// <summary>
    /// CGObjMob::ChangeRegionLink (slot 236, GObjMob.cpp:385): a monster that gets a block tells
    /// its tactics first (event 13 with the block: the monsters around gather), then the block
    /// changes as for any object.
    /// </summary>
    protected override void ChangeBlock(MessageBlock? to, bool bSetRegion, byte byReason)
    {
        if (to != null)
            Tactics?.OnEvent(13, 0, 0, to);
        base.ChangeBlock(to, bSetRegion, byReason);
    }
}
