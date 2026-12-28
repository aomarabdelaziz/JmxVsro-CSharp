using JmxVsro.GameServer.Objects.Params;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Objects;

// The look of another object an 'msch' buff gives a player (GObjPC.cpp: CGObjPC::TransformToObject
// sub_4F0040, TransformToRef sub_4F00F0, EndTransform sub_4F0210, SendTransform, vf333 0x4F0320).
public sealed partial class PlayerCharacter
{
    /// <summary>0x3207: the game ID and, while it is set, the look of the player.</summary>
    public const ushort MsgTransform = 0x3207;
    /// <summary>0x3208: the player's look ends.</summary>
    public const ushort MsgTransformEnd = 0x3208;

    /// <summary>+m_Transform (+0x21A0): the look the player has taken.</summary>
    public PcTransform Transform { get; } = new();

    /// <summary>
    /// CGObjPC::TransformToObject (sub_4F0040): the player takes the look of a player or a monster
    /// (its slot 333). False while the player has a look, or for any other object.
    /// </summary>
    public bool TransformToObject(CharacterObject? obj)
    {
        if (Transform.RefObj != null || obj == null)
            return false;
        if (!obj.IsPlayer && !obj.IsMonster)
            return false;
        obj.WriteTransformLook(Transform);
        SendTransform();
        return true;
    }

    /// <summary>
    /// CGObjPC::TransformToRef (sub_4F00F0): the player takes the look of a character reference
    /// (TypeID 1-1 with bit 1). Its walk / run speeds (Speed1 / Speed2) are fixed, and the
    /// parameters 23 / 24 get the percent modifier 0 (key 0).
    /// </summary>
    public void TransformToRef(RefObjCommon? refObj)
    {
        if (refObj == null)
            return;
        ushort wTypeID = refObj.TypeID;
        if ((wTypeID & 2) == 0 || (wTypeID & 0x1C) != 4)
            return;
        Transform.Clear();
        Transform.RefObj = refObj;
        Transform.FixedSpeed = 1;
        Transform.WalkSpeed = refObj.Speed1;
        Transform.RunSpeed = refObj.Speed2;
        Params.Set(ParamID.WalkSpeed, ParamCategory.Percent, 0, 0f);
        Params.Set(ParamID.RunSpeed, ParamCategory.Percent, 0, 0f);
        UpdateSpeed();
        SendTransform();
    }

    /// <summary>
    /// CGObjPC::EndTransform (sub_4F0210): the look ends. A monster look (1-1-2-1 with bit 1)
    /// gives the parameters 23 / 24 their percent modifier 100 back. Then the speeds are updated
    /// and 0x3208 goes to the region.
    /// </summary>
    /// <remarks>
    /// As in the original, only a monster look restores the modifiers: a player reference
    /// (1-1-1) taken by <see cref="TransformToRef"/> keeps their 0.
    /// </remarks>
    public void EndTransform()
    {
        if (Transform.RefObj is not { } refObj)
            return;
        ushort wTypeID = refObj.TypeID;
        if ((wTypeID & 2) != 0 && (wTypeID & 0x1C) == 4 && (wTypeID & 0x60) == 0x40 && (wTypeID & 0x780) == 0x80)
        {
            Params.Set(ParamID.WalkSpeed, ParamCategory.Percent, 0, 100f);
            Params.Set(ParamID.RunSpeed, ParamCategory.Percent, 0, 100f);
        }
        Transform.Clear();
        UpdateSpeed();
        SendToBlock(new Msg(MsgTransformEnd));
    }

    /// <summary>CGObjPC::SendTransform: 0x3207 {game ID, the look while it is set} to the region.</summary>
    public void SendTransform()
    {
        Msg msg = new(MsgTransform);
        msg.WriteUInt32(GameID);
        if (Transform.RefObj != null)
            Transform.Write(msg);
        SendToBlock(msg);
    }

    /// <summary>
    /// CGObjPC::vf333 (0x4F0320): the look of this player for another one: its reference object,
    /// kind 2, its scale and the RefObjIDs of its inventory slots 0 .. 8.
    /// </summary>
    internal override void WriteTransformLook(PcTransform look)
    {
        look.Clear();
        look.RefObj = Ref;
        look.FixedSpeed = 2;
        look.Scale = Record.Scale;
        for (int i = 0; i < PcTransform.ItemCount; ++i)
            look.Items[i] = Inventory[i] is { } item ? unchecked((uint)item.Record.RefItemID) : 0;
    }

    /// <summary>The fixed speeds of a reference look (bFixedSpeed 1, CGObjChar::UpdateSpeed).</summary>
    protected override bool TryGetFixedSpeeds(out float fWalk, out float fRun)
    {
        if (Transform.FixedSpeed == 1)
        {
            fWalk = Transform.WalkSpeed;
            fRun = Transform.RunSpeed;
            return true;
        }
        fWalk = fRun = 0f;
        return false;
    }
}
