using JmxVsro.GameServer.Skills;

namespace JmxVsro.GameServer.Objects;

// The modifiers of a character: the 'pola' skills that make the monsters of some rarity classes
// spare it (GObjChar.cpp: CGObjChar::SetModifier, RecalcModifiers; +0x1C84 .. +0x1C90).
public abstract partial class CharacterObject
{
    // +0x1C90 m_vecModifier: the skills of the modifiers (the original keeps the RefSkill pointers).
    private readonly List<SkillData> _modifiers = [];

    /// <summary>+0x1C84 m_bModified: the character has modifiers.</summary>
    public bool IsModified { get; private set; }

    /// <summary>+0x1C88 m_dwModifierMask: the OR of the modifiers' masks ('pola' value 0).</summary>
    public uint ModifierMask { get; private set; }

    /// <summary>+0x1C8C m_dwModifierMax: the highest of the modifiers' levels ('pola' value 1).</summary>
    public uint ModifierMax { get; private set; }

    /// <summary>
    /// CGObjChar::SetModifier (GObjChar.cpp:1313): while modified, the skill is added (once) or
    /// removed (when present) and the modifiers are summed again; unmodified, an add makes the
    /// character modified, a removal only clears the list.
    /// </summary>
    public void SetModifier(bool bAdd, SkillData skill)
    {
        if (IsModified)
        {
            int nIndex = _modifiers.IndexOf(skill);
            if (bAdd)
            {
                if (nIndex >= 0)
                    return;
                _modifiers.Add(skill);
            }
            else
            {
                if (nIndex < 0)
                    return;
                _modifiers.RemoveAt(nIndex);
            }
            RecalcModifiers();
        }
        else if (!bAdd)
        {
            _modifiers.Clear();
        }
        else
        {
            _modifiers.Add(skill);
            IsModified = true;
            RecalcModifiers();
        }
    }

    // CGObjChar::RecalcModifiers (GObjChar.cpp:1347): no modifier leaves the character unmodified;
    // otherwise the OR of the masks and the highest level of the skills' 'pola' { mask, level }.
    private void RecalcModifiers()
    {
        if (_modifiers.Count == 0)
        {
            IsModified = false;
            ModifierMask = 0;
            ModifierMax = 0;
            return;
        }
        uint dwMask = 0;
        uint dwMax = 0;
        foreach (SkillData skill in _modifiers)
        {
            SkillParams p = skill.Params;
            if (!p.Has(SkillSlot.Pola))
                continue;
            dwMask |= p.GetU(SkillSlot.Pola, 0);
            uint dwLevel = p.GetU(SkillSlot.Pola, 1);
            if (dwMax < dwLevel)
                dwMax = dwLevel;
        }
        ModifierMask = dwMask;
        ModifierMax = dwMax;
    }
}
