using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.World.Instances;

/// <summary>
/// CGameWorld_Chins_Floor5 / CGameWorld_Chins_Floor6 (CGameWorld_Chins, GameWorld.cpp /
/// EventArg.h): the floors 5 and 6 of Chin's tomb, public instance worlds (m_dw3C 1) whose layer
/// check (slot 47) builds the trigger script of the floor.
/// </summary>
/// <remarks>
/// Not ported yet (noted): the triggered actors of the floor (TriggeredActorStep: the wave and
/// portal spawners, the triggers); the check answers 1. Slot 10 only asserts the world ID, which is
/// always this world's here.
/// </remarks>
public sealed class QinShiFloorGameWorld(RefGameWorld refWorld, GameWorldKind kind) : GameWorld(refWorld, kind)
{
    /// <summary>CGameWorld_Chins_Floor5 / Floor6::vf47: the floor's triggered actors (noted), 1.</summary>
    public override byte CheckWorldLayer(Game game, ushort wWorldID, ushort wLayerID)
    {
        GameWorldManager.NoteFloorActors();
        return 1;
    }
}

/// <summary>
/// CGameWorld_RocTop (GameWorld_Siege.cpp): the top of the Roc mountain, a public instance world
/// (m_dw3C 1): no riding pet or cart in INS_ROC_TOP (CheckEnter 0x1C30, IsCosRidingAllowed 0), the
/// players counted in the log on entry and leave.
/// </summary>
/// <remarks>
/// Not ported yet (noted): the Roc top manager (g_pRocTopManager: SetWorldKey of CheckWorldLayer,
/// the close of Update with UIIT_MSG_QUEST_ROC_DISAPPEAR), the layer data and handlers of
/// CreateLayer, the monster event handlers of OnObjectEnter (MOB_RM_ROC timers, the seal stone
/// monsters; the event handlers). The monster log "RocWorldLog MonsterAdvent MonsterCodename:
/// [%s]" is kept.
/// </remarks>
public sealed class RocTopGameWorld(RefGameWorld refWorld) : GameWorld(refWorld, GameWorldKind.RocTop)
{
    private static int s_nManagerNoted, s_nHandlersNoted;

    private bool IsRocTop => Ref.WorldCodeName128 == "INS_ROC_TOP";

    /// <summary>CGameWorld_RocTop::vf48: 0 in INS_ROC_TOP.</summary>
    public override bool IsCosRidingAllowed => !IsRocTop;

    /// <summary>CGameWorld_RocTop::vf20: a player riding or with a cart may not enter INS_ROC_TOP (0x1C30); else the base check.</summary>
    public override byte CheckEnter(PlayerObject player, ushort wLayerID)
    {
        if (IsRocTop && player is PlayerCharacter pc && (pc.CosMgr.Ride != null || pc.CosMgr.Cart != null))
            return unchecked((byte)0x1C30);
        return base.CheckEnter(player, wLayerID);
    }

    /// <summary>CGameWorld_RocTop::vf47: the layer must exist (asserted, 0); the Roc top manager's world key (noted), 1.</summary>
    public override byte CheckWorldLayer(Game game, ushort wWorldID, ushort wLayerID)
    {
        if (GetLayer(wLayerID) == null)
        {
            Diagnostics.AssertFail("CGameWorld_RocTop::CheckWorldLayer: layer");
            return 0;
        }
        NoteOnce(ref s_nManagerNoted, "the Roc top manager (g_pRocTopManager: the world key, the close of the world, its layer data)");
        return 1;
    }

    /// <summary>CGameWorld_RocTop::vf14: the base entry; a monster is logged, a player's layer count too.</summary>
    public override byte OnObjectEnter(ushort wLayerID, GameObject obj)
    {
        byte byResult = base.OnObjectEnter(wLayerID, obj);
        if (obj.IsMonster)
        {
            NoteOnce(ref s_nHandlersNoted, "the Roc top monster event handlers (ROCTOP_WORLD_EVENT_HANDLERS, the event handlers)");
            Diagnostics.Log(0x3000000, $"RocWorldLog MonsterAdvent MonsterCodename: [{obj.Ref?.CodeName128}]");
        }
        if (obj is PlayerObject)
            LogUserCount(wLayerID);
        return byResult;
    }

    /// <summary>CGameWorld_RocTop::vf15: the base leave and the layer count.</summary>
    public override byte OnPlayerLeave(PlayerObject player, ushort wLayerID)
    {
        byte byResult = base.OnPlayerLeave(player, wLayerID);
        LogUserCount(wLayerID);
        return byResult;
    }

    /// <summary>CGameWorld_RocTop::vf16: the base update; the close by the Roc top manager is not ported (noted).</summary>
    public override void Update(Game game)
    {
        base.Update(game);
        NoteOnce(ref s_nManagerNoted, "the Roc top manager (g_pRocTopManager: the world key, the close of the world, its layer data)");
    }

    // LogRocTopUserCount: "RocWorldInfo Layer : %d UserCount : %d ".
    private void LogUserCount(ushort wLayerID)
    {
        if (GetLayer(wLayerID) is { } layer)
            Diagnostics.Log(LogFlags.Notify, $"RocWorldInfo Layer : {wLayerID} UserCount : {layer.Users.Count} ");
    }
}
