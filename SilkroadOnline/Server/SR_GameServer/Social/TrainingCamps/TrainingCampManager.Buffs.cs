using System.Globalization;
using JmxVsro.BSLib.DB;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.TrainingCamp;

namespace JmxVsro.GameServer.Social.TrainingCamps;

// The exp buffs of the members (the save-up buff of slot 0 and the donor buffs of the slots 1 ..)
// and the camp part of a player's login and logout.
public sealed partial class TrainingCampManager
{
    /// <summary>
    /// The save of a buff record: an AQ_TrainingCampQuery of the kind (1 the save-up buff, 2 a
    /// donor buff) posted to the second overlap task. False when the init or the post fails
    /// (asserted, the job released, "Failed TO Post AQ_TrainingCamp!").
    /// </summary>
    internal bool PostBuffQuery(int nKind, uint dwCharID, uint dwDonorCharID, byte byBuffType, string description, int nRemainBuffPoint)
    {
        TrainingCampQueryJob? job = NewQueryJob();
        if (job.Init(nKind, dwCharID, dwDonorCharID, byBuffType, description, nRemainBuffPoint))
        {
            if (QueryPoster(job, 1))
                return true;
            job = null;     // PostJobToTask released it
        }
        Diagnostics.AssertFail("CTrainingCampManager: the buff query was not posted");
        job?.ReturnToPool();
        Diagnostics.Log(LogFlags.Warning, "Failed TO Post AQ_TrainingCamp!");
        return false;
    }

    /// <summary>
    /// sub_5E1870 (the save-up buff of a trainee): kind 0 turns it on (false when it is on), the
    /// others need it on and leave it on for 1 / 7, else off. Kind 1 or no member record: true.
    /// Else slot 0 (false without its record) takes the buff type (0: 1, 5 / 8 / 9: 0, 7: 2) and
    /// for types 0 / 1 the donor (the leader for 1), the start (now; 2000-01-01 when off) and 0
    /// points; the record is saved (kind 1, the old points as the description).
    /// </summary>
    public bool OnSaveUpBuffChanged(uint dwCharID, byte byKind)
    {
        if (FindCampByCharID(dwCharID) is not { } camp)
            return false;
        if (camp.FindMember(dwCharID) is not { IsTrainee: true } member)
            return false;
        uint dwOn;
        if (byKind == 0)
        {
            if (member.BuffType12 == 1)
                return false;
            dwOn = 1;
        }
        else
        {
            if (member.BuffType12 == 0)
                return false;
            dwOn = byKind is 1 or 7 ? 1u : 0u;
        }
        member.BuffType12 = dwOn;
        if (byKind == 1 || member.Record == null)
            return true;

        DBTimestamp start = dwOn == 1 ? DBTimestamp.FromDateTime(_game.LocalNow()) : PlayerTrainingCamp.EndedStart;
        if (member.Buffs.Count == 0 || member.Buffs[0].Record is not { } status)
            return false;
        byte byBuffType = 0;
        switch (byKind)
        {
            case 0:
                byBuffType = 1;
                break;
            case 5:
            case 8:
            case 9:
                byBuffType = 0;
                break;
            case 7:
                byBuffType = 2;
                break;
            default:
                Diagnostics.AssertFail("CTrainingCampManager::OnSaveUpBuffChanged: kind " + byKind);
                break;
        }
        InstanceTrainingCampMember? leader = camp.Leader;
        if (leader == null)
            Diagnostics.AssertFail("CTrainingCampManager::OnSaveUpBuffChanged: no leader");
        int nOldPoint = status.RemainBuffPoint;
        if (byBuffType is 0 or 1)
        {
            status.DonorCharID = byBuffType == 1 ? leader?.CharID ?? 0 : 0;
            status.StartingTime = start;
            status.RemainBuffPoint = 0;
        }
        status.BuffType = byBuffType;
        return PostBuffQuery(TrainingCampQueryJob.KindSaveUpBuff, dwCharID, 0, byKind,
                             nOldPoint.ToString(CultureInfo.InvariantCulture), -1);
    }

    /// <summary>
    /// sub_5E1B10 (a donor buff of a leader or trainee): 0 without a donor, camp, member record,
    /// for a mentor, a leader with more than 6 or a trainee with more than 2 donor buffs. Kind 0
    /// (a new buff) ends a trainee's save-up buff (kind 5: the player's UpdateSaveUpBuff or, without
    /// a player, OnSaveUpBuffChanged) and takes the donor's slot or a free one (type 4, started
    /// now); the other kinds the donor's slot (5 / 8 / 9 end it: type 3, 2000-01-01). Without the
    /// slot or its record 0 (logged). <paramref name="dwRemain"/> gets the minutes left (0 for an
    /// ended buff); the record is saved (kind 2, the value as the description and the points): 1,
    /// or 0 when that fails.
    /// </summary>
    public int UpdateExpBuff(PlayerCharacter? pc, uint dwCharID, byte byKind, int nValue, uint dwDonorCharID, out uint dwRemain)
    {
        dwRemain = 0;
        if (dwDonorCharID == 0)
            return 0;
        if (FindCampByCharID(dwCharID) is not { } camp)
            return 0;
        if (camp.FindMember(dwCharID) is not { } member || member.IsMentor)
            return 0;
        if (member.IsLeader && member.CountDonorBuffs() > 6)
            return 0;
        if (member.IsTrainee && member.CountDonorBuffs() > 2)
            return 0;
        if (member.Record == null)
            return 0;

        TrainingCampMemberBuffData? buff;
        if (byKind != 0)
        {
            buff = member.FindBuffByDonor(dwDonorCharID);
        }
        else
        {
            if (member.IsTrainee)
            {
                if (pc != null)
                    pc.UpdateSaveUpBuff(_game, TrainingCampBuffKind.Expired);
                else
                    OnSaveUpBuffChanged(dwCharID, TrainingCampBuffKind.Expired);
            }
            buff = member.FindBuffByDonor(dwDonorCharID) ?? member.FindFreeBuff();
        }
        if (buff == null)
        {
            Diagnostics.Log(LogFlags.Fatal, "pMember->GetExpBuffData( dwDonorCharID ) / NULL == pBuff");
            return 0;
        }
        if (buff.Record is not { } record)
        {
            Diagnostics.Log(LogFlags.Fatal, "pMember->GetExpBuffData( dwDonorCharID ) / NULL == pBuff->m_pBuffData");
            return 0;
        }

        DateTime now = _game.LocalNow();
        if (byKind == 0)
        {
            record.BuffType = 4;
            record.StartingTime = DBTimestamp.FromDateTime(now);
        }
        else if (TrainingCampBuffKind.IsWithoutDonor(byKind))
        {
            record.BuffType = 3;
            record.StartingTime = PlayerTrainingCamp.EndedStart;
        }
        dwRemain = (uint)PlayerTrainingCamp.MinutesLeft(record.StartingTime, now);
        if (TrainingCampBuffKind.IsWithoutDonor(byKind))
            dwRemain = 0;
        return PostBuffQuery(TrainingCampQueryJob.KindExpBuff, dwCharID, dwDonorCharID, byKind,
                             nValue.ToString(CultureInfo.InvariantCulture), nValue) ? 1 : 0;
    }

    /// <summary>TrainingCampManager_Sub5E1E50 (sub_5E1E50): UpdateExpBuff for the player's CharID; 0 without a player.</summary>
    public int UpdateExpBuffOfPC(PlayerCharacter? pc, int nKind, int nValue, uint dwDonorCharID, out uint dwRemain)
    {
        dwRemain = 0;
        if (pc == null)
            return 0;
        return UpdateExpBuff(pc, pc.CharID, (byte)nKind, nValue, dwDonorCharID, out dwRemain);
    }

    // -- the login and logout ---------------------------------------------------------------------

    /// <summary>
    /// The camp part of CGObjPC::OnTownGuardCreated (slot 391): the camp of the CharID takes the
    /// player (AttachPC), 0x3C81 {the camp (mask 0xFF)}; a leader's honor buffs are refreshed,
    /// the member's buffs reloaded. A member with a record: the donor buffs (-1: "Invalid Buff
    /// Count! (CharID:%d)") go out as 0xB483 {1, count (at most 255), {minutes left, donor,
    /// points} of each buff of type 4 with a donor} (an expired one ends with kind 5); a save-up
    /// buff on (BuffType12 1) goes out as UpdateSaveUpBuff 1 (minutes left) or 7.
    /// False (the original returns 0 from the slot: the entry ends there) for an on save-up buff
    /// without its slot 0 record. True otherwise.
    /// </summary>
    public bool OnPlayerLogin(PlayerCharacter pc)
    {
        if (FindCampByCharID(pc.CharID) is not { } camp)
            return true;
        camp.AttachPC(pc);
        if (pc.AllocClientMsg(TrainingCampOpcodes.LoginInfo) is { } info)
        {
            camp.WriteToMsg(info, 0xFF);
            pc.SendClientMsg(info);
        }
        if (camp.IsMemberLeader(pc.CharID))
            camp.RefreshLeaderHonorBuffs();
        camp.ReloadMemberBuffs(pc.CharID);
        if (camp.FindMember(pc.CharID) is not { Record: not null } member)
            return true;

        DateTime now = _game.LocalNow();
        int nCount = member.CountDonorBuffs();
        if (nCount == -1)
        {
            Diagnostics.Log(LogFlags.Fatal, $"Invalid Buff Count! (CharID:{(int)pc.CharID})");
        }
        else if (nCount > 0)
        {
            if (nCount > 255)
                nCount = 255;
            Msg? msg = pc.AllocClientMsg(TrainingCampOpcodes.ExpBuffAck);
            msg?.WriteByte(1).WriteByte((byte)nCount);
            int nWritten = 0;
            for (int i = 1; i < member.Buffs.Count; ++i)
            {
                if (member.Buffs[i].Record is not { BuffType: 4 } record || record.DonorCharID == 0)
                    continue;
                int nLeft = PlayerTrainingCamp.MinutesLeft(record.StartingTime, now);
                msg?.WriteInt32(nLeft).WriteInt32(record.DonorCharID).WriteInt32(record.RemainBuffPoint);
                if (nLeft <= 0)
                    pc.UpdateTrainingCampExpBuff(_game, TrainingCampBuffKind.Expired, 0, (uint)record.DonorCharID);
                if (nCount == ++nWritten)
                    break;
            }
            if (msg != null)
                pc.SendClientMsg(msg);
        }

        if (member.BuffType12 == 1)
        {
            if (member.Buffs.Count == 0 || member.GetSaveUpBuff().Record is not { } saveUp)
                return false;
            int nLeft = PlayerTrainingCamp.MinutesLeft(saveUp.StartingTime, now);
            pc.UpdateSaveUpBuff(_game, nLeft > 0 ? TrainingCampBuffKind.StayOn : TrainingCampBuffKind.StayOnExpired);
        }
        return true;
    }

    /// <summary>
    /// The camp part of CGObjPC::LeaveWorldMembers: the buffs are told and saved (forced), the
    /// member loses its player (TrainingCampSub5DEE80) and the player its camp.
    /// </summary>
    public void OnPlayerLeave(PlayerCharacter pc)
    {
        pc.NotifyTrainingCampExpBuff(_game, true);
        pc.NotifyTrainingCampBuffs(_game, true);
        if (pc.TrainingCamp?.FindMember(pc.CharID) is { } member)
            member.User = null;
        pc.TrainingCamp = null;
    }

    /// <summary>GameMsg_7C85_MentorExpBuff (sub_4185A0): {name, donor, value}; the player of the name gets the donor buff (kind 0).</summary>
    public void OnMentorExpBuff(Msg msg)
    {
        string name = msg.ReadString();
        uint dwFirst = msg.ReadUInt32();
        uint dwSecond = msg.ReadUInt32();
        if (_game.FindPlayerByName(name) is { } pc)
            pc.UpdateTrainingCampExpBuff(_game, TrainingCampBuffKind.On, dwSecond, dwFirst);
    }
}
