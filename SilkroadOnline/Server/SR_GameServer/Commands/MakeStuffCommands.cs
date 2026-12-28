using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Items.Alchemy;
using JmxVsro.GameServer.Items.Enchant;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Commands;

/// <summary>
/// The make-stuff requests of a player: 0x7155 the material resolution and the compound
/// (MakeStuff.cpp:774 OnMakeStuffReq), 0x7157 the equipment resolution
/// (MakeStuff_ResolveEquip.cpp OnResolveEquipReq). The further steps of a material resolution
/// run on the one-second tick (<see cref="ContinueMakeStuff"/>).
/// </summary>
public static class MakeStuffCommands
{
    /// <summary>MSG_MAKESTUFF_REQ.</summary>
    public const ushort MsgMakeStuffReq = 0x7155;
    /// <summary>MSG_RESOLVE_EQUIP_REQ.</summary>
    public const ushort MsgResolveEquipReq = 0x7157;

    /// <summary>Registers 0x7155 and 0x7157 in the player table.</summary>
    public static void Register(PlayerCommandTable table)
    {
        table.RegisterPlayer(MsgMakeStuffReq, OnMakeStuffReq);
        table.RegisterPlayer(MsgResolveEquipReq, OnResolveEquipCheckedReq);
    }

    /// <summary>CreateMakeStuff (sub_50A1B0 / sub_50A460): the object of kind 1 / 2; null for another kind.</summary>
    public static MakeStuff? CreateMakeStuff(Game game, PlayerCharacter player, byte byKind) => byKind switch
    {
        MakeStuffKind.ResolveMaterial => new MakeStuffResolveMaterial(game, player),
        MakeStuffKind.Compound => new MakeStuffCompound(game, player),
        _ => null,
    };

    /// <summary>
    /// CGObjPC::OnMakeStuffReq (0x50A100): {2, kind, ..} starts a job unless one is active (then
    /// the rest stays unread); any other first byte cancels: the block is reset, state 15 goes to
    /// 0 and {1, 1} is answered (0xB155).
    /// </summary>
    public static void OnMakeStuffReq(Game game, PlayerCharacter player, Msg msg)
    {
        if (msg.ReadByte() == 2)
        {
            if (player.MakeStuff.Active != 1)
            {
                byte byKind = msg.ReadByte();
                StartMakeStuff(game, player, byKind, msg);
            }
            return;
        }
        player.MakeStuff.Reset();
        player.SetMakeStuffState(0);
        if (player.AllocClientMsg(MakeStuff.MsgMakeStuffAck) is { } ack)
        {
            ack.WriteByte(1).WriteByte(1);
            player.SendClientMsg(ack);
        }
    }

    /// <summary>
    /// CGObjPC::StartMakeStuff (MakeStuff.cpp:796): kind 1 or 2 (another kind asserts and the rest
    /// is skipped); {count, slots}. Kind 1 has one step per item (state 15 value 1 for more than
    /// one), kind 2 one. A count of 0 gives 0x5810; kind 1 first collects its rondos; each slot
    /// must be a bag slot (0x5811) with an item (3) that the object takes (0x5806, or the error of
    /// AddItem); the first step runs at once. On success the block holds the job (kind, active,
    /// the steps; a single step resets it at once); on failure the block is reset, state 15 goes to
    /// 0 and 0xB155 {2, error} is answered.
    /// </summary>
    public static void StartMakeStuff(Game game, PlayerCharacter player, byte byKind, Msg msg)
    {
        MakeStuff? makeStuff = null;
        if (byKind is MakeStuffKind.ResolveMaterial or MakeStuffKind.Compound)
            makeStuff = CreateMakeStuff(game, player, byKind);
        else
            Diagnostics.AssertFail("CGObjPC::StartMakeStuff: kind " + byKind);
        if (makeStuff == null)
        {
            msg.SkipRemaining();
            return;
        }
        byte byCount = msg.ReadByte();
        uint dwSteps = byCount;
        ushort wResult;
        if (byKind == MakeStuffKind.Compound)
            dwSteps = 1;
        else if (byCount > 1)
            player.SetMakeStuffState(1);
        if (byCount == 0)
        {
            wResult = MakeStuffError.NoCount;
            goto Fail;
        }
        if (byKind == MakeStuffKind.ResolveMaterial)
        {
            wResult = makeStuff.Prepare();
            if (wResult != 1)
                goto Fail;
        }
        for (int i = 0; i < byCount; ++i)
        {
            byte bySlot = msg.ReadByte();
            if ((byte)(bySlot - PlayerCharacter.FirstBagSlot) > 0x62)
            {
                wResult = MakeStuffError.InvalidSlot;
                goto Fail;
            }
            InventoryItem? item = player.Inventory[bySlot];
            if (item == null)
            {
                wResult = 3;
                goto Fail;
            }
            if (makeStuff.CheckItem(item, i, bySlot) == 2)
            {
                wResult = MakeStuffError.Item;
                goto Fail;
            }
            wResult = makeStuff.AddItem(item, bySlot);
            if (wResult != 1)
                goto Fail;
        }
        wResult = makeStuff.Execute();
        if (wResult != 1)
            goto Fail;
        MakeStuffState state = player.MakeStuff;
        state.Kind = byKind;
        state.Active = 1;
        state.Ticks = 0;
        state.StepsDone = 1;
        state.Steps = dwSteps;
        if (dwSteps == 1)
            state.Reset();
        else
            player.MakeStuffGame = game;
        return;

    Fail:
        player.MakeStuff.Reset();
        player.SetMakeStuffState(0);
        player.SendError(MakeStuff.MsgMakeStuffAck, wResult);
    }

    /// <summary>
    /// CGObjPC::ContinueMakeStuff (sub_50A460, MakeStuff.cpp:872): the next step of the job of
    /// kind 1 / 2 (another kind asserts: 2); when the last step is done the block is reset and
    /// state 15 goes to 0 (the tick counter starts again otherwise). A failure resets the block,
    /// sets state 0 and answers 0x3156 {2, error} (not the 0xB155 of the request).
    /// </summary>
    public static void ContinueMakeStuff(Game? game, PlayerCharacter player)
    {
        MakeStuffState state = player.MakeStuff;
        MakeStuff? makeStuff = null;
        ushort wResult;
        if (state.Kind is MakeStuffKind.ResolveMaterial or MakeStuffKind.Compound)
            makeStuff = game != null ? CreateMakeStuff(game, player, state.Kind) : null;
        else
            Diagnostics.AssertFail("CGObjPC::ContinueMakeStuff: kind " + state.Kind);
        if (makeStuff == null)
        {
            wResult = 2;
            goto Fail;
        }
        wResult = makeStuff.Execute();
        if (wResult != 1)
            goto Fail;
        bool bDone = ++state.StepsDone == state.Steps;
        state.Ticks = 0;
        if (bDone)
        {
            state.Reset();
            player.SetMakeStuffState(0);
        }
        return;

    Fail:
        state.Reset();
        player.SetMakeStuffState(0);
        player.SendError(MakeStuffSteps.MsgMakeStuffAbort, wResult);
    }

    /// <summary>
    /// CGObjPC::OnResolveEquipCheckedReq (sub_50C140): the equipment resolution runs unless a
    /// make-stuff job is active (then the request stays unread).
    /// </summary>
    public static void OnResolveEquipCheckedReq(Game game, PlayerCharacter player, Msg msg)
    {
        if (player.MakeStuff.Active != 1)
            OnResolveEquipReq(game, player, msg);
    }

    /// <summary>
    /// CGObjPC::OnResolveEquipReq (MakeStuff_ResolveEquip.cpp): {count, slots}: a count of 0 gives
    /// 0x5810; the rondos of ITEM_ETC_ARCHEMY_RONDO_02 are collected (the result is not looked at);
    /// each slot must be 13 .. 0x6F (0x5811) with an item (3) that passes the check (2 answers
    /// 0x5806) and is taken (<see cref="MakeStuffResolveEquip.AddItem"/>); then the resolution runs.
    /// On success the block is reset and 0xB157 {1} answered; otherwise 0xB157 {2, error}.
    /// </summary>
    public static void OnResolveEquipReq(Game game, PlayerCharacter player, Msg msg)
    {
        MakeStuffResolveEquip makeStuff = new(game, player);
        ushort wResult;
        byte byCount = msg.ReadByte();
        if (byCount == 0)
        {
            wResult = MakeStuffError.NoCount;
            goto Fail;
        }
        makeStuff.Prepare();
        for (int i = 0; i < byCount; ++i)
        {
            byte bySlot = msg.ReadByte();
            if (bySlot < PlayerCharacter.FirstBagSlot || bySlot >= 0x70)
            {
                wResult = MakeStuffError.InvalidSlot;
                goto Fail;
            }
            InventoryItem? item = player.Inventory[bySlot];
            if (item == null)
            {
                wResult = 3;
                goto Fail;
            }
            ushort wCheck = makeStuff.CheckItem(item, i, bySlot);
            if (wCheck != 1)
            {
                wResult = wCheck == 2 ? MakeStuffError.Item : wCheck;
                goto Fail;
            }
            wResult = makeStuff.AddItem(item, bySlot);
            if (wResult != 1)
                goto Fail;
        }
        wResult = makeStuff.Execute();
        if (wResult != 1)
            goto Fail;
        player.MakeStuff.Reset();
        if (player.AllocClientMsg(MakeStuffResolveEquip.MsgResolveEquipAck) is { } ack)
        {
            ack.WriteByte(1);
            player.SendClientMsg(ack);
        }
        return;

    Fail:
        player.SendError(MakeStuffResolveEquip.MsgResolveEquipAck, wResult);
    }
}
