using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Skills;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Records;

namespace JmxVsro.GameServer;

/// <summary>
/// The skill objects of the world (CGSkillObject, GSkillObject.cpp): their creation by an 'efr3'
/// skill (CGObjFactory::CreateNPC of a _DUMMY record with the skill and the caster) and their
/// update (UpdateLinkedObjects&lt;CGSkillObject&gt; of CGame::UpdateObjects, Game.cpp).
/// </summary>
public sealed partial class Game
{
    private readonly List<SkillObject> _skillObjects = [];

    /// <summary>CClassLink&lt;CGSkillObject&gt; (0xC825D8): the skill objects in the order they were linked.</summary>
    public IReadOnlyList<SkillObject> SkillObjects => _skillObjects;

    /// <summary>
    /// CGObjFactory::CreateNPC of a _DUMMY record (table 0x1C, reference object -1) with the
    /// SKILLOBJ_SPAWN {skill ID, caster} at the caster's world: a new game ID, the object
    /// initialised (<see cref="SkillObject.Initialize"/>: it enters the world at the caster's
    /// place), linked and added to the game. Null when the dummy reference object is missing or
    /// Initialize fails (the game ID stays taken, as for the other objects of the factory).
    /// </summary>
    public SkillObject? CreateSkillObject(CharacterObject caster, SkillData skill)
    {
        InstanceDummy record = new();
        record.InitData();
        record.ResolveRefObj(_services.RefData);
        if (record.RefObj is not { } refObj)
        {
            Diagnostics.AssertFail("CreateSkillObject: no DUMMY_OBJECT");
            return null;
        }
        SkillObject obj = new();
        uint dwGameID = ObjectIds.Allocate();
        if (!obj.Initialize(Map, dwGameID, refObj, caster, skill, skill.ID, _tickCount(),
                            SkillEngine.ActionIds))
        {
            return null;
        }
        _skillObjects.Add(obj);
        _objects.TryAdd(dwGameID, obj);
        return obj;
    }

    /// <summary>
    /// UpdateLinkedObjects&lt;CGSkillObject&gt;: each skill object updates
    /// (<see cref="SkillEngine.UpdateSkillObject"/>); one in life state 3 is removed.
    /// </summary>
    private void UpdateSkillObjects()
    {
        for (int i = 0; i < _skillObjects.Count;)
        {
            SkillObject obj = _skillObjects[i];
            SkillEngine.UpdateSkillObject(obj);
            if (obj.LifeState == 3)
            {
                RemoveObject(obj);
                // The removal unlinked it (a removal during the update may have taken others).
                int nAt = _skillObjects.IndexOf(obj);
                if (nAt < 0)
                    continue;
            }
            ++i;
        }
    }

    // The game part of the removal of a skill object (CGSkillObject::Release, vf214): the buffs
    // it gave end and it leaves the class link.
    private void ReleaseSkillObject(SkillObject obj)
    {
        SkillEngine.ReleaseSkillObject(obj);
        _skillObjects.Remove(obj);
    }
}
