using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Social.Votes;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Guilds;
using JmxVsro.ServerCommon.Records;

namespace JmxVsro.GameServer.Social.Guilds;

// CGuild (Guild.cpp): the notices to the members and the changes the shard manager reports.
public sealed partial class Guild
{
    /// <summary>A copy of a message (AllocMsg + SetOpcode + CopyPayloadFrom).</summary>
    internal static Msg CopyMsg(Msg msg)
    {
        Msg copy = new(msg.Opcode);
        copy.WriteBytes(msg.PayloadSpan);
        return copy;
    }

    /// <summary>
    /// CGuild::BroadcastToLocalMember (0x5C4260): the message to the client of every online member
    /// except <paramref name="dwExceptCharID"/> (0: nobody); a player without a client logs "CGuild::
    /// BroadcastToLocalMember() - Cant get client context from PC!!!" (0x2000001). It is sent when
    /// there is at least one client; the message is marked read.
    /// </summary>
    /// <remarks>Deviation: the static agent message 0xCECF60 is the game map's multicast (as the party's).</remarks>
    public bool BroadcastToLocalMember(Game game, Msg msg, uint dwExceptCharID)
    {
        Net.AgentMulticast? multicast = game.Map?.Multicast;
        multicast?.Reset();
        int nCount = 0;
        foreach (GuildMember member in Members.Values)
        {
            if (MemberPC(member) is not { } pc)
                continue;
            if (dwExceptCharID != 0 && member.CharID == dwExceptCharID)
                continue;
            if (pc.Client is { } client)
            {
                multicast?.AddTarget(client);
                ++nCount;
            }
            else
            {
                Diagnostics.Log(LogFlags.FatalToFile, "CGuild::BroadcastToLocalMember() - Cant get client context from PC!!!");
            }
        }
        if (nCount > 0)
            multicast?.Send(msg);
        msg.SkipRemaining();
        return true;
    }

    /// <summary>CGuild::BroadcastToMemberRegions (sub_5C4350): a copy through the region of every online member.</summary>
    public void BroadcastToMemberRegions(Msg msg)
    {
        foreach (GuildMember member in Members.Values)
        {
            if (MemberPC(member) is { } pc)
                pc.SendToBlock(CopyMsg(msg));
        }
        msg.SkipRemaining();
    }

    /// <summary>A notice 0x38F5 of <paramref name="byKind"/>.</summary>
    internal static Msg NewNotify(byte byKind)
    {
        Msg msg = new(GuildOpcodes.Notify);
        msg.WriteByte(byKind);
        return msg;
    }

    /// <summary>
    /// CGuild::OnVoteNotify (sub_5C4FA0): 0x3908 {kind, ...} to the members: 1 the vote becomes a
    /// candidate (its info); 3 it ends {ID, flag, [value with flag 1]}; 5 {ID, value}. Another kind
    /// asserts.
    /// </summary>
    public bool OnVoteNotify(Game game, Vote vote, byte byKind, byte byFlag, uint dwValue)
    {
        Msg msg = new(GuildOpcodes.VoteNotify);
        msg.WriteByte(byKind);
        switch (byKind)
        {
            case 1:
                PushCandidate(vote);
                vote.WriteInfo(msg);
                return BroadcastToLocalMember(game, msg, 0);
            case 3:
                RemoveMasterCandidate(vote.ID);
                msg.WriteUInt32(vote.ID);
                msg.WriteByte(byFlag);
                if (byFlag == 1)
                    msg.WriteUInt32(dwValue);
                return BroadcastToLocalMember(game, msg, 0);
            case 5:
                msg.WriteUInt32(vote.ID);
                msg.WriteUInt32(vote.Value);
                return BroadcastToLocalMember(game, msg, 0);
            default:
                Diagnostics.AssertFail("CGuild::OnVoteNotify: kind " + byKind);
                return false;
        }
    }

    /// <summary>CGuild::vf09 NotifyAllyInfo (0x5C4490): {14, mask, the ally's info of the mask} to the members.</summary>
    public bool NotifyAllyInfo(Game game, GuildCommon ally, byte byMask)
    {
        Msg msg = NewNotify(GuildNotify.AllyInfo);
        msg.WriteByte(byMask);
        ally.WriteInfo(msg, byMask);
        return BroadcastToLocalMember(game, msg, 0);
    }

    /// <summary>
    /// CGuild::vf10 OnMasterChanged (0x5C4DC0): a new master whose permission has bit 0x10000000
    /// gets {22, member count - 2, 0x10, (CharID, permission) of every other member} through his
    /// player, unless there is an old master and at most two members. Fewer than two members
    /// assert and go on.
    /// </summary>
    public void OnMasterChanged(GuildMember? newMaster, GuildMember? oldMaster)
    {
        if (newMaster == null)
        {
            Diagnostics.AssertFail("CGuild::OnMasterChanged: no new master");
            return;
        }
        if ((newMaster.Record!.Permission & 0x10000000) == 0)
            return;
        if (Members.Count < 2)
            Diagnostics.AssertFail("CGuild::OnMasterChanged: members");
        if (oldMaster != null && Members.Count <= 2)
            return;
        if (MemberPC(newMaster) is not { } pc || pc.AllocClientMsg(GuildOpcodes.Notify) is not { } msg)
            return;
        msg.WriteByte(GuildNotify.MemberList);
        msg.WriteByte((byte)(Members.Count - 2));
        msg.WriteByte(GuildNotify.MemberPermission);
        foreach (GuildMember member in Members.Values)
        {
            if (member == newMaster || member == oldMaster)
                continue;
            msg.WriteUInt32(member.CharID);
            msg.WriteInt32(member.Record!.Permission);
        }
        pc.SendClientMsg(msg);
    }

    /// <summary>
    /// CGuild::OnDisbanded (sub_5C3D80): {1} to the members (hostile guilds left assert), then
    /// for every member the log row 63 (master flag); an online member leaves the guild and
    /// 0x3100 {game ID} goes to his region.
    /// </summary>
    public void OnDisbanded(Game game)
    {
        BroadcastToLocalMember(game, NewNotify(GuildNotify.Disbanded), 0);
        if ((byte)Hostile.Count != 0)
            Diagnostics.AssertFail("CGuild::OnDisbanded: hostile guilds");
        foreach (GuildMember member in Members.Values)
        {
            game.Services.Log.LogCharByID(null, member.CharID, 63, member.IsMaster ? 1u : 0u, 0);
            if (MemberPC(member) is { } pc)
            {
                pc.SetGuild(null);
                Msg left = new(GuildOpcodes.LeftRegion);
                left.WriteUInt32(pc.GameID);
                pc.SendToBlock(left);
            }
        }
    }

    /// <summary>
    /// CGuild::AddMemberAndNotify (sub_5C4070): the member (state 1) and {2, member} to the other
    /// members; the alliance hears of the member count (8).
    /// </summary>
    public void AddMemberAndNotify(Game game, InstanceGuildMember record)
    {
        AddMember(1, record, null);
        GuildMember member = FindMember((uint)record.CharID)!;
        Msg msg = NewNotify(GuildNotify.MemberJoined);
        member.WriteToMsg(msg);
        BroadcastToLocalMember(game, msg, (uint)record.CharID);
        if (game.Guilds.FindAlliance(AllianceIDChecked) is GuildAlliance alliance)
            alliance.NotifyGuildInfo(game, this, 8);
    }

    /// <summary>
    /// CGuild::OnDonateGP (sub_5C4110): the GP goes to the guild and the member's donation;
    /// {5, 8, gathered SP} and {6, CharID, 8, donation} to the members.
    /// </summary>
    public void OnDonateGP(Game game, int nGP, uint dwCharID)
    {
        if (FindMember(dwCharID) is not { } member)
            return;
        Record!.GatheredSP += nGP;
        member.Record!.GP_Donation += nGP;
        Msg msg = NewNotify(GuildNotify.GuildInfo);
        msg.WriteByte(GuildNotify.InfoGatheredSP);
        msg.WriteInt32(Record.GatheredSP);
        BroadcastToLocalMember(game, msg, 0);
        Msg memberMsg = NewNotify(GuildNotify.MemberInfo);
        memberMsg.WriteUInt32(dwCharID);
        memberMsg.WriteByte(GuildNotify.MemberDonation);
        memberMsg.WriteInt32(member.Record.GP_Donation);
        BroadcastToLocalMember(game, memberMsg, 0);
    }

    /// <summary>CGuild::NotifyAllyJoined (sub_5C44F0): {13, the ally's info 0xFF} to the members.</summary>
    public void NotifyAllyJoined(Game game, Guild ally)
    {
        Msg msg = NewNotify(GuildNotify.AllyJoined);
        ally.WriteInfo(msg, 0xFF);
        BroadcastToLocalMember(game, msg, 0);
    }

    /// <summary>CGuild::SetAlliance (sub_5C4550): the alliance of the record and 0x3102 {the alliance} to the members.</summary>
    public void SetAlliance(Game game, GuildAlliance alliance)
    {
        Record!.Alliance = alliance.Record!.ID;
        Msg msg = new(GuildOpcodes.AllianceInfo);
        alliance.WriteToMsg(game, msg);
        BroadcastToLocalMember(game, msg, 0);
    }

    /// <summary>
    /// CGuild::OnAllianceGuildRemoved (sub_5C45B0): the guild itself leaves its alliance; {18,
    /// reason, guild ID} to the members.
    /// </summary>
    public void OnAllianceGuildRemoved(Game game, uint dwGuildID, byte byReason)
    {
        if (Record == null)
            return;
        if (dwGuildID == GetID())
            Record.Alliance = 0;
        Msg msg = NewNotify(GuildNotify.AllianceLeft);
        msg.WriteByte(byReason);
        msg.WriteUInt32(dwGuildID);
        BroadcastToLocalMember(game, msg, 0);
    }

    /// <summary>CGuild::OnAllianceDisbanded (sub_5C4650): the alliance is cleared; {18, 3} to the members.</summary>
    public void OnAllianceDisbanded(Game game)
    {
        if (Record == null || Record.Alliance == 0)
        {
            Diagnostics.AssertFail("CGuild::OnAllianceDisbanded: no alliance");
            return;
        }
        Record.Alliance = 0;
        Msg msg = NewNotify(GuildNotify.AllianceLeft);
        msg.WriteByte(3);
        BroadcastToLocalMember(game, msg, 0);
    }

    /// <summary>
    /// CGuild::ChangeMaster (sub_5C46E0): the new master gets class 0, permission -1 and siege
    /// authority 1; the old one class 10, permission 0 and authority 0; {22, 2, 0x54, (new, 0,
    /// permission, 1), (old, 10, permission, 0)} to the members, then <see cref="OnMasterChanged"/>.
    /// </summary>
    public void ChangeMaster(Game game, uint dwNewMasterID, uint dwOldMasterID)
    {
        if (Record == null)
            return;
        GuildMember? newMaster = FindMember(dwNewMasterID);
        GuildMember? oldMaster = FindMember(dwOldMasterID);
        if (newMaster == null || oldMaster == null)
        {
            Diagnostics.AssertFail("CGuild::ChangeMaster: member");
            return;
        }
        MasterRecord = newMaster.Record;
        newMaster.Record!.MemberClass = PlayerGuild.MasterClass;
        newMaster.Record.Permission = -1;
        oldMaster.Record!.MemberClass = PlayerGuild.DefaultClass;
        oldMaster.Record.Permission = 0;
        oldMaster.Record.SiegeAuthority = 0;
        newMaster.Record.SiegeAuthority = 1;

        Msg msg = NewNotify(GuildNotify.MemberList);
        msg.WriteByte(2);
        msg.WriteByte(GuildNotify.MemberClass | GuildNotify.MemberPermission | GuildNotify.MemberSiegeAuthority);
        msg.WriteUInt32(dwNewMasterID);
        msg.WriteByte(PlayerGuild.MasterClass);
        msg.WriteInt32(newMaster.Record.Permission);
        msg.WriteByte(1);
        msg.WriteUInt32(dwOldMasterID);
        msg.WriteByte(PlayerGuild.DefaultClass);
        msg.WriteInt32(oldMaster.Record.Permission);
        msg.WriteByte(0);
        BroadcastToLocalMember(game, msg, 0);
        OnMasterChanged(newMaster, oldMaster);
    }

    /// <summary>CGuild::SetGatheredSP (sub_5C4910): the gathered SP and {5, 8, gathered SP} to the members.</summary>
    public void SetGatheredSP(Game game, int nGP)
    {
        Record!.GatheredSP = nGP;
        Msg msg = NewNotify(GuildNotify.GuildInfo);
        msg.WriteByte(GuildNotify.InfoGatheredSP);
        msg.WriteInt32(Record.GatheredSP);
        BroadcastToLocalMember(game, msg, 0);
    }

    /// <summary>
    /// CGuild::CanApplyPermissions (sub_5C49A0): after the changes at most 12 members
    /// (<see cref="PlayerGuild.MaxLockableMembers"/>) hold the lockable permission (4).
    /// </summary>
    public bool CanApplyPermissions(IReadOnlyList<(uint CharID, uint Permission)> changes)
    {
        HashSet<uint> lockable = [];
        foreach (uint dwCharID in Members.Keys)
        {
            if (HasPermission(dwCharID, this, PlayerGuild.PermissionLockable))
                lockable.Add(dwCharID);
        }
        foreach ((uint dwCharID, uint dwPermission) in changes)
        {
            if (!lockable.Contains(dwCharID))
            {
                if ((dwPermission & PlayerGuild.PermissionLockable) != 0)
                    lockable.Add(dwCharID);
            }
            else if ((dwPermission & PlayerGuild.PermissionLockable) == 0)
            {
                lockable.Remove(dwCharID);
            }
        }
        return lockable.Count <= PlayerGuild.MaxLockableMembers;
    }

    /// <summary>
    /// CGuild::ApplyPermissions (sub_5C4BB0): the permissions of the members still in the guild;
    /// each online one gets {6, CharID, 0x10, permission}, the online master the list {22, count,
    /// 0x10, (CharID, permission)...} at the end. Nothing without a record, a master record, with
    /// more than 255 changes or no member left; a master without member entry asserts.
    /// </summary>
    public void ApplyPermissions(IReadOnlyList<(uint CharID, uint Permission)> changes)
    {
        if (Record == null || MasterRecord == null || changes.Count > 255)
            return;
        if (FindMember((uint)MasterRecord.CharID) is not { } master)
        {
            Diagnostics.AssertFail("CGuild::ApplyPermissions: no master");
            return;
        }
        List<GuildMember?> members = [];
        byte byCount = 0;
        foreach ((uint dwCharID, _) in changes)
        {
            GuildMember? member = FindMember(dwCharID);
            members.Add(member);
            if (member?.Record != null)
                ++byCount;
        }
        if (byCount == 0)
            return;
        PlayerCharacter? masterPC = MemberPC(master);
        Msg? list = masterPC?.AllocClientMsg(GuildOpcodes.Notify);
        if (list != null)
        {
            list.WriteByte(GuildNotify.MemberList);
            list.WriteByte(byCount);
            list.WriteByte(GuildNotify.MemberPermission);
        }
        for (int i = 0; i < changes.Count; ++i)
        {
            GuildMember? member = members[i];
            if (member?.Record == null)
                continue;
            (uint dwCharID, uint dwPermission) = changes[i];
            member.Record.Permission = unchecked((int)dwPermission);
            if (list != null)
            {
                list.WriteUInt32(dwCharID);
                list.WriteUInt32(dwPermission);
            }
            if (MemberPC(member) is { } pc && pc.AllocClientMsg(GuildOpcodes.Notify) is { } msg)
            {
                msg.WriteByte(GuildNotify.MemberInfo);
                msg.WriteUInt32(dwCharID);
                msg.WriteByte(GuildNotify.MemberPermission);
                msg.WriteUInt32(dwPermission);
                pc.SendClientMsg(msg);
            }
        }
        if (list != null)
            masterPC!.SendClientMsg(list);
    }

    /// <summary>CGuild::AddBooty (sub_5C4F20).</summary>
    public void AddBooty(int nAmount) => Record!.Booty += nAmount;

    /// <summary>CGuild::SubBooty (sub_5C4F60).</summary>
    public void SubBooty(int nAmount) => Record!.Booty -= nAmount;

    /// <summary>CGuild::NotifyAllyRenamed (sub_5C5490): the ally's name (mask 1) to the members.</summary>
    public void NotifyAllyRenamed(Game game, Guild ally) => NotifyAllyInfo(game, ally, 1);

    /// <summary>CGuild::NotifyHostileRenamed (sub_5C54B0): {35, guild ID, name} to the members.</summary>
    public void NotifyHostileRenamed(Game game, string name, uint dwGuildID)
    {
        Msg msg = NewNotify(GuildNotify.HostileRenamed);
        msg.WriteUInt32(dwGuildID);
        msg.WriteString(name);
        BroadcastToLocalMember(game, msg, 0);
    }

    /// <summary>
    /// CGuild::OnLockChanged (sub_5C5510): 1 locks the guild chest for the member; 2 releases the
    /// lock of the member (the original also clears the guild chest copy and its gold of his
    /// player).
    /// </summary>
    /// <remarks>Not ported yet: the player's guild chest copy (the guild storage, see <see cref="PlayerGuild.NoteStorage"/>).</remarks>
    public void OnLockChanged(byte byKind, uint dwCharID)
    {
        switch (byKind)
        {
            case 1:
                SetLockMember(dwCharID);
                break;
            case 2:
                if (LockMember != null && LockMember.CharID == dwCharID)
                {
                    if (MemberPC(LockMember) != null)
                        PlayerGuild.NoteStorage();
                    ResetLockMember();
                }
                break;
        }
    }

    /// <summary>CGuild::SetCurCrestRev (sub_5C5590): 0 also clears the last revision; no record asserts.</summary>
    public void SetCurCrestRev(int nCrestRev)
    {
        if (Record == null)
        {
            Diagnostics.AssertFail("CGuild::SetCurCrestRev: no record");
            return;
        }
        Record.CurCrestRev = nCrestRev;
        if (nCrestRev == 0)
            Record.LastCrestRev = 0;
    }

    /// <summary>CGuild::SetMercenaryAttr (sub_5C5600): the attribute and the GP; {5, 0x48, the record fields 0x48} to the members.</summary>
    public void SetMercenaryAttr(Game game, int nGP, byte byAttr)
    {
        Record!.MercenaryAttr = byAttr;
        Record.GatheredSP = nGP;
        const byte byMask = 0x48;
        Msg msg = NewNotify(GuildNotify.GuildInfo);
        msg.WriteByte(byMask);
        Record.WriteToMsg(msg, byMask);
        BroadcastToLocalMember(game, msg, 0);
    }

    /// <summary>
    /// SendSiegeAuthorityToRegion: 0x3103 {guild ID, member name, authority} to the region of the
    /// member's player.
    /// </summary>
    private void SendSiegeAuthorityToRegion(GuildMember member, PlayerCharacter pc, byte byAuthority)
    {
        Msg msg = new(GuildOpcodes.SiegeAuthorityRegion);
        msg.WriteUInt32(GetID());
        msg.WriteString(member.Record!.CharName);
        msg.WriteByte(byAuthority);
        pc.SendToBlock(msg);
    }

    /// <summary>
    /// CGuild::SetSiegeAuthority (sub_5C57C0): {6, CharID, 0x40, authority} to the members and
    /// 0x3103 to the region of the online member.
    /// </summary>
    public void SetSiegeAuthority(Game game, uint dwCharID, byte byAuthority)
    {
        if (FindMember(dwCharID) is not { } member)
            return;
        member.SetSiegeAuthority(byAuthority);
        Msg msg = NewNotify(GuildNotify.MemberInfo);
        msg.WriteUInt32(dwCharID);
        msg.WriteByte(GuildNotify.MemberSiegeAuthority);
        msg.WriteByte(byAuthority);
        BroadcastToLocalMember(game, msg, 0);
        if (MemberPC(member) is { } pc)
            SendSiegeAuthorityToRegion(member, pc, byAuthority);
    }

    /// <summary>
    /// CGuild::ResetSiegeAuthorities (sub_5C58C0): the authorities 4, 8 and 16 become 0; {22,
    /// count, 0x40, (CharID, 0)...} to the members and 0x3103 to the region of each online one.
    /// </summary>
    public void ResetSiegeAuthorities(Game game)
    {
        List<uint> charIDs = [];
        foreach (GuildMember member in Members.Values)
        {
            byte byAuthority = member.GetSiegeAuthority();
            if (byAuthority == 4 || byAuthority == 8 || byAuthority == 16)
            {
                member.SetSiegeAuthority(0);
                charIDs.Add(member.CharID);
            }
        }
        Msg msg = NewNotify(GuildNotify.MemberList);
        msg.WriteByte((byte)charIDs.Count);
        msg.WriteByte(GuildNotify.MemberSiegeAuthority);
        foreach (uint dwCharID in charIDs)
        {
            msg.WriteUInt32(dwCharID);
            msg.WriteByte(0);
        }
        BroadcastToLocalMember(game, msg, 0);
        foreach (uint dwCharID in charIDs)
        {
            GuildMember? member = FindMember(dwCharID);
            if (member != null && MemberPC(member) is { } pc)
                SendSiegeAuthorityToRegion(member, pc, 0);
        }
    }

    /// <summary>CGuild::SetMemberName (sub_5C52E0): the member's name (not saved) and {6, CharID, 0x20, name} to the members; an unknown member asserts.</summary>
    public void SetMemberName(Game game, uint dwCharID, string name)
    {
        if (FindMember(dwCharID) is not { } member)
        {
            Diagnostics.AssertFail("CGuild::SetMemberName: member");
            return;
        }
        member.Record!.CharName = name;
        member.Record.ClearAllDirty();
        Msg msg = NewNotify(GuildNotify.MemberInfo);
        msg.WriteUInt32(dwCharID);
        msg.WriteByte(GuildNotify.MemberName);
        msg.WriteString(name);
        BroadcastToLocalMember(game, msg, 0);
    }

    /// <summary>
    /// CGuild::Rename (sub_5C50B0): the name (not saved); every member online by name sends his
    /// guild info, the alliance and the hostile guilds hear of the new name (a hostile guild not
    /// loaded is skipped).
    /// </summary>
    public void Rename(Game game, string name)
    {
        if (Record == null)
            return;
        Record.Name = name;
        Record.ClearAllDirty();
        foreach (GuildMember member in Members.Values)
        {
            PlayerCharacter? pc = game.FindPlayerByName(member.Record!.CharName);
            if (MemberPC(member) != pc)
                Diagnostics.AssertFail("CGuild::Rename: member player");
            pc?.SendGuildInfo(game);
        }
        if (Record.Alliance != 0 && game.Guilds.FindAlliance(AllianceIDChecked) is GuildAlliance alliance)
            alliance.NotifyGuildRenamed(game, this);
        foreach (GuildHostileEntry entry in Hostile.Values)
        {
            uint dwOther = unchecked((uint)entry.War.GetGuild((int)((entry.Side + 1) % 2)));
            if (game.Guilds.FindGuild(dwOther) is Guild other)
                other.NotifyHostileRenamed(game, name, GetID());
        }
    }

    /// <summary>
    /// CGuild::OnMemberValueChanged (sub_5C3B50): {CharID, kind, DWORD value}: 1 the level, 2 the
    /// state; {6, CharID, kind, BYTE value} to the members. 4 and 8 assert and send {6, CharID,
    /// kind}; another kind asserts.
    /// </summary>
    public void OnMemberValueChanged(Game game, Msg msg)
    {
        uint dwCharID = msg.ReadUInt32();
        if (FindMember(dwCharID) is not { } member)
            return;
        byte byKind = msg.ReadByte();
        uint dwValue = msg.ReadUInt32();
        Msg notify = NewNotify(GuildNotify.MemberInfo);
        notify.WriteUInt32(dwCharID);
        notify.WriteByte(byKind);
        switch (byKind)
        {
            case 1:
                member.Record!.CharLevel = (byte)dwValue;
                notify.WriteByte((byte)dwValue);
                BroadcastToLocalMember(game, notify, 0);
                break;
            case 2:
                member.State = dwValue;
                notify.WriteByte((byte)dwValue);
                BroadcastToLocalMember(game, notify, 0);
                break;
            case 4:
            case 8:
                Diagnostics.AssertFail("CGuild::OnMemberValueChanged: kind " + byKind);
                BroadcastToLocalMember(game, notify, 0);
                break;
            default:
                Diagnostics.AssertFail("CGuild::OnMemberValueChanged: kind " + byKind);
                break;
        }
    }

    /// <summary>
    /// CGuild::OnInfoChanged (sub_5C3C90): {mask, the record fields}; {5, mask, fields} to the
    /// members; the alliance hears of the name (2 -> 1) and the level (4 -> 2).
    /// </summary>
    public void OnInfoChanged(Game game, Msg msg)
    {
        byte byMask = msg.ReadByte();
        GuildRecords.ReadGuild(Record!, byMask, msg);
        Msg notify = NewNotify(GuildNotify.GuildInfo);
        notify.WriteByte(byMask);
        Record!.WriteToMsg(notify, byMask);
        BroadcastToLocalMember(game, notify, 0);
        byte byAllyMask = 0;
        if ((byMask & 2) != 0)
            byAllyMask = 1;
        if ((byMask & 4) != 0)
            byAllyMask |= 2;
        if (byAllyMask != 0 && game.Guilds.FindAlliance(AllianceIDChecked) is GuildAlliance alliance)
            alliance.NotifyGuildInfo(game, this, byAllyMask);
    }

    /// <summary>CGuild::SetMemberNickname (sub_5C5570).</summary>
    public void SetMemberNickname(uint dwCharID, string nickname) => FindMember(dwCharID)?.SetNickname(nickname);

    /// <summary>
    /// CGuild::RemoveMember (sub_5C3EA0): an online member leaves the guild; {3, CharID, reason}
    /// to the members; the online member's region gets 0x3100 {game ID} and he gets the leave
    /// penalty timed job (2, 1, 259200 s); an offline member's job is added through another
    /// online member (<see cref="Objects.TimedJobs.TimedJobManager.AddGuildLeaveJob"/>). The member
    /// goes; the alliance hears of the member count (8).
    /// </summary>
    public void RemoveMember(Game game, uint dwCharID, byte byReason)
    {
        if (!Members.TryGetValue(dwCharID, out GuildMember? member))
            return;
        PlayerCharacter? pc = MemberPC(member);
        pc?.SetGuild(null);
        Msg msg = NewNotify(GuildNotify.MemberLeft);
        msg.WriteUInt32(dwCharID);
        msg.WriteByte(byReason);
        BroadcastToLocalMember(game, msg, 0);
        if (pc != null)
        {
            Msg left = new(GuildOpcodes.LeftRegion);
            left.WriteUInt32(pc.GameID);
            pc.SendToBlock(left);
            pc.TimedJobMgr.AddJob(game, PlayerGuild.TimedJobPenalty, PlayerGuild.TimedJobGuildPenalty, PlayerGuild.LeaveJobSeconds, 1, 0, 0, 0, 0, 0, 0);
        }
        else
        {
            foreach (GuildMember other in Members.Values)
            {
                if (MemberPC(other) is { } online)
                {
                    online.TimedJobMgr.AddGuildLeaveJob(game, dwCharID);
                    break;
                }
            }
        }
        GuildMember? freed = member;
        PooledObject.FreePtr(ref freed);
        Members.Remove(dwCharID);
        if (game.Guilds.FindAlliance(AllianceIDChecked) is GuildAlliance alliance)
            alliance.NotifyGuildInfo(game, this, 8);
        CountMembers();
    }

    /// <summary>CGuild::AttachPC (sub_5C3770): the player of a member goes to his entry and joins the guild.</summary>
    public void AttachPC(PlayerCharacter? pc)
    {
        if (pc == null || FindMember(pc.CharID) is not { } member)
            return;
        member.User = pc;
        pc.SetGuild(this);
    }

    /// <summary>
    /// CGuild::GatherSkillPoints (sub_5C62E0): a living player of a guild of level 5 at most sends
    /// 0x78F7 {8, guild ID, CharID, points} to the shard manager.
    /// </summary>
    public static void GatherSkillPoints(Game game, PlayerCharacter? pc, int nPoints)
    {
        if (nPoints == 0 || pc == null)
            return;
        if (pc.LifeState != 1)
            return;
        if (pc.Guild is not { } guild || guild.LevelChecked > 5)
            return;
        Msg msg = new(GuildOpcodes.JobRequest);
        msg.WriteByte(8);
        msg.WriteUInt32(guild.GetID());
        msg.WriteUInt32(pc.CharID);
        msg.WriteInt32(nPoints);
        game.ShardManagerSender(msg);
    }

    /// <summary>CGuild::SendChat (sub_5C36C0): 0x78FE {7, guild ID, type, name, text} to the shard manager.</summary>
    public void SendChat(Game game, string text, string name, int nType)
    {
        Msg msg = new(GuildOpcodes.ShardGuild);
        msg.WriteByte(7);
        msg.WriteUInt32(GetID());
        msg.WriteByte((byte)nType);
        msg.WriteString(name);
        msg.WriteString(text);
        game.ShardManagerSender(msg);
    }

    /// <summary>CGuild::SendChatToLocal (sub_5C34D0): 0x3026 {type, name, text} to the members.</summary>
    public bool SendChatToLocal(Game game, string text, string name, byte byType)
    {
        Msg msg = new(GuildOpcodes.ChatLocal);
        msg.WriteByte(byType);
        msg.WriteString(name);
        msg.WriteString(text);
        return BroadcastToLocalMember(game, msg, 0);
    }

    /// <summary>CGuild::OnMemberLevel (sub_5C3540): 0x78FE {6, guild ID, CharID, 1, DWORD level} to the shard manager.</summary>
    public void OnMemberLevel(Game game, uint dwCharID, uint dwLevel)
    {
        Msg msg = new(GuildOpcodes.ShardGuild);
        msg.WriteByte(6);
        msg.WriteUInt32(GetID());
        msg.WriteUInt32(dwCharID);
        msg.WriteByte(1);
        msg.WriteUInt32(dwLevel);
        game.ShardManagerSender(msg);
    }

    /// <summary>
    /// CGuild::vf08 WriteHostileWars (0x5C38A0): the count (BYTE) of the wars whose other guild is
    /// loaded and each war (seconds left, 0 when over, 0x7FFFFFFF without an end) with the other
    /// guild's name.
    /// </summary>
    public void WriteHostileWars(Game game, Msg msg)
    {
        List<(InstanceGuildWar War, Guild Other)> wars = [];
        foreach (GuildHostileEntry entry in Hostile.Values)
        {
            if (wars.Count >= 255)
                break;
            InstanceGuildWar war = entry.War;
            uint dwOtherID = unchecked((uint)war.GetGuild(0));
            if (dwOtherID == GetID())
                dwOtherID = unchecked((uint)war.GetGuild(1));
            if (game.Guilds.FindGuild(dwOtherID) is Guild other)
                wars.Add((war, other));
        }
        msg.WriteByte((byte)wars.Count);
        DateTime now = game.LocalNow();
        now = now.AddTicks(-(now.Ticks % TimeSpan.TicksPerSecond));
        foreach ((InstanceGuildWar war, Guild other) in wars)
        {
            int nSecondsLeft = GuildRecords.IsZero(war.WarEndTime)
                ? 0x7FFFFFFF
                : Math.Max(GuildRecords.SecondsUntil(war.WarEndTime, now), 0);
            GuildRecords.WriteWar(war, msg, nSecondsLeft);
            msg.WriteString(other.Name);
        }
    }
}
