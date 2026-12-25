using JmxVsro.GameServer.World;
using JmxVsro.ServerCommon.Records;

namespace JmxVsro.GameServer.Objects.Npc;

/// <summary>
/// A town NPC (CGObjNPCNPC, GObjNPCNPC.cpp; TypeID 1-2-2): an NPC that stands, never regenerates
/// (its update is CGObj's only) and has no vital changes.
/// </summary>
/// <remarks>
/// Its shop (InitShop), the interactions of the reference and of the code name rules, the talk
/// menus, the repairs and the quotations are the NPC interactions of the Phase 4 fan-out.
/// </remarks>
public sealed class NpcNpcObject(InstanceCOS record) : NpcObject(record)
{
    /// <summary>CGObjNPCNPC::Initialize (slot 212, 0x4C6350): the NPC's, the parameters, the post initialisation.</summary>
    public override bool Initialize(GameMap map, uint dwGameID, ushort wWorldID, ushort wLayerID)
    {
        if (!base.Initialize(map, dwGameID, wWorldID, wLayerID))
            return false;
        InitParams();
        PostInitialize();
        return true;
    }

    /// <summary>CGObjNPCNPC::vf211 (0x4C7910): only CGObj's update (no movers, schedules or vitals).</summary>
    public override void Update(float fElapsed)
    {
    }

    /// <summary>CGObjNPCNPC::vf310 (0x4C79F0): one BYTE 0.</summary>
    protected override void WriteVitalInfo(byte byMode, Msg msg) => msg.WriteByte(0);

    /// <summary>CGObjNPCNPC slot 313 (0x4C5D50): nothing is sent.</summary>
    public override byte SendVitalChange() => 0;
}
