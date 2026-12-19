using OpenVSRO.ServerCommon.Guilds;
using OpenVSRO.ServerCommon.Records;
using OpenVSRO.ShardManager.Protocol;
using OpenVSRO.ShardManager.Transactions;
using OpenVSRO.ShardManager.Users;
using OpenVSRO.ShardManager.Votes;

namespace OpenVSRO.ShardManager.Guilds;

// The member operations of CGuild (Guild.cpp).
public sealed partial class Guild
{
    /// <summary>The update group of a member's GP donation.</summary>
    private const int MemberGroupDonation = 2;
    /// <summary>The update group of a member's permission.</summary>
    private const int MemberGroupPermission = 5;
    /// <summary>The update group of a member's nickname.</summary>
    private const int MemberGroupNickname = 9;

    /// <summary>
    /// CGuild::RefreshMemberStatus (0x435fc0): type 1 stores the member's level (the procedure on
    /// the DB, the record without update), type 2 logs the member in (<paramref name="dwValue"/>
    /// 0, the user) or out (1: a held guild lock is released with 0x38F5 subtype 36 state 2).
    /// The change goes to the game servers (0x38F5 subtype 6) in every case.
    /// </summary>
    public void RefreshMemberStatus(uint dwCharID, byte bType, uint dwValue, User? user)
    {
        if (bType == 1)
        {
            GuildMember? member = FindMember(dwCharID);
            if (member != null)
            {
                Sql.ExecDirectWithReturnValue(GuildSql.RefreshMemberStatus(GetID(), dwCharID, dwValue), false, out _);
                member.Record!.CharLevel = (byte)dwValue;
            }
        }
        else if (bType == 2)
        {
            GuildMember? member = FindMember(dwCharID);
            if (member != null)
            {
                if (dwValue == 0)
                {
                    if (user == null)
                        Diagnostics.AssertFail("CGuild::RefreshMemberStatus: no user");
                    member.User = user;
                }
                else if (dwValue == 1)
                {
                    if (LockMember == member)
                    {
                        ResetLockMember();
                        Manager.SendMemberOnlineState(GetID(), dwCharID, 2);
                    }
                    member.User = null;
                }
            }
        }
        Manager.Broadcast(GuildMessages.MemberStatus(GetID(), dwCharID, bType, dwValue));
    }

    /// <summary>
    /// CGuild::OnMemberMsgRelay (0x435e10): {BYTE type, from, text} to the game servers (0x38F5
    /// subtype 7); asserts without a record.
    /// </summary>
    public void OnMemberMsgRelay(Msg msg)
    {
        if (Record == null)
        {
            Diagnostics.AssertFail("CGuild::OnMemberMsgRelay: no record");
            return;
        }
        byte byType = msg.ReadByte();
        string from = msg.ReadString();
        string text = msg.ReadString();
        Manager.Broadcast(GuildMessages.MemberRelay((uint)Record.ID, byType, from, text));
    }

    /// <summary>
    /// CGuild::DBDeleteMember (0x4361a0): _GUILD_DELMEMBER unless <paramref name="bReason"/> is 3
    /// (the character is deleted for good); the member leaves the guild and its user loses the
    /// guild ID. The master cannot leave.
    /// </summary>
    public ushort DBDeleteMember(uint dwGuildID, uint dwCharID, byte bReason)
    {
        if (dwGuildID == 0 || dwCharID == 0)
            return GuildResults.Argument;
        GuildMember? member = FindMember(dwCharID);
        if (member == null)
            return GuildResults.MemberNotFound;
        if (member.IsMaster)
            return GuildResults.MasterCannotLeave;
        if (bReason != 3)
        {
            if (!Sql.ExecProcedure(GuildSql.DeleteMember(dwGuildID, dwCharID), out int nResult))
                return GuildResults.Failed;
            if (nResult <= 0)
            {
                if (nResult is -1 or -1001)
                    return GuildResults.MemberNotFound;
                if (nResult == -1000)
                    return GuildResults.GuildNotFound;
                return GuildResults.Failed;
            }
        }
        if (UserOf(member) is { } user)
            user.GuildID = 0;
        Members.Remove(dwCharID);
        PooledObject.FreePtr(ref member);
        return GuildResults.Ok;
    }

    /// <summary>
    /// CGuild::DonateGP (0x436470): the gathered SP of the guild (group 3) and the member's
    /// donation (group 2) grow by <paramref name="nAmount"/>; a failed second update restores both.
    /// </summary>
    public ushort DonateGP(int nAmount, uint dwCharID)
    {
        if (nAmount <= 0)
            return GuildResults.Failed;
        if (Record == null)
            return GuildResults.NoRecord;
        if (Record.ID == 0)
            return GuildResults.Failed;
        GuildMember? member = FindMember(dwCharID);
        if (member == null)
            return GuildResults.MemberNotFound;
        InstanceGuildMember? memberRecord = member.Record;
        if (memberRecord == null || Record.Lvl > 5 || Record.GatheredSP > int.MaxValue - nAmount ||
            memberRecord.GP_Donation > int.MaxValue - nAmount)
        {
            return GuildResults.Failed;
        }
        int nPrevious = Record.GatheredSP;
        Record.GatheredSP = nPrevious + nAmount;
        if (Sql.ExecRecordUpdate(Record, GroupGatheredSP) != 1)
        {
            Record.GatheredSP = nPrevious;
            return GuildResults.Failed;
        }
        int nDonated = memberRecord.GP_Donation;
        memberRecord.GP_Donation = nDonated + nAmount;
        if (Sql.ExecRecordUpdate(memberRecord, MemberGroupDonation) != 1)
        {
            memberRecord.GP_Donation = nDonated;
            Record.GatheredSP = nPrevious;
            if (Sql.ExecRecordUpdate(Record, GroupGatheredSP) != 1)
                Log.Printf(LogFlags.FatalToFile, $"Failed to restore guild {GetID()} GP after donation by {dwCharID}");
            return GuildResults.Failed;
        }
        return GuildResults.Ok;
    }

    /// <summary>
    /// CGuild::DelegateMaster (0x436bd0): _Guild_Delegate_Master, then the records: the old
    /// master class 10, authority 0, permission 0; the new one class 0, authority 1, permission -1.
    /// </summary>
    public ushort DelegateMaster(InstanceGuildMember? newMaster, InstanceGuildMember? oldMaster)
    {
        if (Record == null || oldMaster == null || newMaster == null)
            return GuildResults.Failed;
        if (!Sql.ExecProcedure(GuildSql.DelegateMaster(GetID(), oldMaster.CharID, newMaster.CharID), out int nResult))
            return GuildResults.Failed;
        if (nResult <= 0)
        {
            if (nResult != -2)
                Diagnostics.AssertFail("CGuild::DelegateMaster: result " + nResult);
            return GuildResults.Failed;
        }
        if (oldMaster.MemberClass != 0)
            Diagnostics.AssertFail("CGuild::DelegateMaster: old master class");
        if (newMaster.MemberClass == 0)
            Diagnostics.AssertFail("CGuild::DelegateMaster: new master class");
        oldMaster.MemberClass = 10;
        newMaster.MemberClass = 0;
        oldMaster.SiegeAuthority = 0;
        newMaster.SiegeAuthority = 1;
        oldMaster.Permission = 0;
        newMaster.Permission = -1;
        MasterRecord = newMaster;
        return GuildResults.Ok;
    }

    /// <summary>
    /// CGuild::UpdateMemberPermissions (0x436ce0): every member of the list must exist; each
    /// changed permission is saved (group 5). On a failed save the permission is restored and the
    /// entries saved before it go to the game servers (0x38F5 subtype 20).
    /// </summary>
    public ushort UpdateMemberPermissions(IReadOnlyList<(uint CharID, uint Permission)> permissions)
    {
        if (Record == null)
            return GuildResults.Failed;
        foreach ((uint dwCharID, _) in permissions)
        {
            if (FindMember(dwCharID)?.Record == null)
                return GuildResults.MemberNotFound;
        }
        for (int i = 0; i < permissions.Count; ++i)
        {
            InstanceGuildMember record = FindMember(permissions[i].CharID)!.Record!;
            int nPrevious = record.Permission;
            if (nPrevious == (int)permissions[i].Permission)
                continue;
            record.Permission = (int)permissions[i].Permission;
            if (Sql.ExecRecordUpdate(record, MemberGroupPermission) != 1)
            {
                record.Permission = nPrevious;
                if (i != 0)
                    Manager.SendPermissionsUpdated(permissions.Take(i).ToList(), GetID());
                return GuildResults.Failed;
            }
        }
        return GuildResults.Ok;
    }

    /// <summary>
    /// CGuild::DBIsMasterCandidates (0x436ea0): the candidates of a master vote: every online
    /// member, and every offline member that _Guild_Is_Master_Candidators accepts (1) except the
    /// master. A running vote of the kind, a failing statement or no / more than 255 candidates
    /// fail; otherwise the vote becomes a candidate vote of the guild.
    /// </summary>
    public ushort DBIsMasterCandidates(Vote vote)
    {
        if (Record == null)
            return GuildResults.Failed;
        if (HasMasterCandidate(vote.Kind))
            return GuildResults.VoteRunning;
        foreach (GuildMember member in Members.Values)
        {
            uint dwCharID = member.CharID;
            if (member.User != null)
            {
                vote.AddChoice(dwCharID);
                continue;
            }
            if (!Sql.ExecProcedure(GuildSql.IsMasterCandidate(dwCharID), out int nResult) || nResult == -1000)
                return GuildResults.Failed;
            if (nResult == 0)
                continue;
            if (nResult != 1)
                return GuildResults.Failed;
            if (MasterRecord!.CharID != (int)dwCharID)
                vote.AddChoice(dwCharID);
        }
        // The candidate count is one byte in the vote-start message.
        if (vote.Choices.Count == 0 || vote.Choices.Count > 0xFF)
            return GuildResults.Failed;
        PushCandidate(vote);
        return GuildResults.Ok;
    }

    /// <summary>
    /// CGuild::MemberRename (0x4372c0, CCharacter::ApplyRename): the member's name in the record
    /// (no update: the rename procedure changed the table) and 0x38F5 subtype 34.
    /// </summary>
    public ushort MemberRename(uint dwCharID, string name)
    {
        if (Record == null)
            return GuildResults.Failed;
        if (!Members.TryGetValue(dwCharID, out GuildMember? member))
            return GuildResults.MemberNotFound;
        member.Record!.CharName = name;
        member.Record.ClearAllDirty();
        Manager.SendMemberRenamed(name, GetID(), dwCharID);
        return GuildResults.Ok;
    }

    /// <summary>
    /// CGuild::SetMemberOnline (0x4373e0, misnamed): type 1 takes the guild lock (members with
    /// permission 8, guilds of level 2 and above), type 2 releases it.
    /// </summary>
    public ushort SetMemberOnline(uint dwCharID, byte bType)
    {
        if (Record == null)
            return GuildResults.Failed;
        if (!Members.ContainsKey(dwCharID))
            return GuildResults.MemberNotFound;
        if (GetLevel() < 2)
            return GuildResults.LevelTooLow;
        if (bType == 1)
        {
            if (LockMember != null)
                return (ushort)((LockMember.CharID != dwCharID ? 1 : 0) + GuildResults.LockHeldBySelf);
            if (!MemberHasPermission8(dwCharID))
                return GuildResults.NotMaster;
            SetLockMember(dwCharID);
            return GuildResults.Ok;
        }
        if (bType == 2)
        {
            if (LockMember != null && LockMember.CharID == dwCharID)
            {
                ResetLockMember();
                return GuildResults.Ok;
            }
            return GuildResults.LockNotHeld;
        }
        return GuildResults.Argument;
    }

    /// <summary>
    /// CGuild::DBUpdateMember (0x437510): the member's nickname (group 9); a failed update
    /// restores the nickname and the dirty bit.
    /// </summary>
    public ushort DBUpdateMember(uint dwCharID, string nickname)
    {
        if (Record == null)
            return GuildResults.Failed;
        if (!Members.TryGetValue(dwCharID, out GuildMember? member))
            return GuildResults.MemberNotFound;
        if (Table(ServerCommon.Db.ShardTableSlot.GuildMember) == null)
            return GuildResults.Failed;
        InstanceGuildMember? record = member.Record;
        if (record == null)
            return GuildResults.Failed;
        bool bWasDirty = record.IsDirty(MemberGroupNickname);
        string oldNickname = record.Nickname;
        member.SetNickname(nickname);
        if (Sql.ExecRecordUpdate(record, MemberGroupNickname) != 1)
        {
            record.Nickname = oldNickname;
            RestoreDirtyGroup(record, MemberGroupNickname, bWasDirty);
            return GuildResults.Failed;
        }
        return GuildResults.Ok;
    }

    /// <summary>
    /// CGuild::BroadcastToOnlineMembers (0x437e70): the online members (found by name) become
    /// participants of the transaction; members whose record says guild master are left out.
    /// </summary>
    public void BroadcastToOnlineMembers(Transaction transaction)
    {
        foreach (GuildMember member in Members.Values)
        {
            if (member.Record != null && !member.IsMaster)
            {
                User? user = services.Users.FindUserByCharName(member.Record.CharName);
                if (user != null)
                    transaction.AddParticipantJID(user.JID);
            }
        }
    }

    /// <summary>RestoreDirtyGroup (Guild.cpp): BuildUpdate clears the group before the statement has succeeded.</summary>
    private static void RestoreDirtyGroup(OpenVSRO.BSLib.DB.DBRecord record, int nGroup, bool bWasDirty)
    {
        if (bWasDirty)
            record.MarkDirty(nGroup);
        else
            record.ClearDirty(nGroup);
    }
}
