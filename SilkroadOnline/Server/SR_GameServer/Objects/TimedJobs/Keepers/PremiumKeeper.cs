using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Objects.TimedJobs;

/// <summary>
/// CTJ_PremiumKeeper (TJ_PremiumKeeper.cpp; vftable 0xB04FBC, categories 3 / 9): the premium
/// service ticket of a player. The record keeps the JobID (the RefObjID of the ticket item), the
/// TimeToKeep (the days left in the low byte, the seconds of the current day above), Data1 (the
/// start time), Data2 (two WORDs of minutes: the high one counts down first, then the low one; the
/// low one is refilled from Params[2] / 1000 every day) and Data4 (the bonus state byte, switched
/// through <see cref="OnServiceEntryReq"/>). The ticket's item parameters are set on the owner: 0x100
/// (Params[3]) and 0x102 (Params[4]) while minutes are left and the bonus is off, 0x101
/// (Params[1]) while days are left; their key is the JobID.
/// </summary>
/// <remarks>
/// The original reads the ticket item through RefData_HashFindAt108 without a test; a JobID that is
/// no item asserts here and the job keeps no parameters (it still counts its days).
/// </remarks>
public sealed class PremiumKeeper(TimedJobClock clock) : TimedJob
{
    /// <summary>The ticket state and the answer of the service entry request (0x3206).</summary>
    public const ushort MsgTicketState = 0x3206;
    /// <summary>SECONDS_PER_DAY.</summary>
    public const int SecondsPerDay = 86400;
    /// <summary>The ticket item parameters (CParamKeeper IDs).</summary>
    public const ushort Param100 = 0x100, Param101 = 0x101, Param102 = 0x102;

    // +14 the seconds of the day not yet counted, +18 the minutes, +1C the wait of the bonus
    // switch, +20 1 while a request is accepted.
    private float _fDay, _fMinutes, _fSwitch;
    private bool _bRequest;

    private RefObjItem? FindTicketItem(Game game)
    {
        RefObjItem? refItem = game.Services.RefData.FindRefObj(Record!.JobID) as RefObjItem;
        if (refItem == null)
            Diagnostics.AssertFail("CTJ_PremiumKeeper: no ticket item " + Record.JobID);
        return refItem;
    }

    private void SetParam(ushort wID, RefObjItem? refItem, int nIndex)
    {
        if (refItem != null)
            Owner!.Params.Set(wID, Objects.Params.ParamCategory.Base, unchecked((uint)Record!.JobID), refItem.Params[nIndex].Param);
    }

    private void RemoveParam(ushort wID) => Owner!.Params.Remove(wID, unchecked((uint)Record!.JobID));

    // 0x3206 {category, 1, JobID, the seconds left, Data2[, the Data4 byte]}.
    private void SendTicketState(int nRemain, bool bWithData4)
    {
        if (Manager!.AllocMsg(MsgTicketState) is not { } msg)
            return;
        TimedJobRecord record = Record!;
        msg.WriteByte(record.Category).WriteByte(1).WriteInt32(record.JobID).WriteInt32(nRemain).WriteInt32(record.Data2);
        if (bWithData4)
            msg.WriteByte(unchecked((byte)record.Data4));
        Manager.SendMsg(msg);
    }

    // The save of the record (slot 1) through AQ_BrutalQuery.
    private void SaveTicket(Game game) => game.PostTimedJobBrutalQuery(BuildSaveQuery());

    // Data2 at the start of a new day: the low WORD moves up, the new low WORD is Params[2] / 1000
    // (signed division, truncated to a WORD) or 0 on the last day.
    private static int NextDayMinutes(TimedJobRecord record, RefObjItem? refItem, bool bRefill)
    {
        uint dwOld = (uint)unchecked((ushort)record.Data2) << 16;
        if (!bRefill)
            return unchecked((int)dwOld);
        return unchecked((int)(dwOld | (ushort)((refItem?.Params[2].Param ?? 0) / 1000)));
    }

    /// <summary>
    /// CTJ_PremiumKeeper::vf12 (0x6524B0): the parameters are set; a new ticket (Data1 0) gets its
    /// days from the TimeToKeep (seconds / 86400), the start time and the minutes (item log 0x64); a
    /// running one catches up with the time since its start (the days that passed go, item log
    /// 0x65, the record is saved). An ended ticket (no time left) gets TimeToKeep and Data2 0. Then
    /// 0x3206 {category, 1, JobID, the seconds left, Data2[, Data4]}. True.
    /// </summary>
    public override bool Start(Game game)
    {
        TimedJobRecord record = Record!;
        RefObjItem? refItem = FindTicketItem(game);
        if (record.Data4 == 0)
        {
            SetParam(Param100, refItem, 3);
            SetParam(Param102, refItem, 4);
        }
        SetParam(Param101, refItem, 1);

        uint dwSeconds = 0;
        byte byDays;
        if (record.Data1 != 0)
        {
            byDays = unchecked((byte)record.TimeToKeep);
            dwSeconds = unchecked((uint)record.TimeToKeep) >> 8;
            int nSinceStart = unchecked(clock.Now - record.Data1);
            int nLeft = unchecked((refItem?.Params[0].Param ?? 0) + SecondsPerDay * (record.Data3 + 1) - nSinceStart);
            if (nLeft <= 0)
            {
                record.TimeToKeep = 0;
                record.Data2 = 0;
                RemoveParam(Param100);
                RemoveParam(Param102);
                return true;
            }
            int nTicket = unchecked(SecondsPerDay * (byDays + 1) - (int)dwSeconds);
            if (nTicket >= nLeft && nTicket - nLeft > 0)
            {
                dwSeconds += unchecked((uint)(nTicket - nLeft));
                uint dwDaysGone = dwSeconds / SecondsPerDay;
                if (dwDaysGone != 0)
                {
                    Manager!.LogItem(game, 0x65, byDays, 0, dwDaysGone, 0, null, record, null);
                    do
                    {
                        if (byDays > 1)
                        {
                            record.Data2 = NextDayMinutes(record, refItem, true);
                            --byDays;
                        }
                        else
                        {
                            record.Data2 = NextDayMinutes(record, refItem, false);
                            byDays = 0;
                        }
                        dwSeconds -= SecondsPerDay;
                    }
                    while (--dwDaysGone != 0);
                }
                record.TimeToKeep = unchecked((int)(byDays | (dwSeconds << 8)));
                SaveTicket(game);
            }
        }
        else
        {
            byDays = unchecked((byte)(unchecked((uint)record.TimeToKeep) / SecondsPerDay));
            record.TimeToKeep = byDays;
            record.Data1 = clock.Now;
            record.Data2 = unchecked((ushort)((refItem?.Params[2].Param ?? 0) / 1000));
            Manager!.LogItem(game, 0x64, 0, 0, byDays, 0, null, record, null);
        }

        if (record.Data2 == 0)
        {
            RemoveParam(Param100);
            RemoveParam(Param102);
        }
        int nRemain = 0;
        if (byDays != 0)
            nRemain = unchecked((int)(SecondsPerDay * byDays - dwSeconds));
        SendTicketState(nRemain, nRemain != 0 || record.Data2 != 0);
        return true;
    }

    /// <summary>
    /// CTJ_PremiumKeeper::vf08 (0x6529D0): the seconds of the day run on; at a full day one day goes
    /// (item log 0x65), the minutes are refilled and the record is saved and reported (0x3206); the
    /// minutes count down while the owner's state byte 0x0D is set and the bonus is off; every 600
    /// seconds the record is saved and reported; a request to switch the bonus takes effect (item
    /// logs 0x67 / 0x68; switching on waits 20 seconds). With no day and no minute left the ticket
    /// ends: item log 0x66, the parameters removed, 0x3206 and false.
    /// </summary>
    /// <remarks>The 20 second wait is compared for equality, as the original does (the manager passes 1.0).</remarks>
    public override bool Update(Game game, float fElapsed)
    {
        TimedJobRecord record = Record!;
        RefObjItem? refItem = FindTicketItem(game);
        byte byDays = unchecked((byte)record.TimeToKeep);
        uint dwSeconds = unchecked((uint)record.TimeToKeep) >> 8;
        _fDay += fElapsed;
        uint dwWhole = unchecked((uint)(long)_fDay);
        if (dwWhole != 0)
        {
            dwSeconds += dwWhole;
            _fDay = (float)(_fDay - (double)dwWhole);
        }

        int nRemain = 0;
        if (dwSeconds >= SecondsPerDay)
        {
            Manager!.LogItem(game, 0x65, byDays, 0, 1, 0, null, record, null);
            if (byDays > 1)
            {
                if (record.Data4 == 0)
                {
                    SetParam(Param102, refItem, 4);
                    SetParam(Param100, refItem, 3);
                }
                record.Data2 = NextDayMinutes(record, refItem, true);
                --byDays;
            }
            else
            {
                RemoveParam(Param101);
                record.Data2 = NextDayMinutes(record, refItem, false);
                byDays = 0;
            }
            dwSeconds -= SecondsPerDay;
            if (byDays != 0)
                nRemain = unchecked((int)(SecondsPerDay * byDays - dwSeconds));
            record.TimeToKeep = unchecked((int)(byDays | (dwSeconds << 8)));
            if (nRemain != 0 || record.Data2 != 0)
            {
                SaveTicket(game);
                SendTicketState(nRemain, true);
            }
        }

        uint dwDays = byDays;
        record.TimeToKeep = unchecked((int)(byDays | (dwSeconds << 8)));
        ushort wHigh = unchecked((ushort)((uint)record.Data2 >> 16));
        ushort wLow = unchecked((ushort)record.Data2);
        byte byBonus = unchecked((byte)record.Data4);
        if (StateByte0D() != 0 && byBonus == 0)
        {
            _fMinutes += fElapsed;
            uint dwMinutes = unchecked((uint)(long)_fMinutes);
            if (dwMinutes != 0)
            {
                if (wHigh != 0)
                {
                    wHigh = dwMinutes > wHigh ? (ushort)0 : (ushort)(wHigh - dwMinutes);
                    record.Data2 = unchecked((int)(((uint)wHigh << 16) | wLow));
                }
                else if (wLow != 0)
                {
                    wLow = dwMinutes > wLow ? (ushort)0 : (ushort)(wLow - dwMinutes);
                    record.Data2 = unchecked((int)(((uint)wHigh << 16) | wLow));
                }
                else
                {
                    RemoveParam(Param100);
                    RemoveParam(Param102);
                }
                _fMinutes = (float)(_fMinutes - (double)dwMinutes);
            }
        }

        Elapsed += fElapsed;
        if (Elapsed >= 600.0f)
        {
            if (byDays != 0)
                nRemain = unchecked((int)(SecondsPerDay * dwDays - dwSeconds));
            if (nRemain != 0 || record.Data2 != 0)
            {
                SaveTicket(game);
                SendTicketState(nRemain, true);
            }
            Elapsed = (float)(Elapsed - 600.0);
        }

        if (byDays == 0)
        {
            RemoveParam(Param101);
            if (wHigh == 0 && wLow == 0)
            {
                // The ticket is used up.
                Manager!.LogItem(game, 0x66, 0, 0, 0, 0, null, record, null);
                if (byBonus == 0)
                {
                    RemoveParam(Param100);
                    RemoveParam(Param102);
                }
                SendTicketState(0, false);
                return false;
            }
        }

        if (byBonus == 0)
        {
            if (!_bRequest)
                return true;
            if (record.Data2 != 0)
            {
                _fSwitch = fElapsed + _fSwitch;
            }
            else
            {
                _bRequest = false;
                _fSwitch = 0f;
            }
            if (20.0f == _fSwitch)
            {
                // The bonus goes on: the minutes stop counting down.
                record.Data4 = 1;
                _fSwitch = 0f;
                _bRequest = false;
                Manager!.LogItem(game, 0x68, 0, 0, 0, 0, null, record, null);
                RemoveParam(Param100);
                RemoveParam(Param102);
                if (byDays != 0)
                    nRemain = unchecked((int)(SecondsPerDay * dwDays - dwSeconds));
                SendTicketState(nRemain, true);
            }
        }
        else if (byBonus == 1 && _bRequest)
        {
            // The bonus goes off at once.
            record.Data4 = 0;
            _bRequest = false;
            Manager!.LogItem(game, 0x67, 0, 0, 0, 0, null, record, null);
            SetParam(Param102, refItem, 4);
            SetParam(Param100, refItem, 3);
            if (byDays != 0)
                nRemain = unchecked((int)(SecondsPerDay * dwDays - dwSeconds));
            SendTicketState(nRemain, true);
        }
        return true;
    }

    /// <summary>CTJ_PremiumKeeper::vf09 (0x653790): the two ticks cleared, then CTimedJob's slot 9.</summary>
    public override void Clear()
    {
        _fDay = 0f;
        _fMinutes = 0f;
        base.Clear();
    }

    /// <summary>CTJ_PremiumKeeper::vf15 (0x6537A0): the owner's state byte 0x0D; 0 (asserted) for an owner that is no player.</summary>
    private byte StateByte0D()
    {
        if (Owner is PlayerCharacter pc)
            return pc.State0D;
        Diagnostics.AssertFail("CTJ_PremiumKeeper::Slot15: not a player");
        return 0;
    }

    /// <summary>
    /// sub_653560 (CGObjPC::OnServiceEntryReq, 0x74BF): the player's request on the ticket. Without
    /// minutes the request goes (0x3206 {category, 2, 0, JobID}); a value above 1 or the current
    /// bonus state disconnects the player (4); during a teleport 0x18FC, switching off with the
    /// state byte 0x0D set 0x18FB (0x3206 {category, 2, error, JobID}); else the request is
    /// accepted (true).
    /// </summary>
    public bool OnServiceEntryReq(Game game, byte byValue)
    {
        TimedJobRecord record = Record!;
        byte byCurrent = unchecked((byte)record.Data4);
        if (record.Data2 == 0)
        {
            _fSwitch = 0f;
            _bRequest = false;
            SendEntryAck(0);
            return false;
        }
        if (byValue > 1 || byValue == byCurrent)
        {
            if (Owner is PlayerCharacter pc)
                game.DisconnectPlayer(pc, 4);
            return false;
        }
        ushort wResult;
        if ((Owner as PlayerCharacter)?.TeleportState == 1)
            wResult = 0x18FC;
        else if (byValue == 0 && StateByte0D() != 0)
            wResult = 0x18FB;
        else
        {
            _bRequest = true;
            return true;
        }
        _bRequest = false;
        SendEntryAck(wResult);
        return false;
    }

    // 0x3206 {category, 2, result WORD, JobID}.
    private void SendEntryAck(ushort wResult)
    {
        if (Manager!.AllocMsg(MsgTicketState) is not { } msg)
            return;
        TimedJobRecord record = Record!;
        msg.WriteByte(record.Category).WriteByte(2).WriteUInt16(wResult).WriteInt32(record.JobID);
        Manager.SendMsg(msg);
    }

    /// <summary>sub_653510 (CGObjPC::IsUsingBunusTimeOfGoldTimeItem): the state byte 0x0D and the record's Data2 are both set.</summary>
    public bool IsBonusTime => StateByte0D() != 0 && Record!.Data2 != 0;
}
