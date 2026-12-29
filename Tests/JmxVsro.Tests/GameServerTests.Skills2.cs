using System.Text;
using JmxVsro.BSNet;
using JmxVsro.GameServer.Logging;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Relations;
using JmxVsro.GameServer.Skills;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.Tests;

// The skill leftovers of the link skills, the parasites and the skill objects: the copy of a
// damage return (sub_587430), the link recovery (CGCharSkillBlock::RecoverLinks), 0xB0BE
// (SendLinkData), the skill relations (CGObjRelationMgr::NewRelation / ReleaseRelation), the
// suspect user manager (CUserMsgDumpMgr::CountMsg / LogPacket) and an 'efr3' skill object with its
// link (CGCharSkillBlock::UseSkill, CGSkillObject::Update, sSkillActor::Finish).
internal static partial class GameServerTests
{
    private const int ObjectSkillID = 9241, ObjectBuffSkillID = 9242;

    public static void SkillLinkBlocks()
    {
        // The copy of a damage return keeps the values and copies the lists.
        SkillDamageReturn split = new() { TargetID = 2, SkillID = 77, SourceID = 9 };
        split.JIDs.Add(11);
        split.JIDs.Add(12);
        split.Add(30);
        SkillDamageReturn copy = split.Copy();
        Check(copy != split && copy.TargetID == 2 && copy.SkillID == 77 && copy.SourceID == 9 && copy.Damage == 30, "the copy's values");
        Check(copy.JIDs.SequenceEqual([11u, 12u]) && copy.Damages.SequenceEqual([30u]), "the copy's lists");
        copy.Add(5);
        Check(split.Damage == 30 && split.Damages.Count == 1, "the copy has its own lists");

        // RecoverLinks: the share as a float, the percentages truncated, each capped.
        SkillEngine.CalcLinkRecovery(50, 25, 100, 300, out uint dwHP, out uint dwMP);
        Check(dwHP == 100 && dwMP == 75, $"the capped HP and the MP share ({dwHP}, {dwMP})");
        SkillEngine.CalcLinkRecovery(50, 25, 100, 7, out dwHP, out dwMP);
        Check(dwHP == 3 && dwMP == 1, $"the truncated shares ({dwHP}, {dwMP})");
        SkillEngine.CalcLinkRecovery(50, 25, 75, 300, out dwHP, out dwMP);
        Check(dwHP == 75 && dwMP == 75, "a share equal to the cap is the cap");

        // 0xB0BE: skill ID, link action ID, partner, the name (WORD length + ANSI).
        SkillData skill = new(new RefSkill { ID = 4321 });
        SkillLink link = new() { LinkActionID = 0x1122, PartnerID = 0x3344, Name = "Abc" };
        Msg msg = new(SkillEngine.MsgLinkData);
        SkillEngine.WriteLinkData(msg, skill, link);
        Check(Payload(msg).SequenceEqual(Concat(Bytes(4321u, 0x1122u, 0x3344u, (ushort)3), "Abc"u8.ToArray())), "0xB0BE body");

        // The link lists of the block: list::remove takes every entry of the action.
        SkillBlock block = new();
        SkillActionIdPool ids = SkillActionIdPool.CreateInitialized();
        SkillAction a = new(new SkillTargetBlock(), new SkillActionData(skill, ids));
        SkillAction b = new(new SkillTargetBlock(), new SkillActionData(skill, ids));
        block.AddLink(a);
        block.AddLink(b);
        block.AddLink(a);
        block.RemoveLink(a);
        Check(block.Links.Count == 1 && block.Links[0] == b, "RemoveLink takes every entry");
        block.AddPartyLink(a);
        block.RemovePartyLink(a);
        Check(block.PartyLinks.Count == 0, "RemovePartyLink");
        block.ThreatLink = a;
        block.PartySplitBuff = a;
        block.AbnormalReturnBuff = a;
        block.ResetActionSlots();
        Check(block.ThreatLink == null && block.PartySplitBuff == null && block.AbnormalReturnBuff == null, "the link slots are reset");

        // The link and the parasite of a caster's parameter block go with its release; a target's stay.
        SkillActionData caster = new(skill, ids) { Link = link, Parasite = new SkillParasite() };
        caster.Release(ids);
        Check(caster.Link == null && caster.Parasite == null, "a caster's release drops the link and the parasite");
        SkillActionData target = new(skill, ids) { Holder = SkillHolder.Target, Link = link };
        target.Release(ids);
        Check(target.Link == link, "a target's release keeps the shared link");
    }

    public static void SuspectUserLog()
    {
        // CountMsg: 1 for the first, 1 up to the limit, 0 once past it (the log), then 2.
        SuspectUserManager mgr = new(string.Empty);
        Check(mgr.CountMsg(7) == 1, "the first message");
        bool bAllOne = true;
        for (int i = 2; i <= 500; ++i)
            bAllOne &= mgr.CountMsg(7) == 1;
        Check(bAllOne, "up to the limit");
        Check(mgr.CountMsg(7) == 0, "past the limit: the log");
        Check(mgr.CountMsg(7) == 2 && mgr.CountMsg(7) == 2, "logged");
        Check(mgr.CountMsg(8) == 1, "another user");

        // The line: the time, the JID, the opcode, the unread bytes and the hex of the whole message.
        Msg msg = new(0x7074);
        msg.WriteByte(1).WriteByte(2).WriteByte(0xAB);
        msg.ReadPos = Msg.HeaderSize + 1;
        DateTime time = new(2026, 1, 2, 3, 4, 5);
        string line = SuspectUserManager.FormatPacketLine(time, 7, msg);
        Check(line == "2026-01-02 03:04:05\t7 User\tMsg : 7074\tRemain : 2\tHex : 03 00 74 70 00 00 01 02 AB ", "the packet line: " + line);
        Check(SuspectUserManager.FormatFileName(time) == "MsgAbuserDump_2026_01_02.txt", "the file name");

        // "\r\n" before every 0x50th byte.
        Msg big = new(0x7074);
        for (int i = 0; i < 0x60; ++i)
            big.WriteByte((byte)i);
        string bigLine = SuspectUserManager.FormatPacketLine(time, 7, big);
        string hex = bigLine[(bigLine.IndexOf("Hex : ", StringComparison.Ordinal) + 6)..];
        Check(hex.Split("\r\n").Length == 2 && hex.Split("\r\n")[0].Length == 0x50 * 3, "a line break before byte 0x50");

        // LogPacket appends the line to the file of the day.
        string dir = Path.Combine(Path.GetTempPath(), "JmxVsroTests_Suspect_" + Environment.ProcessId);
        Directory.CreateDirectory(dir);
        try
        {
            SuspectUserManager fileMgr = new(dir);
            fileMgr.LogPacket(7, msg);
            fileMgr.LogPacket(7, msg);
            string path = Path.Combine(dir, SuspectUserManager.FormatFileName(DateTime.Now));
            string text = File.ReadAllText(path, Encoding.Latin1);
            Check(text.Split("User\tMsg : 7074").Length == 3 && !text.EndsWith('\n'), "two lines appended without a line end");
        }
        finally
        {
            foreach (string file in Directory.GetFiles(dir, "MsgAbuserDump_*.txt"))
                File.Delete(file);
            Directory.Delete(dir);
        }
    }

    public static void SkillObjectAndLink()
    {
        if (!HasLocalMapData())
            return;
        using DiagScope diag = new();
        uint dwNow = 100000;
        var (game, services, _, blocks, _) = TradeGame(() => dwNow);
        ReferenceData refData = services.RefData;
        // Kind 3, 'efr' 3: an area of radius 50 with the caster (flags 1); 'lnks' without a range; 'dura' 5 s.
        RefSkill objectSkill = SkillWithParams(ObjectSkillID, 3, C("efr"), 3, 1, 50, 0, 0, 1, C("lnks"), 0, 0, 0, 0, C("dura"), 5000);
        objectSkill.BasicCode = "SKILL_TEST_OBJECT";
        objectSkill.BasicName = "Test Object";
        objectSkill.BasicActivity = 1;
        refData.AddSkill(objectSkill);
        // The same without 'lnks'.
        RefSkill buffSkill = SkillWithParams(ObjectBuffSkillID, 3, C("efr"), 3, 1, 50, 0, 0, 1, C("dura"), 5000);
        buffSkill.BasicCode = "SKILL_TEST_OBJECT_BUFF";
        buffSkill.BasicActivity = 1;
        refData.AddSkill(buffSkill);
        // The local reference data has no PostProcessObjCommon: the dummy object as it makes it.
        if (refData.FindRefObj(-1) == null)
            refData.AddRefObj(new RefObjDummy { ID = -1, CodeName128 = "DUMMY_OBJECT", TypeID = 84, Country = 3 });
        Check(refData.FindRefObj(-1) is RefObjDummy, "DUMMY_OBJECT");

        TradePlayer who = TradeEnter(game, services, 1, "Placer", 1000f, 0);
        PlayerCharacter pc = who.Pc;
        PlayerCharacter other = TradeEnter(game, services, 2, "Other", 1010f, 0).Pc;
        TradeBlocks(blocks);

        // The skill relations: a 'hntp' relation observes, its release forgets it.
        ObjectRelation relation = pc.Relations.NewRelation();
        relation.Observe(other, 1, -1);
        Check(relation.IsSkillRelation && pc.Relations.SkillRelations.Count == 1 && other.Relations.Observers.Contains(relation), "a skill relation observes");
        pc.Relations.ReleaseRelation(relation);
        Check(pc.Relations.SkillRelations.Count == 0 && !other.Relations.Observers.Contains(relation) && relation.Target == null, "the released relation");

        // UseSkill of an 'efr3' skill with 'lnks': a skill object and a link action of stage 2 (0xB0BE).
        Check(game.SkillEngine.UseSkill(pc, (uint)ObjectSkillID), "UseSkill");
        Check(game.SkillObjects.Count == 1, "one skill object");
        SkillObject obj = game.SkillObjects[0];
        Check(game.FindObject(obj.GameID) == obj && obj.Mode == SkillObjectMode.Buff && obj.CasterID == pc.GameID
              && obj.SkillID == ObjectSkillID && obj.LifeState == 1, "the buff object at the caster");
        SkillAction? linkAction = pc.SkillBlock.Actions.FirstOrDefault(x => x.Data.Link != null);
        Check(linkAction is { Stage: 2 } && linkAction.Data.Link!.PartnerID == obj.GameID && linkAction.Data.Link.Name == "Test Object"
              && linkAction.Data.Link.CasterID == pc.GameID && linkAction.Data.Link.BuffActionID == 0, "the link action to the object");
        byte[] linkData = Only(TradeClient(who), SkillEngine.MsgLinkData, "the link data");
        Check(linkData.SequenceEqual(Concat(Bytes((uint)ObjectSkillID, linkAction!.Data.ActionID, obj.GameID, (ushort)11), "Test Object"u8.ToArray())), "0xB0BE of the link");

        // The caster's link action is a buff of the skill (FindBuff): the object gives it no second one.
        dwNow += 301;
        game.SkillEngine.UpdateSkillObject(obj);
        Check(obj.Targets.Count == 0, "no target while the link action is the caster's buff");

        // The end of the link kills the object.
        linkAction.End(1);
        game.SkillEngine.Update(pc);
        Check(obj.LifeState == 3, "the link's end kills the object");
        game.RemoveObject(obj);
        Check(game.SkillObjects.Count == 0 && game.FindObject(obj.GameID) == null, "the object is removed");

        // Without 'lnks': the update (300 ms on) gives the caster in its radius the buff of the object.
        Check(game.SkillEngine.UseSkill(pc, (uint)ObjectBuffSkillID) && game.SkillObjects.Count == 1, "a buff object");
        SkillObject buffObj = game.SkillObjects[0];
        Check(TradeClient(who).All(m => m.Opcode != SkillEngine.MsgLinkData), "no link data without 'lnks'");
        dwNow += 301;
        game.SkillEngine.UpdateSkillObject(buffObj);
        Check(buffObj.Targets.Contains(pc.GameID) && !buffObj.Targets.Contains(other.GameID), "the caster is a target, the other not");
        SkillAction? buff = pc.SkillBlock.FindBuff((uint)ObjectBuffSkillID, 0);
        Check(buff is { Data.Holder: SkillHolder.Target, Stage: 1 }, "the caster holds the object's buff");
        // Within 300 ms nothing is searched; the removal ends the buff it gave.
        dwNow += 100;
        game.SkillEngine.UpdateSkillObject(buffObj);
        Check(buffObj.Targets.Count == 1, "no second search within 300 ms");
        game.RemoveObject(buffObj);
        Check(game.SkillObjects.Count == 0 && buff!.Active == 0, "the removal ends the object's buff");

        // A skill object dies with its 'dura'.
        Check(game.SkillEngine.UseSkill(pc, (uint)ObjectBuffSkillID) && game.SkillObjects.Count == 1, "a second object");
        SkillObject second = game.SkillObjects[0];
        dwNow += 5001;
        game.SkillEngine.UpdateSkillObject(second);
        Check(second.LifeState == 3, "the 'dura' passed");
        game.RemoveObject(second);
    }
}
