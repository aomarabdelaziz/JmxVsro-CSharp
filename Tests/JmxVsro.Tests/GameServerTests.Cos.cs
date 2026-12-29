using JmxVsro.GameServer;
using JmxVsro.GameServer.Commands;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Cos;
using JmxVsro.ServerCommon.Reference;
using JmxVsro.ServerFramework;

namespace JmxVsro.Tests;

// Phase 6 core: the COS of a player (CGObjPC_COSManager, AQ_COSManipulator, the COS requests).
internal static partial class GameServerTests
{
    public static void CosCore()
    {
        if (!HasLocalMapData())
        {
            Console.Write("(skipped: no local data) ");
            return;
        }
        using DiagScope diag = new();
        var (game, services, db) = MessengerGame(() => 1000);
        List<OverlapJobLocal> posted = [];
        game.TimedJobPoster = job => { posted.Add(job); return true; };
        TradePlayer a = TradeEnter(game, services, 900, "Alice", 1000f, 0);
        static byte[] Error(ushort w) => [2, (byte)w, (byte)(w >> 8)];
        byte[] Req(uint dwID, params byte[] rest) => [.. BitConverter.GetBytes(dwID), .. rest];

        // The requests without a COS: their errors.
        TradeSend(game, a, CosCommands.Opcodes.MountReq, [1, .. BitConverter.GetBytes(0u)]);
        byte[] mount = Only(TradeClient(a), CosCommands.Opcodes.MountAck, "mount without an ID");
        Check(mount.SequenceEqual(Error(3)), "mount: 3 without an ID: " + Convert.ToHexString(mount) + " motion " + a.Pc.MotionState);
        TradeSend(game, a, CosCommands.Opcodes.MountReq, [0, .. BitConverter.GetBytes(0u)]);
        Check(Only(TradeClient(a), CosCommands.Opcodes.MountAck, "dismount").SequenceEqual(Error(5)), "dismount: 5 when not riding");
        TradeSend(game, a, CosCommands.Opcodes.StoreReq, Req(77));
        Check(Only(TradeClient(a), CosCommands.Opcodes.StoreAck, "store").SequenceEqual(Error(3)), "store: 3 without the COS");
        TradeSend(game, a, CosCommands.Opcodes.ReleaseReq, Req(77));
        Check(Only(TradeClient(a), CosCommands.Opcodes.ReleaseAck, "release").SequenceEqual(Error(5)), "release: 5 without the COS");
        TradeSend(game, a, CosCommands.Opcodes.PetOptionReq, Req(77, 1, 0, 0, 0, 0));
        Check(Only(TradeClient(a), CosCommands.Opcodes.PetOptionAck, "pet option").SequenceEqual(Error(3)), "pet option: 3 without the COS");
        byte[] longName = [13, 0, .. "ABCDEFGHIJKLM"u8];
        TradeSend(game, a, CosCommands.Opcodes.RenameReq, Req(77, longName));
        Check(Only(TradeClient(a), CosCommands.Opcodes.RenameAck, "rename").SequenceEqual(Error(5)), "rename: 5 for 13 characters");
        byte[] name = [4, 0, .. "Pony"u8];
        TradeSend(game, a, CosCommands.Opcodes.RenameReq, Req(77, name));
        Check(Only(TradeClient(a), CosCommands.Opcodes.RenameAck, "rename unknown").SequenceEqual(Error(3)), "rename: 3 without the COS");
        TradeSend(game, a, CosCommands.Opcodes.CommandReq, Req(77, 1, 2, 3));
        Check(TradeClient(a).Count == 0, "a command for no COS is skipped");

        // The summon checks of the manager.
        RefObjChar horse = new() { ID = 7001, CodeName128 = "COS_C_HORSE1", TypeID = RefTypeID.Pack(0, 1, 1, 2, 3, 1), Lvl = 1, MaxHP = 500, MaxMP = 0 };
        RefObjChar cart = new() { ID = 7002, CodeName128 = "COS_T_DONKEY", TypeID = RefTypeID.Pack(0, 1, 1, 2, 3, 2), Lvl = 1, MaxHP = 800, InventorySize = 20 };
        RefObjChar pet = new() { ID = 7003, CodeName128 = "COS_P_WOLF", TypeID = RefTypeID.Pack(0, 1, 1, 2, 3, 3), Lvl = 1 };
        Check(a.Pc.CanSummonCos(game, horse) == 1, "a vehicle may be summoned");
        Check(a.Pc.CanSummonCos(game, cart) == 0x1849, "a cart needs a trade job (0x1849)");
        Check(a.Pc.Level >= 5 || a.Pc.CanSummonCos(game, pet) == 0x186C, "a pet needs level 5 (0x186C)");

        // The COS jobs: the statements and the new IDs.
        CosJob add = new(game);
        Check(add.InitAddNew(a.Pc, horse, null), "add-new init");
        Check(add.Query.StartsWith("{?=CALL _AddNewCOS (900,7001,1,500,0,10000,1,3,0,0,0,'", StringComparison.Ordinal), "add-new statement: " + add.Query);
        db.StorageResult = _ => (0, 42);
        Check(add.Execute() && add.NewCosIDs.SequenceEqual([42u]), "add-new: the new ID");
        CosJob del = new(game);
        Check(del.InitDelete(a.Pc, null, 55) && del.Query == "{?=CALL _DeleteCharCOS (900,55,0)}", "delete statement: " + del.Query);
        db.StorageResult = _ => (0, 0);
        Check(!add.Execute(), "add-new fails for a return value of 0");

        // A failed COS job disconnects the player.
        a.Pc.OnCosJobResult(game, del, false);
        Check(diag.Logs.Contains("AQ Failed! Log out!! [AQType: 5]"), "failed job logged");
        Check(posted.Count == 0, "nothing posted by the checks");
    }
}
