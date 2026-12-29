using JmxVsro.NavMesh;

namespace JmxVsro.GameServer.Objects.Npc;

// The IGObj slot of a monster the catch quests call (GObjMob.cpp; area ContentB).
public sealed partial class MonsterObject
{
    /// <summary>MSG 0x330F: a monster was trapped by a catch quest {DWORD the trap kind, the monster's game ID}.</summary>
    public const ushort MsgTrapped = 0x330F;

    /// <summary>
    /// CGObjMob::REH_OnTrapped (slot 184; GObjMob.cpp): the monster's place and its angle (degrees,
    /// truncated to a WORD) are handed out, 0x330F {<paramref name="dwKind"/>, game ID} goes to the
    /// region, then the monster leaves (life state 3). 1.
    /// </summary>
    /// <remarks>
    /// The original takes the place and the angle as optional pointers (NULL: not written); the
    /// port always hands them out. Another character's slot 184 (CGObjChar) answers 0: callers test
    /// for a monster first.
    /// </remarks>
    public int REH_OnTrapped(uint dwKind, out NavPlace place, out ushort wAngle)
    {
        place = Place;
        float fAngle = MathF.Atan2(Direction.Z, Direction.X);
        wAngle = unchecked((ushort)(int)(fAngle * (180.0f / MathF.PI)));
        Msg msg = new(MsgTrapped);
        msg.WriteUInt32(dwKind);
        msg.WriteUInt32(GameID);
        SendToBlock(msg);
        SetLifeState(3);
        return 1;
    }
}
