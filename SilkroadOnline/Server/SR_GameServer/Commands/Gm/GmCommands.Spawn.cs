using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Commands.Gm;

// The monster and item commands of OnGMCommandReq: 6 SummonMonster / 12 ForceKillMob
// (sub_520A40), 7 DropItem, 20 KillMob, 38 DropRentItem (GMDropItem).
public static partial class GmCommands
{
    /// <summary>The most monsters commands 6 / 12 spawn.</summary>
    public const byte SummonMaxCount = 0xFA;

    /// <summary>The highest plus value an equipment of commands 7 / 38 takes from the count.</summary>
    public const byte DropMaxPlus = 0x0C;

    /// <summary>The first of the unique AI tactics 2001 .. 2004 (PickUniqueAI).</summary>
    public const int UniqueTacticsBase = 2001;

    // The source lines the CLAMP logs of commands 7 / 38 name.
    private const int DropItemClampLine = 0x2A0, DropRentItemClampLine = 0x416;

    // EngineAngle::TwoPi.
    private const double TwoPi = 2.0 * Math.PI;

    // rand() (0 .. 0x7FFF).
    private static int Rand() => Random.Shared.Next(0x8000);

    /// <summary>
    /// sub_520A40, the commands 6 (SummonMonster) and 12 (ForceKillMob) {DWORD RefObjID, BYTE
    /// count (0: 1, at most 250), [BYTE flags, the low nibble]}: the monsters (TypeID 1-2-1) are
    /// spawned at the GM's place at random angles in the GM's world and layer (the unique AI of a
    /// 1-2-1-2 monster, the flags adjusted to its rarity; a unique's spawn goes to the shard
    /// manager); 12 kills each one at once with its whole HP. No RefObjID, no monster or a spawn
    /// that fails: {2, command}; else {1, command}.
    /// </summary>
    private static void OnSummonMonster(GmCommandContext ctx)
    {
        Game game = ctx.Game;
        PlayerCharacter pc = ctx.Player;
        Msg req = ctx.Request;
        bool bKill = ctx.Command == 12;
        uint dwRefObjID = req.ReadUInt32();
        byte byCount = req.ReadByte();
        if (byCount == 0)
            byCount = 1;
        else if (byCount >= SummonMaxCount)
            byCount = SummonMaxCount;
        byte byFlags = 0;
        if (req.UnreadSize != 0)
            byFlags = (byte)(req.ReadByte() & 0x0F);
        if (dwRefObjID == 0)
        {
            ctx.WriteResult(2, ctx.Command);
            return;
        }
        if (game.Services.RefData.FindRefObj(unchecked((int)dwRefObjID)) is not RefObjChar refChar || !RefTypeID.IsMonster(refChar.TypeID))
        {
            ctx.WriteResult(2, ctx.Command);
            return;
        }
        RefTactics? tactics = PickUniqueAI(game, refChar);
        AdjustSpawnFlags(ref byFlags, refChar);
        NpcObject? mob = null;
        for (int i = 0; i < byCount; ++i)
        {
            float fAngle = (float)(Rand() / 32767.0);
            fAngle = (float)(fAngle * TwoPi + 0.0);
            mob = game.SpawnMonster(pc.Place, pc.WorldID, pc.LayerID, refChar, null, tactics, fAngle, 0.0f, byFlags, out _, true);
            if (mob == null)
            {
                ctx.WriteResult(2, ctx.Command);
                return;
            }
            if (bKill)
                mob.TakeDamage(game, pc, mob.MaxHP, 0, CharacterObject.HitKindSkill);
        }
        string codeName = mob?.Ref?.CodeName128 ?? string.Empty;
        ctx.WriteResult(1, ctx.Command);
        ctx.Log = Fit($"{(bKill ? "ForceKillMob" : "SummonMonster")} : [{byCount} of {codeName}]");
    }

    /// <summary>
    /// sub_520D10 (PickUniqueAI): for a TypeID 1-2-1-2 monster one of the tactics 2001 .. 2004
    /// (2004 for an even random value, else a random one of the four), else none.
    /// </summary>
    private static RefTactics? PickUniqueAI(Game game, RefObjChar refChar)
    {
        if (!RefTypeID.Is(refChar.TypeID, 1, 1, 2, 1, 2))
            return null;
        int nRandom = Rand() % 2;
        int nIndex = nRandom == 0 ? 3 : Rand() % 4;
        return game.Services.RefData.Tactics.GetValueOrDefault(unchecked((uint)(nIndex + UniqueTacticsBase)));
    }

    /// <summary>
    /// sub_520D90 (AdjustSpawnFlags): the low nibble of the spawn flags takes the rarity of the
    /// reference for rarity 3 / 8, or when the flags ask for 2, 3, 5, 6 or 8 .. 15.
    /// </summary>
    private static void AdjustSpawnFlags(ref byte byFlags, RefObjCommon refObj)
    {
        byte byRarity = refObj.Rarity;
        if (byRarity == 3 || byRarity == 8)
        {
            byFlags &= 0x0F;
            byFlags ^= (byte)((byFlags ^ byRarity) & 0x0F);
        }
        else
        {
            int nLow = byFlags & 0x0F;
            if (nLow >= 2 && nLow != 7 && nLow != 4)
                byFlags ^= (byte)((byRarity ^ byFlags) & 0x0F);
        }
    }

    /// <summary>
    /// Command 7, DropItem {DWORD RefItemID, BYTE count}: an item reference (TypeID1 3) drops at the
    /// GM (<see cref="DropItem"/>); {1, 7} always; the log names a known reference object.
    /// </summary>
    private static void OnDropItem(GmCommandContext ctx)
    {
        uint dwRefItemID = ctx.Request.ReadUInt32();
        byte byCount = ctx.Request.ReadByte();
        RefObjCommon? refObj = ctx.Game.Services.RefData.FindRefObj(unchecked((int)dwRefItemID));
        if (refObj != null && RefTypeID.IsClass0C(refObj.TypeID))
            DropItem(ctx, refObj, byCount, null, false, DropItemClampLine);
        ctx.WriteResult(1, ctx.Command);
        if (refObj != null)
            ctx.Log = Fit($"DropItem: [{byCount} of {refObj.CodeName128}]");
    }

    /// <summary>
    /// Command 38, DropRentItem {rent code, BYTE count}: the item of the rent code (the rent rows
    /// of the reference data) drops with its rent info, one at a time for an equipment, the count
    /// clamped to the stack otherwise; no row, no item reference or a failed drop {2, 38}, else
    /// {1, 38}.
    /// </summary>
    private static void OnDropRentItem(GmCommandContext ctx)
    {
        string rentCode = ctx.Request.ReadString();
        byte byCount = ctx.Request.ReadByte();
        ReferenceData refData = ctx.Game.Services.RefData;
        if (refData.FindRentItem(rentCode) is not { } rent)
        {
            ctx.WriteResult(2, ctx.Command);
            return;
        }
        RefObjCommon? refObj = refData.FindRefObj(unchecked((int)rent.RefItemID));
        if (refObj == null || !RefTypeID.IsClass0C(refObj.TypeID))
        {
            ctx.WriteResult(2, ctx.Command);
            return;
        }
        if (DropItem(ctx, refObj, byCount, rent, true, DropRentItemClampLine) == 0)
        {
            ctx.WriteResult(2, ctx.Command);
            return;
        }
        ctx.WriteResult(1, ctx.Command);
        ctx.Log = Fit($"DropRentItem: [{refObj.CodeName128}] [RentCode:{rentCode}]");
    }

    /// <summary>
    /// GMDropItem: the item drop of the commands 7 and 38. An equipment takes the count (at most
    /// 12) as its plus value (and a count of 1 with <paramref name="bClampCount"/>); another item
    /// with a stack below 1 (the low byte of MaxStack) logs the CLAMP; with
    /// <paramref name="bClampCount"/> the count is 1 .. the stack. The drop at the GM
    /// (<see cref="CharacterObject.ForceDropItem"/>: no owner, the GM's name on a quest item).
    /// </summary>
    private static int DropItem(GmCommandContext ctx, RefObjCommon refObj, byte byCount, RefRentItem? rent, bool bClampCount, int nClampLine)
    {
        ushort wTypeID = refObj.TypeID;
        byte byQuantity = byCount;
        byte byPlus = 0;
        if (InstanceRecordUtil.IsItemTypeID(wTypeID, 1))
        {
            byPlus = byCount;
            if (byCount >= DropMaxPlus)
                byPlus = DropMaxPlus;
            if (bClampCount)
                byQuantity = 1;
        }
        else
        {
            byte byMaxStack = unchecked((byte)((refObj as RefObjItem)?.MaxStack ?? 0));
            if (byMaxStack < 1)
            {
                LogClamp(byMaxStack, nClampLine);
                if (bClampCount)
                    byQuantity = 1;
            }
            else if (bClampCount && byQuantity < 1)
            {
                byQuantity = 1;
                bClampCount = false;
            }
            if (bClampCount && byQuantity >= byMaxStack)
                byQuantity = byMaxStack;
        }
        return ctx.Player.ForceDropItem(ctx.Game, refObj.CodeName128, byQuantity, 0, byPlus, false, true, 0, rent);
    }

    /// <summary>
    /// Command 20, KillMob {DWORD game ID, BYTE}: a monster dies at once (BYTE set: life state 3)
    /// or takes its whole HP from the GM; {1, 20}. An unknown object or one that is not a monster
    /// ends the command at once (no answer, no skip, no log).
    /// </summary>
    private static void OnKillMob(GmCommandContext ctx)
    {
        uint dwGameID = ctx.Request.ReadUInt32();
        if (ctx.Game.FindObject(dwGameID) is not CharacterObject mob || !mob.IsMonster)
        {
            ctx.End = GmEnd.Abort;
            return;
        }
        ctx.WriteResult(1, ctx.Command);
        string codeName = mob.Ref?.CodeName128 ?? "Unknown";
        if (ctx.Request.ReadByte() != 0)
            mob.SetLifeState(3);
        else
            mob.TakeDamage(ctx.Game, ctx.Player, mob.MaxHP, 0, CharacterObject.HitKindSkill);
        ctx.Log = Fit($"KillMob: [{codeName}]");
    }
}
