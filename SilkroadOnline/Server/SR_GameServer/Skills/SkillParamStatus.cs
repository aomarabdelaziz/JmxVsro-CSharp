using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Params;

namespace JmxVsro.GameServer.Skills;

/// <summary>
/// A parameter status of an engaged skill (Skill::sAfterEngageSkillActor, sSkillActor::AddParamStatus
/// sub_596960): the 'pmhp' / 'pmmp' / 'pmdg' / 'pmdp' parameters that are not of kind 2, 'php1',
/// 'pmp1', 'pao' and 'pcdu'. It lives in the block's list until its update ends it; then its
/// modifiers leave the character.
/// </summary>
public sealed class SkillParamStatus
{
    private const uint PmdgApplied = 1, PmdpApplied = 2;

    private readonly SkillData _skill;
    // +10: the 'pmdg' / 'pmdp' modifiers are set.
    private uint _dw10;

    private SkillParamStatus(SkillData skill, uint dwTick)
    {
        _skill = skill;
        Tick = dwTick;
    }

    /// <summary>The key of the status' parameter modifiers (the original passes the status' address).</summary>
    public uint ParamKey { get; } = SkillAction.NewParamKey();

    /// <summary>dwTick: the engage.</summary>
    public uint Tick { get; }

    /// <summary>The skill of the status.</summary>
    public SkillData Skill => _skill;

    /// <summary>sSkillActor::AddParamStatus (sub_596960): the status of the skill, null when it has none of the parameters.</summary>
    public static SkillParamStatus? Create(SkillData skill, uint dwNow)
    {
        SkillParams p = skill.Params;
        if ((p.Has(SkillSlot.Pmhp) && p.Get(SkillSlot.Pmhp, 3) != 2) || (p.Has(SkillSlot.Pmmp) && p.Get(SkillSlot.Pmmp, 3) != 2)
            || (p.Has(SkillSlot.Pmdg) && p.Get(SkillSlot.Pmdg, 3) != 2) || (p.Has(SkillSlot.Pmdp) && p.Get(SkillSlot.Pmdp, 3) != 2)
            || p.Has(SkillSlot.Php1) || p.Has(SkillSlot.Pmp1) || p.Has(SkillSlot.Pao) || p.Has(SkillSlot.Pcdu))
        {
            return new SkillParamStatus(skill, dwNow);
        }
        return null;
    }

    /// <summary>
    /// sAfterEngageSkillActor::Update (ZoeZoeRnd.cpp): false when the status ends.
    /// 'pmhp' / 'pmmp' (until [0] ms passed: then the regeneration is back): while the regeneration
    /// is on, kind 0 takes [2] percent of the current value plus [1] once, kind 1 lowers the
    /// maximum by [1] (or [2] percent) and the regeneration stops. 'pmdg' / 'pmdp' kind 1 lower
    /// 178 / 179 (multiply) or 5 / 6 (rate) once, until [0] ms passed. 'php1' / 'pmp1' leave 1 HP
    /// / MP, 'pao' stops the character in motion 13 for [0] ms, 'pcdu' rolls a player's storage
    /// state; all of these end at once.
    /// </summary>
    /// <remarks>Not ported yet: 'pcdu' (CGObjPC::RollStorageState) logs once.</remarks>
    public bool Update(Game game, CharacterObject chr, uint dwNow, Action<string> noteOnce)
    {
        SkillParams p = _skill.Params;
        ParamKeeper param = chr.Params;
        uint dwKey = ParamKey;
        if (p.Has(SkillSlot.Pmhp))
        {
            if (dwNow - Tick >= p.GetU(SkillSlot.Pmhp, 0))
            {
                chr.RegenHP = true;
                return false;
            }
            if (chr.RegenHP)
            {
                uint dwKind = p.GetU(SkillSlot.Pmhp, 3);
                if (dwKind == 0)
                {
                    uint dwLoss = unchecked(p.GetU(SkillSlot.Pmhp, 2) * (uint)chr.CurHP);
                    double dHP = dwLoss / 100.0 + p.GetU(SkillSlot.Pmhp, 1);
                    chr.TakeDamage(game, null, (int)dHP, 0, 4);
                }
                else if (dwKind == 1)
                {
                    if (p.Get(SkillSlot.Pmhp, 1) != 0)
                        param.Set(ParamID.MaxHP, ParamCategory.Base, dwKey, -(float)(double)p.GetU(SkillSlot.Pmhp, 1));
                    else if (p.Get(SkillSlot.Pmhp, 2) != 0)
                        param.Set(ParamID.MaxHP, ParamCategory.Rate, dwKey, -(float)(double)p.GetU(SkillSlot.Pmhp, 2));
                    if (chr is PlayerCharacter)
                        chr.SendCharStats();
                }
                chr.RegenHP = false;
            }
        }
        if (p.Has(SkillSlot.Pmmp))
        {
            if (dwNow - Tick >= p.GetU(SkillSlot.Pmmp, 0))
            {
                chr.RegenMP = true;
                return false;
            }
            if (chr.RegenMP)
            {
                uint dwKind = p.GetU(SkillSlot.Pmmp, 3);
                if (dwKind == 0)
                {
                    uint dwLoss = unchecked(p.GetU(SkillSlot.Pmmp, 2) * (uint)chr.CurMP);
                    double dMP = dwLoss / 100.0 + p.GetU(SkillSlot.Pmmp, 1);
                    chr.ConsumeHpMp(0, (int)dMP, 4);
                }
                else if (dwKind == 1)
                {
                    if (p.Get(SkillSlot.Pmmp, 1) != 0)
                        param.Set(ParamID.MaxMP, ParamCategory.Base, dwKey, -(float)(double)p.GetU(SkillSlot.Pmmp, 1));
                    else if (p.Get(SkillSlot.Pmmp, 2) != 0)
                        param.Set(ParamID.MaxMP, ParamCategory.Rate, dwKey, -(float)(double)p.GetU(SkillSlot.Pmmp, 2));
                    if (chr is PlayerCharacter)
                        chr.SendCharStats();
                }
                chr.RegenMP = false;
            }
        }
        if (p.Has(SkillSlot.Pmdg))
        {
            if (dwNow - Tick >= p.GetU(SkillSlot.Pmdg, 0))
            {
                _dw10 = 0;
                return false;
            }
            if ((_dw10 & PmdgApplied) == 0)
            {
                if (p.Get(SkillSlot.Pmdg, 3) == 1)
                {
                    param.Set(178, ParamCategory.Multiply, dwKey, -(float)(double)p.GetU(SkillSlot.Pmdg, 1));
                    param.Set(179, ParamCategory.Multiply, dwKey, -(float)(double)p.GetU(SkillSlot.Pmdg, 2));
                }
                _dw10 |= PmdgApplied;
            }
        }
        if (p.Has(SkillSlot.Pmdp))
        {
            if (dwNow - Tick >= p.GetU(SkillSlot.Pmdp, 0))
            {
                _dw10 = 0;
                return false;
            }
            if ((_dw10 & PmdpApplied) == 0)
            {
                if (p.Get(SkillSlot.Pmdp, 3) == 1)
                {
                    param.Set(5, ParamCategory.Rate, dwKey, -(float)(double)p.GetU(SkillSlot.Pmdp, 1));
                    param.Set(6, ParamCategory.Rate, dwKey, -(float)(double)p.GetU(SkillSlot.Pmdp, 2));
                }
                _dw10 |= PmdpApplied;
            }
        }
        if (p.Has(SkillSlot.Php1))
        {
            chr.ConsumeHpMp(chr.CurHP - 1, 0, 4);
            return false;
        }
        if (p.Has(SkillSlot.Pmp1))
        {
            chr.ConsumeHpMp(0, chr.CurMP - 1, 4);
            return false;
        }
        if (p.Has(SkillSlot.Pao))
        {
            game.SkillEngine.StopActions(chr, 0);
            float fTime = (float)(p.GetU(SkillSlot.Pao, 0) / 1000.0);
            chr.SetMotionState(13, 0, fTime);
            return false;
        }
        if (p.Has(SkillSlot.Pcdu))
        {
            if (chr is PlayerCharacter)
                noteOnce("the storage state roll of a 'pcdu' skill (CGObjPC::RollStorageState)");
            return false;
        }
        return true;
    }
}
