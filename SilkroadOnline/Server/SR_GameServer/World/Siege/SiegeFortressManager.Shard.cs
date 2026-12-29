using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Shard;

namespace JmxVsro.GameServer.World.Siege;

// The shard notices of the siege (SiegeFortressMgr.cpp OnShardMsg sub_62EE90, OnSiegeStarted
// sub_6354F0, OnSiegeEnded sub_6355E0; Game.cpp GameMsg_3542_SiegeFortressIntroduction sub_41B420).
public sealed partial class SiegeFortressManager
{
    // SiegeShard_BroadcastKind: 0x385F {kind} to every player of the game worlds.
    private void BroadcastKind(byte byKind)
    {
        Msg msg = new(SiegeFortress.MsgSiegeNotify);
        msg.WriteByte(byKind);
        Broadcast(_game, msg);
    }

    /// <summary>
    /// CSiegeFortressMgr::OnSiegeStarted (sub_6354F0; the shard's kind 2 and the siege period's
    /// update kind 2): bSiegeRunning 1; unless +10 is set already every fortress of this server is
    /// ready (+10 1, fortress log 1) and the zone event is set.
    /// </summary>
    public void OnSiegeStarted()
    {
        ShardInfo.SiegeRunning = 1;
        if (_dw10 != 0)
            return;
        foreach (SiegeFortress fortress in _fortresses.Values)
        {
            if (!fortress.IsOnThisServer(_game))
                continue;
            fortress.OnSiegeServerReady(_game);
            if (_dw10 == 0)
                _dw10 = 1;
            _game.Services.Log.LogSiegeFortress(fortress.FortressID, null, 1, 0, 0, 0);
        }
        SetMemberCC(true);
    }

    /// <summary>
    /// CSiegeFortressMgr::OnSiegeEnded (sub_6355E0; the shard's kind 6 and the end of the siege
    /// period): the previous begin, bSiegeRunning 0, the next siege's begin / end, +3C 1, the quests
    /// cleared, every fortress of this server ends its siege (fortress log 2), every request goes,
    /// +10 0 and the zone event cleared.
    /// </summary>
    public void OnSiegeEnded(SystemTime end, SystemTime begin)
    {
        ShardInfo info = ShardInfo;
        info.PrevSiegeBegin = info.SiegeBegin;
        info.SiegeRunning = 0;
        info.SiegeBegin = begin;
        info.SiegeEnd = end;
        Dw3C = 1;
        ClearQuests();
        foreach (SiegeFortress fortress in _fortresses.Values)
        {
            if (fortress.IsOnThisServer(_game))
            {
                fortress.ApplySiegeFinished(_game);
                _game.Services.Log.LogSiegeFortress(fortress.FortressID, null, 2, 0, 0, 0);
            }
            if (fortress.Requests.Count != 0)
                fortress.ClearRequests(Store);
        }
        _dw10 = 0;
        SetMemberCC(false);
    }

    /// <summary>CGameSJ_SiegePeriod::OnBegin's m_dw3C 0 (the war period begins).</summary>
    internal void BeginWarPeriod() => Dw3C = 0;

    /// <summary>
    /// sub_62EE90 (OnShardMsg, 0x385F of the shard manager): 1 the war period begins (+3C 0); 2 the
    /// siege starts (bSiegeRunning 1, the notice; unless +10 is set already every fortress of this
    /// server is ready, +10 1, fortress log 1); 3 .. 5 and 9 are passed on; 6 the siege ends
    /// (bSiegeRunning 0, the begin and end times of the next siege, the previous begin, the notice,
    /// +3C 1, the quests cleared, every fortress of this server ends its siege with fortress log 2,
    /// every request goes, +10 0); 7 the tax ratio; 8 the owner guild; 12 / 13 a guild request added /
    /// removed; 25 a dungeon entry given back on this server; 26 the introduction (the player of the
    /// CharID gets 0xB05E {26, 1}; an unknown fortress marks the message read, logs "Not find siege
    /// fortress[%d]" and asserts); 49 / 50 the tax period; 51 / 52 the request period (52 with the
    /// period's begin and end). The passed-on kinds go to every player as 0x385F {kind}; another kind
    /// asserts, so does a missing fortress of 7 / 8 / 12 / 13.
    /// </summary>
    public void OnShardMsg(Msg msg)
    {
        byte byKind = msg.ReadByte();
        ShardInfo info = ShardInfo;
        switch (byKind)
        {
            case 1:
                Dw3C = 0;
                BroadcastKind(byKind);
                return;
            case 2:
                BroadcastKind(byKind);
                OnSiegeStarted();
                return;
            case 3:
            case 4:
            case 5:
            case 9:
                BroadcastKind(byKind);
                return;
            case 6:
            {
                SystemTime begin = SystemTime.Read(msg);
                SystemTime end = SystemTime.Read(msg);
                BroadcastKind(byKind);
                OnSiegeEnded(end, begin);
                return;
            }
            case 7:
            {
                uint dwFortressID = msg.ReadUInt32();
                ushort wTaxRatio = msg.ReadUInt16();
                if (FindFortress(dwFortressID) is { } fortress)
                    fortress.SetTaxRatio(_game, wTaxRatio);
                else
                    Diagnostics.AssertFail("CSiegeFortressMgr::OnShardMsg 7: fortress " + dwFortressID);
                return;
            }
            case 8:
            {
                uint dwFortressID = msg.ReadUInt32();
                uint dwGuildID = msg.ReadUInt32();
                if (FindFortress(dwFortressID) is { } fortress)
                    fortress.OnOwnerGuildChanged(_game, dwGuildID);
                else
                    Diagnostics.AssertFail("CSiegeFortressMgr::OnShardMsg 8: fortress " + dwFortressID);
                return;
            }
            case 12:
            case 13:
            {
                uint dwFortressID = msg.ReadUInt32();
                uint dwGuildID = msg.ReadUInt32();
                byte byRequestType = msg.ReadByte();
                if (FindFortress(dwFortressID) is not { } fortress)
                {
                    Diagnostics.AssertFail("CSiegeFortressMgr::OnShardMsg " + byKind + ": fortress " + dwFortressID);
                    return;
                }
                if (byKind == 12)
                    fortress.AddGuildRequest(_game, dwGuildID, byRequestType);
                else
                    fortress.RemoveGuildRequest(_game, dwGuildID, byRequestType);
                return;
            }
            case 25:
            {
                uint dwFortressID = msg.ReadUInt32();
                if (FindFortress(dwFortressID) is { } fortress && fortress.IsOnThisServer(_game) && fortress.DungeonEntries != 0)
                    --fortress.DungeonEntries;
                return;
            }
            case 26:
            {
                uint dwFortressID = msg.ReadUInt32();
                uint dwCharID = msg.ReadUInt32();
                if (FindFortress(dwFortressID) == null)
                {
                    msg.SkipRemaining();
                    Diagnostics.Log(LogFlags.FatalToFile, $"Not find siege fortress[{unchecked((int)dwFortressID)}]");
                    Diagnostics.AssertFail("CSiegeFortressMgr::OnShardMsg 26: fortress " + dwFortressID);
                    return;
                }
                string text = msg.ReadString();
                SetIntroduction(dwFortressID, text);
                if (_game.FindPlayerByCharID(dwCharID) is { } pc && pc.AllocClientMsg(SiegeFortress.MsgSiegeAnswer) is { } ack)
                {
                    ack.WriteByte(26);
                    ack.WriteByte(1);
                    pc.SendClientMsg(ack);
                }
                return;
            }
            case 49:
                info.TaxPeriod = 1;
                BroadcastKind(byKind);
                return;
            case 50:
                info.TaxPeriod = 0;
                BroadcastKind(byKind);
                return;
            case 51:
                info.RequestPeriod = 1;
                BroadcastKind(byKind);
                return;
            case 52:
                info.RequestPeriod = 0;
                info.PeriodBegin = SystemTime.Read(msg);
                info.PeriodEnd = SystemTime.Read(msg);
                BroadcastKind(byKind);
                return;
            default:
                Diagnostics.AssertFail("CSiegeFortressMgr::OnShardMsg: kind " + byKind);
                return;
        }
    }

    /// <summary>
    /// sub_41B420 (GameMsg_3542_SiegeFortressIntroduction): {BYTE type, DWORD FortressID}; type 0 the
    /// introduction text (SetIntroduction), 1 the BYTE of IntroductionModificationPermission;
    /// another type asserts.
    /// </summary>
    public void OnIntroductionMsg(Msg msg)
    {
        byte byType = msg.ReadByte();
        uint dwID = msg.ReadUInt32();
        if (byType == 0)
        {
            SetIntroduction(dwID, msg.ReadString());
        }
        else if (byType == 1)
        {
            SetIntroductionPermission(dwID, msg.ReadByte());
        }
        else
        {
            Diagnostics.AssertFail("GameMsg_3542: type " + byType);
        }
    }
}
