using JmxVsro.GameServer.Commands;
using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Triggers;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Objects;

// The event zones a player walks into (CGObjPC::UseTeleport, slot 309).
public sealed partial class PlayerCharacter
{
    /// <summary>The answer of a refused event zone teleport (0x300C).</summary>
    public const ushort MsgEventZoneTeleportError = 0x300C;

    /// <summary>
    /// CGObjPC::UseTeleport (GObjPC.cpp): the character's (<see cref="CharacterObject.UseTeleport"/>)
    /// first, its result when not 0. Then the world event 0x10301 {world / layer, JID, the zone's
    /// ID, flag as a BYTE}. A "TELEPORT" zone (the case ignored) then moves the player along the
    /// first link of its teleport (Params[4], +0x4C; a link count other than 1 asserts): 0x300C
    /// {0x0C03} while teleporting standing still (the skill block's +1D4 is only ever 0), 0x300C
    /// {0x0C04} while riding or with a cart, nothing for GATE_TEMPLE_THIEF_GATE on a teenage shard,
    /// a refused <see cref="CheckTeleportLink"/> 0xB05A {result}, else the teleport state 1 with
    /// the job value 3 to the link's target teleport after 0.01 s. 0.
    /// </summary>
    public override int UseTeleport(Game game, RefEventZone target, int nFlag)
    {
        int nResult = base.UseTeleport(game, target, nFlag);
        if (nResult != 0)
            return nResult;

        uint dwWorldLayer = GameTriggerEventTypes.MakeWorldLayer(WorldID, LayerID);
        GameEventArg arg = new();
        arg.WriteUInt32(dwWorldLayer).WriteUInt32(JID).WriteUInt32(target.ID).WriteByte(unchecked((byte)nFlag));
        game.Worlds.FireTriggerEvent(dwWorldLayer, GameTriggerEventTypes.PositionEventZone, arg);

        if (!string.Equals(target.Kind, "TELEPORT", StringComparison.OrdinalIgnoreCase))
            return 0;

        ushort wError;
        if (TeleportState != 0 && !Movement.IsMoving)
        {
            wError = 0x0C03;
        }
        else if (CosMgr.Ride != null || CosMgr.Cart != null)
        {
            wError = 0x0C04;
        }
        else
        {
            uint dwTeleportID = target.Params[4];
            if (dwTeleportID == 0)
                Diagnostics.AssertFail("CGObjPC::UseTeleport: no teleport");
            RefTeleport? teleport = game.RefData.FindTeleport(dwTeleportID);
            if (game.Services.HasMain && game.Services.Main.ShardInfo.Teenage == 1
                && string.Equals(teleport?.CodeName128, "GATE_TEMPLE_THIEF_GATE", StringComparison.OrdinalIgnoreCase))
            {
                return 0;
            }
            if (teleport == null || teleport.Links.Count != 1)
                Diagnostics.AssertFail("CGObjPC::UseTeleport: link count");
            RefTeleLink? link = teleport != null && teleport.Links.Count != 0 ? teleport.Links[0] : null;
            if (link?.TargetTeleport == null)
            {
                Diagnostics.AssertFail("CGObjPC::UseTeleport: no link");
                return 0;
            }
            ushort wCheck = CheckTeleportLink(game, link);
            if (wCheck != 1)
            {
                SendError(TeleportCommands.MsgTeleportAnswer, wCheck);
                return 0;
            }
            SetTeleportState(new TeleportTarget(TeleportTargetKind.Record48, link.TargetTeleport), 1, 3, 0.01f);
            return 0;
        }
        if (AllocClientMsg(MsgEventZoneTeleportError) is { } msg)
        {
            msg.WriteUInt16(wError);
            SendClientMsg(msg);
        }
        return 0;
    }
}
