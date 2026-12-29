using JmxVsro.BSNet;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Skills;
using JmxVsro.GameServer.Social.Guilds;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Reference;
using JmxVsro.ServerCommon.Shard;

namespace JmxVsro.GameServer.World.Siege;

// The bless buff and dungeon jobs of the siege NPC request (SiegeFortressMgr.cpp: sub_62FE70
// kind 28, sub_6301A0 kind 29, sub_630450 kind 30, sub_630760 kind 31, sub_630AC0 kind 32) and the
// dungeon wicket callbacks (OnDungeonCreated sub_630CB0, CloseDungeon sub_630E50).
public sealed partial class SiegeFortressManager
{
    /// <summary>The error of a bless buff that cannot take hold (0xB070 {2, 0x300C}).</summary>
    public const ushort SkillErrorBuff = 0x300C;
    /// <summary>The 0x385F kinds of the dungeon opened (21) and closed (22) to the owner guild / alliance.</summary>
    public const byte NotifyDungeonCreated = 21, NotifyDungeonClosed = 22;

    // The jobs 28 .. 32 of the siege NPC request; false for another kind.
    private bool RunDungeonJob(PlayerCharacter pc, Msg msg, byte byKind)
    {
        switch (byKind)
        {
            case 28: Sub62FE70(pc, msg); return true;
            case 29: Sub6301A0(pc, msg); return true;
            case 30: Sub630450(pc, msg); return true;
            case 31: Sub630760(pc, msg); return true;
            case 32: Sub630AC0(pc, msg); return true;
            default: return false;
        }
    }

    // {kind, 2, WORD error} (the error answers of the jobs 28 .. 32; the packet is marked read without one).
    private static void SendDungeonError(PlayerCharacter pc, Msg msg, byte byKind, uint dwError)
    {
        if (pc.AllocClientMsg(SiegeFortress.MsgSiegeAnswer) is not { } ack)
        {
            msg.SkipRemaining();
            Diagnostics.AssertFail("CSiegeFortressMgr: no answer of kind " + byKind);
            return;
        }
        ack.WriteByte(byKind);
        ack.WriteByte(2);
        ack.WriteUInt16(unchecked((ushort)dwError));
        pc.SendClientMsg(ack);
    }

    /// <summary>
    /// sub_62FE70 (kind 28; {DWORD fortress ID, DWORD BlessID}): the bless buff of a fortress. No
    /// fortress 3; no guild of the TempGuildID (else the GuildID) 0x2806; a player of neither that
    /// guild nor its alliance 0x283D; no bless row 0x2840; a row of another fortress 3; a siege
    /// bless buff on the player 0xB070 {0x300C}; the skill not ready 0x284A; the buff not
    /// applicable 0xB070 {0x300C}; less gold than NeedGold 0x280F; no guild of the player 0x280B;
    /// less GP than NeedGP 0x280E. Else PostQuery6 with the BlessID; a failed post 0x2841. The
    /// error: {28, 2, WORD error}.
    /// </summary>
    /// <remarks>
    /// The original passes an unknown skill (NULL) to IsSkillReady; the port answers 0x284A for it.
    /// </remarks>
    public int Sub62FE70(PlayerCharacter pc, Msg msg)
    {
        uint dwFortressID = msg.ReadUInt32();
        uint dwBlessID = msg.ReadUInt32();
        uint dwError;
        if (FindFortress(dwFortressID) is not { } fortress)
        {
            dwError = 3;
        }
        else
        {
            uint dwGuildID = fortress.TempGuildID != 0 ? fortress.TempGuildID : fortress.GuildID;
            ReferenceData refData = _game.Services.RefData;
            if (_game.Guilds.FindGuild(dwGuildID) is not { } guild)
            {
                dwError = 0x2806;
            }
            else if (guild.GetID() != pc.GuildID && guild.AllianceIDChecked != pc.AllianceID)
            {
                dwError = 0x283D;
            }
            else if (!refData.SiegeBlessBuffs.TryGetValue(unchecked((int)dwBlessID), out RefSiegeBlessBuff? bless))
            {
                dwError = 0x2840;
            }
            else if (unchecked((uint)bless.FortressID) != dwFortressID)
            {
                dwError = 3;
            }
            else
            {
                SkillData? skill = _game.Skills.Find(unchecked((uint)bless.RefBlessBuffID));
                foreach (SkillAction action in pc.SkillBlock.Actions)
                {
                    if (IsSiegeBlessBuff(refData, action.Targets.SkillID))
                    {
                        pc.SendError(SkillEngine.MsgCast, SkillErrorBuff);
                        return 0;
                    }
                }
                if (skill == null || !pc.CoolTimes.IsSkillReady(skill, false, true, false, _game.TickCount, _game))
                {
                    dwError = 0x284A;
                }
                else if (!_game.SkillEngine.CanApplyBuff(pc, skill, pc))
                {
                    pc.SendError(SkillEngine.MsgCast, SkillErrorBuff);
                    return 0;
                }
                else if ((long)pc.Record.RemainGold < bless.NeedGold)
                {
                    dwError = 0x280F;
                }
                else if (pc.Guild is not { } own)
                {
                    dwError = 0x280B;
                }
                else if ((own.Record?.GatheredSP ?? 0) < bless.NeedGP)
                {
                    dwError = 0x280E;
                }
                else if (fortress.PostQuery6(_game, pc, unchecked((uint)bless.BlessID)))
                {
                    return 1;
                }
                else
                {
                    dwError = 0x2841;
                }
            }
        }
        SendDungeonError(pc, msg, 28, dwError);
        return 0;
    }

    /// <summary>CReferenceData::IsSiegeBlessBuff (sub_63C1B0): a bless row whose RefBlessBuffID is the skill.</summary>
    private static bool IsSiegeBlessBuff(ReferenceData refData, uint dwSkillID)
    {
        foreach (RefSiegeBlessBuff bless in refData.SiegeBlessBuffs.Values)
        {
            if (unchecked((uint)bless.RefBlessBuffID) == dwSkillID)
                return true;
        }
        return false;
    }

    /// <summary>
    /// sub_6301A0 (kind 29; {DWORD fortress ID}): the dungeon of the fortress. No fortress 3; no
    /// guild of the player 0x280B; neither the owner guild nor its alliance 0x283D; no dungeon row
    /// 0x2842. A count (0xFF without a record) not over MaxCreateCount (when set) made on another
    /// day is reset (PostQuery9). Then {29, 1, the count, the open byte (1 and the entries, or 0),
    /// the entry kind of the player in the dungeon world with the dungeon's layer (1 -&gt; 1,
    /// 3 -&gt; 0)}; without the world or for another kind asserted (no answer).
    /// </summary>
    public int Sub6301A0(PlayerCharacter pc, Msg msg)
    {
        uint dwFortressID = msg.ReadUInt32();
        ushort wError;
        if (FindFortress(dwFortressID) is not { } fortress)
        {
            wError = 3;
        }
        else if (pc.Guild == null)
        {
            wError = 0x280B;
        }
        else if (fortress.GuildID != pc.GuildID
                 && (pc.AllianceID == 0 || fortress.GetOwnerAllianceID(_game) != pc.AllianceID))
        {
            wError = 0x283D;
        }
        else if (_game.Services.RefData.SiegeDungeons.TryGetValue(unchecked((int)dwFortressID), out RefSiegeDungeon? dungeon))
        {
            byte byMax = dungeon.MaxCreateCount;
            if (byMax != 0)
            {
                byte byCount = fortress.Record?.CreatedDungeonCount ?? 0xFF;
                if (byMax >= byCount && fortress.IsDungeonCountOutdated(_game))
                    fortress.PostQuery9(_game);
            }
            Msg? ack = pc.AllocClientMsg(SiegeFortress.MsgSiegeAnswer);
            if (ack == null)
            {
                Diagnostics.AssertFail("CSiegeFortressMgr::Sub6301A0: no answer");
                return 0;
            }
            ack.WriteByte(29);
            ack.WriteByte(1);
            ack.WriteByte(fortress.Record?.CreatedDungeonCount ?? 0xFF);
            if (fortress.DungeonBy40 != 0)
            {
                ack.WriteByte(1);
                ack.WriteByte(fortress.DungeonEntries);
            }
            else
            {
                ack.WriteByte(0);
            }
            if (_game.Worlds.FindWorld(unchecked((ushort)dungeon.WorldID)) is not { } world)
            {
                Diagnostics.AssertFail("CSiegeFortressMgr::Sub6301A0: no dungeon world");
                return 0;
            }
            ushort wLayer = (ushort)(fortress.DungeonWorldKey >> 16);
            byte byEntry;
            switch (world.GetEntryKind(_game, pc, ref wLayer))
            {
                case 1:
                    byEntry = 1;
                    break;
                case 3:
                    byEntry = 0;
                    break;
                default:
                    Diagnostics.AssertFail("CSiegeFortressMgr::Sub6301A0: entry kind");
                    return 0;
            }
            ack.WriteByte(byEntry);
            pc.SendClientMsg(ack);
            return 1;
        }
        else
        {
            wError = 0x2842;
        }
        SendDungeonError(pc, msg, 29, wError);
        return 0;
    }

    /// <summary>
    /// sub_630450 (kind 30; {DWORD fortress ID}): a member of the owner guild with the siege
    /// authority 1, 2 or 4 opens the dungeon. No fortress 3; no guild 0x280B; another guild than
    /// the record's 0x2806; another authority 0x283E; no dungeon row or world 0x2842; the dungeon
    /// open 0x2844; MaxCreateCount (when set) reached (the count 0xFF without a record) 0x2843; the
    /// war period running (+3C 0) 0x284B; no world reference 2. Then the player's JID goes into the
    /// dungeon's parameters, a copy of which creates the instance world of the dungeon key: {30, 1},
    /// else 0x2845. The error: {30, 2, WORD error}.
    /// </summary>
    public int Sub630450(PlayerCharacter pc, Msg msg)
    {
        GameWorldCreateParam param = new();
        uint dwFortressID = msg.ReadUInt32();
        uint dwError;
        if (FindFortress(dwFortressID) is not { } fortress)
        {
            dwError = 3;
        }
        else if (pc.Guild is not { } guild)
        {
            dwError = 0x280B;
        }
        else
        {
            byte byAuthority = 0;
            RefSiegeDungeon? dungeon = null;
            ReferenceData refData = _game.Services.RefData;
            if (fortress.GuildID != pc.GuildID)
            {
                dwError = 0x2806;
            }
            else if ((byAuthority = guild.FindMember(pc.CharID)?.GetSiegeAuthority() ?? 0) == 0
                     || (byAuthority > 2 && byAuthority != 4))
            {
                dwError = 0x283E;
            }
            else if (!refData.SiegeDungeons.TryGetValue(unchecked((int)dwFortressID), out dungeon)
                     || _game.Worlds.FindWorld(unchecked((ushort)dungeon.WorldID)) == null)
            {
                dwError = 0x2842;
            }
            else if (fortress.DungeonBy40 != 0)
            {
                dwError = 0x2844;
            }
            else if (dungeon.MaxCreateCount != 0
                     && dungeon.MaxCreateCount == (fortress.Record?.CreatedDungeonCount ?? 0xFF))
            {
                dwError = 0x2843;
            }
            else if (Dw3C == 0)
            {
                dwError = 0x284B;
            }
            else if (refData.FindGameWorld(unchecked((uint)dungeon.WorldID)) == null)
            {
                dwError = 2;
            }
            else
            {
                fortress.DungeonParam.Dw0 = pc.JID;
                fortress.DungeonParam.CopyTo(param);
                if (_game.Worlds.CreateInstanceWorld(_game, pc, fortress.DungeonWorldKey, param) == 1)
                {
                    if (pc.AllocClientMsg(SiegeFortress.MsgSiegeAnswer) is { } ok)
                    {
                        ok.WriteByte(30);
                        ok.WriteByte(1);
                        pc.SendClientMsg(ok);
                    }
                    return 0;
                }
                dwError = 0x2845;
            }
        }
        SendDungeonError(pc, msg, 30, dwError);
        return 0;
    }

    /// <summary>
    /// sub_630760 (kind 31; {DWORD fortress ID}): the player enters the open dungeon. Not alive
    /// 0x2848; no fortress 3; no guild of the player 0x2806; neither the owner guild nor its
    /// alliance 0x283D; no dungeon row, world or world reference 0x2842; the dungeon not open
    /// 0x2847; the entries at the reference's WorldMaxUserCount 0x2849. CheckEnter with the
    /// dungeon's layer 1 or 2: the war period running (+3C 0) 0x284B; else the entry kind 1 moves
    /// the player (the last teleport place saved, the dungeon gate, mode 2) and counts the entry;
    /// 3 checks EntryGold (0x280F) and EntryGP (0x280E) and posts QUERY_SIEGE_8 (a failed post
    /// 0x2848); another kind ends without an answer. Another CheckEnter result 0x2848. The error:
    /// {31, 2, WORD error}.
    /// </summary>
    public int Sub630760(PlayerCharacter pc, Msg msg)
    {
        uint dwFortressID = msg.ReadUInt32();
        uint dwError = 0x2848;
        if (pc.LifeState == 1)
        {
            dwError = EnterDungeon(pc, dwFortressID, out bool bDone);
            if (bDone)
                return 1;
        }
        SendDungeonError(pc, msg, 31, dwError);
        return 0;
    }

    // The checks and the entry of sub_630760 after the life state; bDone when no error is answered.
    private uint EnterDungeon(PlayerCharacter pc, uint dwFortressID, out bool bDone)
    {
        bDone = false;
        if (FindFortress(dwFortressID) is not { } fortress)
            return 3;
        if (_game.Guilds.FindGuild(pc.GuildID) is not { } guild)
            return 0x2806;
        uint dwAllianceID = guild.AllianceIDChecked;
        if (guild.GetID() != fortress.GuildID
            && (dwAllianceID == 0 || dwAllianceID != fortress.GetOwnerAllianceID(_game)))
            return 0x283D;
        ReferenceData refData = _game.Services.RefData;
        if (!refData.SiegeDungeons.TryGetValue(unchecked((int)dwFortressID), out RefSiegeDungeon? dungeon))
            return 0x2842;
        if (_game.Worlds.FindWorld(unchecked((ushort)dungeon.WorldID)) is not { } world)
            return 0x2842;
        if (refData.FindGameWorld(unchecked((uint)dungeon.WorldID)) is not { } worldRef)
            return 0x2842;
        if (fortress.DungeonBy40 == 0)
            return 0x2847;
        if (unchecked((ushort)worldRef.WorldMaxUserCount) == fortress.DungeonEntries)
            return 0x2849;
        ushort wLayer = (ushort)(fortress.DungeonWorldKey >> 16);
        ushort wEnter = world.CheckEnter(pc, wLayer);
        if (wEnter is not (1 or 2))
            return 0x2848;
        if (Dw3C == 0)
            return 0x284B;
        switch (world.GetEntryKind(_game, pc, ref wLayer))
        {
            case 1:
                pc.SaveCurPosAsLastTelPosition(_game.Worlds);
                _game.MovePlayer(pc, unchecked((ushort)fortress.DungeonWorldKey), wLayer, fortress.DungeonGateRegion,
                                 fortress.DungeonGatePos, 2);
                ++fortress.DungeonEntries;
                bDone = true;
                return 0;
            case 3:
                if (dungeon.EntryGold > (long)pc.Record.RemainGold)
                    return 0x280F;
                if (dungeon.EntryGP > (guild.Record?.GatheredSP ?? 0))
                    return 0x280E;
                if (fortress.PostQuery8(_game, pc))
                {
                    bDone = true;
                    return 0;
                }
                return 0x2848;
            default:
                bDone = true;
                return 0;
        }
    }

    /// <summary>
    /// sub_630AC0 (kind 32; {DWORD fortress ID}): a player in the dungeon world goes back to his
    /// return point A (layer 1, mode 2). Not alive 5; no fortress 3; a player of neither the
    /// record's GuildID nor the owner alliance 0x283D; no dungeon row 0x2842; another world 3; no
    /// return point 5. The error: {32, 2, WORD error}.
    /// </summary>
    public int Sub630AC0(PlayerCharacter pc, Msg msg)
    {
        uint dwFortressID = msg.ReadUInt32();
        ushort wWorldID = pc.WorldID;
        uint dwError;
        if (pc.LifeState != 1)
        {
            dwError = 5;
        }
        else if (FindFortress(dwFortressID) is not { } fortress)
        {
            dwError = 3;
        }
        else if (pc.GuildID != fortress.GuildID && pc.AllianceID != fortress.GetOwnerAllianceID(_game))
        {
            dwError = 0x283D;
        }
        else if (!_game.Services.RefData.SiegeDungeons.TryGetValue(unchecked((int)dwFortressID), out RefSiegeDungeon? dungeon))
        {
            dwError = 0x2842;
        }
        else if (wWorldID != unchecked((ushort)dungeon.WorldID))
        {
            dwError = 3;
        }
        else if (pc.GetReturnPointA(out ushort wRegionID, out System.Numerics.Vector3 pos, out ushort wReturnWorld))
        {
            _game.MovePlayer(pc, wReturnWorld, 1, wRegionID, pos, 2);
            return 1;
        }
        else
        {
            dwError = 5;
        }
        SendDungeonError(pc, msg, 32, dwError);
        return 0;
    }

    /// <summary>
    /// sub_630CB0 (OnDungeonCreated; CWicket::vf10 kind 8): the dungeon of the fortress is open; on
    /// the fortress's server the count goes up (0xFF + 1 without a record, then nothing is stored),
    /// the dungeon key becomes the new world key and fortress log 12 names the opener's CharID.
    /// Then 0x385F {21} goes to the owner's alliance, or to the local members of the owner guild
    /// (no owner guild: asserted, "Create dungeon. Not found Guild[%d]"). No fortress asserts.
    /// </summary>
    public void OnDungeonCreated(uint dwFortressID, uint dwWorldKey)
    {
        if (FindFortress(dwFortressID) is not { } fortress)
        {
            Diagnostics.AssertFail("CSiegeFortressMgr::OnDungeonCreated: fortress " + dwFortressID);
            return;
        }
        fortress.DungeonBy40 = 1;
        if (fortress.IsOnThisServer(_game))
        {
            byte byCount = unchecked((byte)((fortress.Record?.CreatedDungeonCount ?? 0xFF) + 1));
            if (fortress.Record is { } record && record.CreatedDungeonCount != byCount)
                record.CreatedDungeonCount = byCount;
            fortress.DungeonWorldKey = dwWorldKey;
            uint dwCharID = _game.FindPlayerByJID(fortress.DungeonParam.Dw0)?.CharID ?? 0;
            _game.Services.Log.LogSiegeFortress(dwFortressID, null, 12, dwCharID, 0, 0);
        }
        NotifyDungeonOwner(fortress, NotifyDungeonCreated, "Create dungeon. Not found Guild[{0}]");
    }

    /// <summary>
    /// sub_630E50 (CloseDungeon; the layer close of a kind 8 wicket): an open dungeon closes; on
    /// the fortress's server PostQuery7 saves the count, the entries go to 0 and fortress log 13.
    /// Then 0x385F {22} goes to the owner's alliance, or to the local members of the owner guild
    /// (no owner guild: asserted, "Close dungeon. Not found Guild[%d]"). No fortress asserts.
    /// </summary>
    public void CloseDungeon(uint dwFortressID)
    {
        if (FindFortress(dwFortressID) is not { } fortress)
        {
            Diagnostics.AssertFail("CSiegeFortressMgr::CloseDungeon: fortress " + dwFortressID);
            return;
        }
        if (fortress.DungeonBy40 == 0)
            return;
        fortress.DungeonBy40 = 0;
        if (fortress.IsOnThisServer(_game))
        {
            fortress.PostQuery7(_game);
            fortress.DungeonEntries = 0;
            _game.Services.Log.LogSiegeFortress(dwFortressID, null, 13, 0, 0, 0);
        }
        NotifyDungeonOwner(fortress, NotifyDungeonClosed, "Close dungeon. Not found Guild[{0}]");
    }

    // 0x385F {kind} to the alliance of the record's guild, or to the guild's local members.
    private void NotifyDungeonOwner(SiegeFortress fortress, byte byKind, string notFoundLog)
    {
        if (_game.Guilds.FindGuild(fortress.GuildID) is not Guild guild)
        {
            Diagnostics.AssertFail("CSiegeFortressMgr: dungeon owner guild " + fortress.GuildID);
            Diagnostics.Log(0x2000001, string.Format(System.Globalization.CultureInfo.InvariantCulture, notFoundLog, fortress.GuildID));
            return;
        }
        Msg msg = new(SiegeFortress.MsgSiegeNotify);
        msg.WriteByte(byKind);
        if (_game.Guilds.FindGuildAlliance(guild.AllianceIDChecked) is { } alliance)
            alliance.BroadcastMsg(_game, msg);
        else
            guild.BroadcastToLocalMember(_game, msg, 0);
    }
}
