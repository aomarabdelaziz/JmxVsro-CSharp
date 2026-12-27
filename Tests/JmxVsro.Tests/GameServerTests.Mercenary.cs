using JmxVsro.BSLib.DB;
using JmxVsro.GameServer;
using JmxVsro.GameServer.Commands;
using JmxVsro.GameServer.Logging;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Cos;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;
using JmxVsro.ServerFramework;

namespace JmxVsro.Tests;

// Phase 6: the mercenaries and the summoned COS (CGObjCOS_Mercenary / Captured / Follower / Assaulter).
internal static partial class GameServerTests
{
    private const int MercRef = 9270, CapturedRef = 9271, FollowerRef = 9272, AssaulterRef = 9273;

    public static void Mercenary()
    {
        if (!HasLocalMapData())
        {
            Console.Write("(skipped: no local data) ");
            return;
        }
        using DiagScope diag = new();
        var (game, services, _, _, _) = TradeGame(() => 1000);
        DateTime now = new(2026, 5, 1, 12, 0, 0);
        game.LocalNow = () => now;
        List<OverlapJobLocal> posted = [];
        game.TimedJobPoster = job => { posted.Add(job); return true; };
        List<LogWriteJob> logs = [];
        services.Log.Poster = job => { logs.Add(job); return true; };
        ReferenceData refData = services.RefData;
        EnsureLevelRows(refData);
        RefObjChar MakeRef(int nID, string code, byte byTypeID4)
        {
            RefObjChar refChar = new()
            {
                ID = nID, CodeName128 = code, TypeID = RefTypeID.Pack(0, 1, 1, 2, 3, byTypeID4), Lvl = 1, MaxHP = 1000,
                Speed1 = 20, Speed2 = 60,
            };
            refData.AddRefObj(refChar);
            return refChar;
        }
        RefObjChar mercRef = MakeRef(MercRef, "COS_MERC_TEST", 5);
        RefObjChar capturedRef = MakeRef(CapturedRef, "COS_CAPTURED_TEST", 6);
        RefObjChar followerRef = MakeRef(FollowerRef, "COS_FOLLOWER_TEST", 7);
        RefObjChar assaulterRef = MakeRef(AssaulterRef, "COS_ASSAULTER_TEST", 8);
        TradePlayer a = TradeEnter(game, services, 900, "Alice", 1000f, 0);
        TradePlayer b = TradeEnter(game, services, 901, "Bob", 1010f, 0);

        CosObject? Spawn(RefObjChar refChar, PlayerCharacter owner) =>
            game.SpawnObject(1, 1, refChar, null, new RefTactics { TacticsID = (uint)(9370 + refChar.ID % 10), Dw04 = (uint)refChar.ID }, owner.Place, 0f, 0, owner) as CosObject;

        // CGObjFactory: the class of the TypeID4.
        CosObject? merc0 = Spawn(mercRef, a.Pc);
        Check(merc0 is MercenaryObject { Owner: not null } && merc0.Owner == a.Pc && merc0.IsMercenary, "1-2-3-5: a mercenary of Alice: " + string.Join(" | ", diag.Asserts));
        Check(Spawn(capturedRef, a.Pc) is CapturedCosObject, "1-2-3-6: a captured monster");
        Check(Spawn(followerRef, a.Pc) is FollowerCosObject, "1-2-3-7: a follower");
        Check(Spawn(assaulterRef, a.Pc) is AssaulterCosObject, "1-2-3-8: an assaulter");
        MercenaryObject merc = (MercenaryObject)merc0!;

        // The guild bonus: Alice has no guild, no bonus; a removal without bits clears the key.
        Check(merc.Params.Find(0x84)?.GetBaseModifier(merc.BonusKey) is null or 0f, "no guild: no bonus");
        merc.Params.Set(0x84, JmxVsro.GameServer.Objects.Params.ParamCategory.Base, merc.BonusKey, 35f);
        merc.ApplyOwnerGuildBonus(false);
        Check(merc.Params.GetBaseModifier(0x84, merc.BonusKey) == 35f, "without bits and without the removal: kept");
        merc.ApplyOwnerGuildBonus(true);
        Check(merc.Params.GetBaseModifier(0x84, merc.BonusKey) == 0f, "without bits: removed");

        // The stream (mode 0): the NPC's, then "Unknown" (no guild), job state, PK state, RefObjID, owner game ID.
        JmxVsro.ServerCommon.Util.ByteStream stream = new(0x1000);
        merc.WriteData(stream, 0);
        uint dwPlayerRef = a.Pc.Ref is { } refObj ? unchecked((uint)refObj.ID) : 0;
        byte[] tail = [7, 0, .. "Unknown"u8, a.Pc.JobState, a.Pc.PKState, .. BitConverter.GetBytes(dwPlayerRef), .. BitConverter.GetBytes(a.Pc.GameID)];
        Check(stream.Data.EndsWith(tail), "mercenary stream tail: " + Convert.ToHexString(stream.Data));
        JmxVsro.ServerCommon.Util.ByteStream mode1 = new(0x1000);
        merc.WriteData(mode1, 1);
        JmxVsro.ServerCommon.Util.ByteStream cos1 = new(0x1000);
        cos1.WriteDword(merc.GameID);
        merc.Record.Write(cos1, 1);
        merc.Inventory.Write(cos1, 1);
        Check(mode1.Data.SequenceEqual(cos1.Data), "mode 1: game ID, record, inventory (no owner ID)");

        // The enemies: not the owner, but Bob.
        Check(!merc.IsEnemyDefault(a.Pc, 1) && merc.IsEnemyDefault(b.Pc, 1), "the owner is no enemy, another player is");

        // The 30 s schedule: the rent end not reached keeps the owner.
        a.Pc.CosMgr.AddCos(game, new CosEntry(merc, null));
        Check(a.Pc.CosMgr.HasMercenary, "Alice has a mercenary");
        merc.Record.RentEndTime = DBTimestamp.FromDateTime(now.AddSeconds(1));
        merc.OnTick30s(game);
        Check(merc.Owner == a.Pc && posted.Count == 0, "rent running: kept");
        merc.Update(29f, game);
        Check(merc.Owner == a.Pc, "29 s: no tick yet");
        merc.Record.RentEndTime = DBTimestamp.FromDateTime(now);
        logs.Clear();
        merc.Update(1f, game);
        Check(merc.Owner == null && !a.Pc.CosMgr.HasMercenary, "30 s, rent end reached: released, no owner");
        Check(posted.Count == 1 && posted[0] is CosJob { Kind: CosJobKind.Delete }, "the release posts the delete job (kind 1)");
        Check(logs.Any(j => j.Entry?.MakeQuery().Contains("_ADDLOGCHAR (900,83,1,0,", StringComparison.Ordinal) == true),
              "log 0x53 {1, 0}: " + string.Join(" | ", logs.Select(j => j.Entry?.MakeQuery())));
        posted.Clear();

        // The death: log 0x53 {2, 0}, dead, released (kept), 0x30C9 {game ID, 1} to the owner.
        MercenaryObject merc2 = (MercenaryObject)Spawn(mercRef, a.Pc)!;
        a.Pc.CosMgr.AddCos(game, new CosEntry(merc2, null));
        TradeClient(a);
        logs.Clear();
        merc2.DieDefault(game);
        Check(merc2.LifeState == 2 && merc2.Owner == null && !a.Pc.CosMgr.HasMercenary, "dead mercenary: released");
        byte[] removed = Only(TradeClient(a), CosObject.MsgCosNotice, "removed notice");
        Check(removed.SequenceEqual([.. BitConverter.GetBytes(merc2.GameID), (byte)1]), "0x30C9 {game ID, 1}");
        Check(logs.Any(j => j.Entry?.MakeQuery().Contains("_ADDLOGCHAR (900,83,2,0,", StringComparison.Ordinal) == true), "log 0x53 {2, 0}");
        posted.Clear();

        // 0x725A: the living mercenaries are released, log 0x53 {3}; no answer for 1.
        MercenaryObject merc3 = (MercenaryObject)Spawn(mercRef, a.Pc)!;
        a.Pc.CosMgr.AddCos(game, new CosEntry(merc3, null));
        logs.Clear();
        TradeSend(game, a, TimedJobCommands.ReleaseMercenariesReq);
        Check(!a.Pc.CosMgr.HasMercenary && TradeClient(a).All(m => m.Opcode != TimedJobCommands.ReleaseMercenariesAck), "0x725A: released, no refusal");
        Check(logs.Any(j => j.Entry?.MakeQuery().Contains("_ADDLOGCHAR (900,83,3,0,", StringComparison.Ordinal) == true), "log 0x53 {3}");
        posted.Clear();

        // The captured / follower / assaulter rules.
        CapturedCosObject captured = new(new InstanceCOS { RefCharID = CapturedRef });
        FollowerCosObject follower = new(new InstanceCOS { RefCharID = FollowerRef });
        Check(captured.IsEnemyDefault(a.Pc, 1) && follower.IsEnemyDefault(a.Pc, 1), "captured / follower: always enemies");
        Check(captured.CheckAttackableDefault(a.Pc, 0, out ushort wErr1) && wErr1 == 0, "captured: attackable");
        Check(!follower.CheckAttackableDefault(a.Pc, 0, out ushort wErr2) && wErr2 == 0, "follower: not attackable");
        captured.DieDefault(game);
        Check(diag.Asserts.Contains("CGObjCOS_Captured::DieDefault: no owner"), "a captured monster without owner asserts");
        AssaulterCosObject assaulter = (AssaulterCosObject)Spawn(assaulterRef, a.Pc)!;
        Check(!assaulter.IsEnemyDefault(a.Pc, 1) && assaulter.IsEnemyDefault(b.Pc, 1), "assaulter: not the owner");
        FollowerCosObject follower2 = (FollowerCosObject)Spawn(followerRef, a.Pc)!;
        follower2.DieDefault(game);
        Check(follower2.LifeState == 2 && diag.Logs.Contains("Not ported yet: the owner's event 0x19 of a dead follower / assaulter (RaiseEvent2)"),
              "follower death: noted event, the character's death");

        // CosManager.ApplyMercenaryGuildBonus: the living mercenaries (none left here) take the bonus again.
        a.Pc.CosMgr.ApplyMercenaryGuildBonus();
    }
}
