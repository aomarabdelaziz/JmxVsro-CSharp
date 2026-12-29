using JmxVsro.NavMesh;
using JmxVsro.ServerCommon.Util;

namespace JmxVsro.GameServer.Objects.Player;

/// <summary>
/// sSpot (sSpot.h, 0x2C bytes): one spot a quest marks for the client (a place or an object).
/// </summary>
/// <remarks>
/// The ID the client gets is the address of the pooled spot in the original; here a number the
/// player's spots hand out, unique among them (the client only echoes it back in 0x30D7).
/// </remarks>
public sealed class PlayerSpot
{
    /// <summary>The spot's ID (the original's sSpot address).</summary>
    public uint ID { get; init; }
    /// <summary>+05 m_byKind: 1 a position, 2 an object (0x82 with the flag); bit 1 sends <see cref="ObjectID"/>.</summary>
    public byte Kind { get; init; }
    /// <summary>+08 m_Place: the region and the position.</summary>
    public NavPlace Place { get; init; }
    /// <summary>+20 m_dwObjID: the object of an object spot.</summary>
    public uint ObjectID { get; init; }
    /// <summary>+24 m_dwQuestID (UnregisterSpotByQuest).</summary>
    public uint QuestID { get; init; }
    /// <summary>+28 m_by28.</summary>
    public byte By28 { get; init; }

    /// <summary>sub_57A7C0: ID, kind, +28, region, the position as three ints, the object ID when bit 1 of the kind is set.</summary>
    public void Write(Msg msg)
    {
        msg.WriteUInt32(ID).WriteByte(Kind).WriteByte(By28).WriteUInt16(Place.Region.Value)
           .WriteInt32((int)Place.Position.X).WriteInt32((int)Place.Position.Y).WriteInt32((int)Place.Position.Z);
        if ((Kind & 2) != 0)
            msg.WriteUInt32(ObjectID);
    }

    /// <summary>sub_57A860: the same into a stream.</summary>
    public void Write(ByteStream stream)
    {
        stream.WriteDword(ID).WriteByte(Kind).WriteByte(By28).WriteWord(Place.Region.Value)
              .WriteDword(unchecked((uint)(int)Place.Position.X)).WriteDword(unchecked((uint)(int)Place.Position.Y))
              .WriteDword(unchecked((uint)(int)Place.Position.Z));
        if ((Kind & 2) != 0)
            stream.WriteDword(ObjectID);
    }
}

/// <summary>
/// CGObjPC_SpotManager (GObjPC_SpotManager.cpp; CGObjPC +0x1DE8): the spots of a player, places or
/// objects a quest marks for the client (0x30D6 adds one, 0x30D7 removes one). CGObjPC slots 133 .. 136.
/// </summary>
/// <param name="owner">+10 m_pOwner: the player the notices go to.</param>
public sealed class PlayerSpots(PlayerCharacter owner)
{
    /// <summary>0x30D6: a new spot.</summary>
    public const ushort MsgSpotAdded = 0x30D6;
    /// <summary>0x30D7: a removed spot {DWORD ID}.</summary>
    public const ushort MsgSpotRemoved = 0x30D7;

    private readonly List<PlayerSpot> _spots = [];
    private uint _nextID;

    /// <summary>+04 m_listSpot: the spots, in the order they were registered.</summary>
    public IReadOnlyList<PlayerSpot> Spots => _spots;

    /// <summary>
    /// sub_5797E0 (CGObjPC slots 133 / 134): with <paramref name="bReplace"/> the spots of the quest
    /// go first; the new spot (kind, +28, object ID, place) is announced (0x30D6). The spot's ID.
    /// </summary>
    public uint RegisterSpot(uint dwQuestID, byte byKind, uint dwArg3, uint dwObjID, bool bReplace, NavPlace place)
    {
        if (bReplace)
            UnregisterSpotByQuest(dwQuestID);
        // The original's ID is the spot's address: never 0.
        if (++_nextID == 0)
            _nextID = 1;
        PlayerSpot spot = new()
        {
            ID = _nextID,
            Kind = byKind,
            Place = place,
            ObjectID = dwObjID,
            QuestID = dwQuestID,
            By28 = unchecked((byte)dwArg3),
        };
        _spots.Add(spot);
        if (owner.AllocClientMsg(MsgSpotAdded) is { } msg)
        {
            spot.Write(msg);
            owner.SendClientMsg(msg);
        }
        return spot.ID;
    }

    /// <summary>sub_5798B0 (CGObjPC slot 135): the spot of the ID removed (0x30D7). False without such a spot.</summary>
    public bool UnregisterSpot(uint dwSpotID)
    {
        for (int i = 0; i < _spots.Count; ++i)
        {
            if (_spots[i].ID != dwSpotID)
                continue;
            SendRemoved(_spots[i]);
            _spots.RemoveAt(i);
            return true;
        }
        return false;
    }

    /// <summary>sub_579950 (CGObjPC slot 136): every spot of the quest removed (0x30D7 each). True.</summary>
    public bool UnregisterSpotByQuest(uint dwQuestID)
    {
        for (int i = 0; i < _spots.Count;)
        {
            if (_spots[i].QuestID != dwQuestID)
            {
                ++i;
                continue;
            }
            SendRemoved(_spots[i]);
            _spots.RemoveAt(i);
        }
        return true;
    }

    /// <summary>sub_579A60 (CGObjPC::vf294): the count (a BYTE) and every spot.</summary>
    public void Write(ByteStream stream)
    {
        stream.WriteByte(unchecked((byte)_spots.Count));
        foreach (PlayerSpot spot in _spots)
            spot.Write(stream);
    }

    /// <summary>sub_579AC0 (CGObjPC::vf214): every spot given back (no notice).</summary>
    public void Clear() => _spots.Clear();

    private void SendRemoved(PlayerSpot spot)
    {
        if (owner.AllocClientMsg(MsgSpotRemoved) is not { } msg)
            return;
        msg.WriteUInt32(spot.ID);
        owner.SendClientMsg(msg);
    }
}
