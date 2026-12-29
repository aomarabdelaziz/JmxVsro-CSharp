using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Social.Guilds;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Guilds;

namespace JmxVsro.GameServer.Commands;

/// <summary>
/// The guild, alliance and vote requests of a player (GObjPC_MsgHandler.cpp: OnGuildCreateReq
/// 0x70F0 .. OnGuildInfoReq 0x7501, PC_MSG_TABLE_INIT lines 2216 .. 2243).
/// </summary>
/// <remarks>
/// The siege tests (CSiegeFortressMgr::IsSiegeRunning, then Sub635470 of the guild,
/// <see cref="World.Siege.SiegeFortressManager.PassesSiegeGuild"/>) refuse the guild changes of a
/// guild in a fortress's siege (0x4C71 .. 0x4C77); the disband request asks Sub635470 alone. The release of the mercenaries 0x725A is in <see cref="TimedJobCommands"/>, the
/// guild storage 0x7252 refuses after its checks (<see cref="OnGuildStorageRequest"/>).
/// </remarks>
public static class GuildCommands
{
    /// <summary>Registers the handlers of this file in the player's table.</summary>
    public static void Register(PlayerCommandTable table)
    {
        table.RegisterPlayer(GuildOpcodes.CreateReq, OnGuildCreateRequest);
        table.RegisterPlayer(GuildOpcodes.LeaveReq, OnGuildLeaveRequest);
        table.RegisterPlayer(GuildOpcodes.InviteReq, OnGuildInviteRequest);
        table.RegisterPlayer(GuildOpcodes.KickReq, OnGuildKickRequest);
        table.RegisterPlayer(GuildOpcodes.DisbandReq, OnGuildDisbandRequest);
        table.RegisterPlayer(GuildOpcodes.LevelUpReq, OnGuildLevelUpRequest);
        table.RegisterPlayer(GuildOpcodes.NoticeReq, OnGuildNoticeRequest);
        table.RegisterPlayer(GuildOpcodes.TransferMasterReq, OnGuildTransferMasterRequest);
        table.RegisterPlayer(GuildOpcodes.PermissionsReq, OnGuildPermissionsRequest);
        table.RegisterPlayer(GuildOpcodes.AllianceInviteReq, OnGuildAllianceInviteRequest);
        table.RegisterPlayer(GuildOpcodes.LeaveAllianceReq, OnGuildLeaveAllianceRequest);
        table.RegisterPlayer(GuildOpcodes.KickAllianceGuildReq, OnGuildKickAllianceGuildRequest);
        table.RegisterPlayer(GuildOpcodes.WarReq, OnGuildWarRequest);
        table.RegisterPlayer(GuildOpcodes.WarHostileReq, OnGuildWarHostileRequest);
        table.RegisterPlayer(GuildOpcodes.BootyInfoReq, OnGuildBootyInfoRequest);
        table.RegisterPlayer(GuildOpcodes.BootyReq, OnGuildBootyRequest);
        table.RegisterPlayer(GuildOpcodes.ElectionReq, OnGuildElectionRequest);
        table.RegisterPlayer(GuildOpcodes.VoteCandidatesReq, OnGuildVoteCandidatesRequest);
        table.RegisterPlayer(GuildOpcodes.VoteReq, OnGuildVoteRequest);
        table.RegisterPlayer(GuildOpcodes.Req7250, OnGuildRequest7250);
        table.RegisterPlayer(GuildOpcodes.Req7251, OnGuildRequest7251);
        table.RegisterPlayer(GuildOpcodes.StorageReq, OnGuildStorageRequest);
        table.RegisterPlayer(GuildOpcodes.NicknameReq, OnGuildNicknameRequest);
        table.RegisterPlayer(GuildOpcodes.DonateSPReq, OnGuildDonateSPRequest);
        table.RegisterPlayer(GuildOpcodes.MercenaryAttrReq, OnGuildMercenaryAttrRequest);
        table.RegisterPlayer(GuildOpcodes.SiegeAuthorityReq, OnGuildSiegeAuthorityRequest);
        table.RegisterPlayer(GuildOpcodes.InfoReq, OnGuildInfoRequest);
    }

    /// <summary>
    /// CGObjPC::FindGuildNPC: the NPC of the request's first DWORD that the player talks to
    /// (FindInteractionNPC 1) and that offers the guild interaction 15.
    /// </summary>
    private static bool FindGuildNPC(Game game, PlayerCharacter player, Msg msg, out NpcNpcObject? npc)
    {
        uint dwNpcID = msg.ReadUInt32();
        if (player.FindInteractionNPC(game, dwNpcID, out npc) != 1 || npc == null)
            return false;
        return npc.HasInteraction(PlayerGuild.NpcInteraction);
    }

    /// <summary>
    /// CGObjPC::OnGuildNPCRequest (GObjPC_MsgHandler.cpp:384): the guild NPC of the request (else
    /// 3, the rest skipped when <paramref name="bSkipOnNpcError"/>), then the job; a refusal is
    /// answered with its error.
    /// </summary>
    private static void OnGuildNPCRequest(Game game, PlayerCharacter player, Msg msg, ushort wAck, bool bSkipOnNpcError,
        Func<GuildManager, PlayerCharacter, ushort> job)
    {
        if (!FindGuildNPC(game, player, msg, out _))
        {
            if (bSkipOnNpcError)
                msg.SkipRemaining();
            player.SendError(wAck, GuildError.Invalid);
            return;
        }
        ushort wResult = job(game.Guilds, player);
        if (wResult != 1)
            player.SendError(wAck, wResult);
    }

    /// <summary>
    /// CGObjPC::OnGuildCreateReq (0x514CE0; 0x70F0 {NPC ID, name}): the founder check
    /// (<see cref="PlayerCharacter.CheckGuildCreate"/>; the penalty is answered {2, 0x4C3C,
    /// seconds left}), the guild NPC (3), a name of 2 .. 12 (0x4C18) without SQL injection (3);
    /// then the guild is requested. The other refusals skip the rest and answer {2, error}.
    /// </summary>
    public static void OnGuildCreateRequest(Game game, PlayerCharacter player, Msg msg)
    {
        ushort wResult = player.CheckGuildCreate(out uint dwPenalty);
        if (wResult == GuildError.Penalty)
        {
            msg.SkipRemaining();
            if (player.AllocClientMsg(GuildOpcodes.CreateAck) is { } ack)
            {
                ack.WriteByte(2);
                ack.WriteUInt16(wResult);
                ack.WriteUInt32(dwPenalty);
                player.SendClientMsg(ack);
            }
            return;
        }
        if (wResult != 1)
        {
            ExchangeCommands.SendRefused(player, msg, GuildOpcodes.CreateAck, wResult);
            return;
        }
        if (!FindGuildNPC(game, player, msg, out _))
        {
            player.SendError(GuildOpcodes.CreateAck, GuildError.Invalid);
            return;
        }
        string name = msg.ReadString();
        // strName.size() - 2 > 10 (unsigned): shorter than 2 or longer than 12.
        if (unchecked((uint)(name.Length - 2)) > 10)
        {
            ExchangeCommands.SendRefused(player, msg, GuildOpcodes.CreateAck, GuildError.NameLength);
            return;
        }
        if (ShardDb.CheckSqlInjection(name, out _) == 1)
        {
            player.SendError(GuildOpcodes.CreateAck, GuildError.Invalid);
            return;
        }
        wResult = game.Guilds.RequestCreate(player, name);
        if (wResult != 1)
            ExchangeCommands.SendRefused(player, msg, GuildOpcodes.CreateAck, wResult);
    }

    /// <summary>
    /// CGObjPC::OnGuildInviteReq (0x514F10; 0x70F3 {target game ID}): a member with the invite
    /// permission (0x4C1E) invites another player (nothing for itself) into a guild that is not
    /// full (0x4C13); the target (filter 38) must be a player (3) who may be invited
    /// (<see cref="PlayerCharacter.CheckGuildInvitee"/>). During a siege a guild in a fortress's
    /// siege may not invite (0x4C71). Refusals answer 0xB0F3 {2, error}.
    /// </summary>
    public static void OnGuildInviteRequest(Game game, PlayerCharacter player, Msg msg)
    {
        uint dwTargetID = msg.ReadUInt32();
        if (player.Guild is not { } guild)
            return;
        if (!Guild.HasPermission(player.CharID, guild, PlayerGuild.PermissionInvite))
        {
            player.SendError(GuildOpcodes.InviteAck, GuildError.NotMaster);
            return;
        }
        if (dwTargetID == player.GameID)
            return;
        if (guild.IsMemberCountFull())
        {
            player.SendError(GuildOpcodes.InviteAck, GuildError.Full);
            return;
        }
        if (!game.Siege.PassesSiegeGuild(player.GuildID))
        {
            player.SendError(GuildOpcodes.InviteAck, GuildError.SiegeInvite);
            return;
        }
        ushort wResult = player.FindTarget(game, dwTargetID, PlayerGuild.TargetFilterPlayer, out CharacterObject? target);
        if (wResult == 1)
        {
            if (target is not PlayerCharacter targetPC)
            {
                wResult = GuildError.Invalid;
            }
            else
            {
                wResult = targetPC.CheckGuildInvitee(player);
                if (wResult == 1)
                {
                    wResult = game.Guilds.RequestInvite(player, targetPC, guild);
                    if (wResult == 1)
                        return;
                    msg.SkipRemaining();
                }
            }
        }
        player.SendError(GuildOpcodes.InviteAck, wResult);
    }

    /// <summary>
    /// CGObjPC::OnGuildLeaveReq (0x515070; 0x70F2 {NPC ID}): a member other than the master (no
    /// answer) leaves the guild at an NPC (filter 0x146, else 3), not during the siege of its guild
    /// (0x4C72); a refusal skips the rest and answers 0xB0F2 {2, error}.
    /// </summary>
    public static void OnGuildLeaveRequest(Game game, PlayerCharacter player, Msg msg)
    {
        if (player.Guild is not { } guild)
            return;
        if (!game.Siege.PassesSiegeGuild(player.GuildID))
        {
            ExchangeCommands.SendRefused(player, msg, GuildOpcodes.LeaveAck, GuildError.SiegeLeave);
            return;
        }
        uint dwNpcID = msg.ReadUInt32();
        if (player.FindTarget(game, dwNpcID, PlayerGuild.TargetFilterNpc, out _) != 1)
        {
            player.SendError(GuildOpcodes.LeaveAck, GuildError.Invalid);
            return;
        }
        // The master cannot leave (no answer).
        if (guild.IsMemberMaster(player.CharID))
            return;
        if (guild.FindMember(player.CharID) is not { } member)
            return;
        ushort wResult = game.Guilds.RequestRemoveMember(player, member, PlayerGuild.RemoveLeave);
        if (wResult != 1)
            ExchangeCommands.SendRefused(player, msg, GuildOpcodes.LeaveAck, wResult);
    }

    /// <summary>
    /// CGObjPC::OnGuildKickReq (0x5151D0; 0x70F4 {name}): a member with the kick permission
    /// (0x4C1E) removes the member of the name (nothing when there is none), not during the siege
    /// of its guild (0x4C73); a refusal skips the rest and answers 0xB0F4 {2, error}.
    /// </summary>
    public static void OnGuildKickRequest(Game game, PlayerCharacter player, Msg msg)
    {
        if (player.Guild is not { } guild)
            return;
        if (!Guild.HasPermission(player.CharID, guild, PlayerGuild.PermissionKick))
        {
            player.SendError(GuildOpcodes.KickAck, GuildError.NotMaster);
            return;
        }
        string name = msg.ReadString();
        if (guild.FindMemberByName(name) is not { } member)
            return;
        if (!game.Siege.PassesSiegeGuild(player.GuildID))
        {
            ExchangeCommands.SendRefused(player, msg, GuildOpcodes.KickAck, GuildError.SiegeKick);
            return;
        }
        ushort wResult = game.Guilds.RequestRemoveMember(player, member, PlayerGuild.RemoveKick);
        if (wResult != 1)
            ExchangeCommands.SendRefused(player, msg, GuildOpcodes.KickAck, wResult);
    }

    /// <summary>
    /// CGObjPC::OnGuildDisbandReq (0x515340; 0x70F1 {NPC ID}): the master (0x4C1E) of a guild
    /// without a fortress (0x4C70) and not in a fortress's siege (Sub635470 alone, 0x4C74) disbands
    /// it at a guild NPC (3); refusals answer 0xB0F1.
    /// </summary>
    /// <remarks>
    /// The fix of the C++ port is kept: the permission, fortress and siege refusals go out as
    /// 0xB0F1 (the original sent them with the kick answer's opcode).
    /// </remarks>
    public static void OnGuildDisbandRequest(Game game, PlayerCharacter player, Msg msg)
    {
        if (player.Guild is not { } guild)
            return;
        if (!guild.IsMemberMaster(player.CharID))
        {
            player.SendError(GuildOpcodes.DisbandAck, GuildError.NotMaster);
            return;
        }
        if (Guild.HasFortress(game, guild))
        {
            ExchangeCommands.SendRefused(player, msg, GuildOpcodes.DisbandAck, GuildError.DisbandFortress);
            return;
        }
        if (!game.Siege.Sub635470(player.GuildID))
        {
            ExchangeCommands.SendRefused(player, msg, GuildOpcodes.DisbandAck, GuildError.SiegeDisband);
            return;
        }
        if (!FindGuildNPC(game, player, msg, out _))
        {
            player.SendError(GuildOpcodes.DisbandAck, GuildError.Invalid);
            return;
        }
        ushort wResult = game.Guilds.RequestDisband(player);
        if (wResult != 1)
            ExchangeCommands.SendRefused(player, msg, GuildOpcodes.DisbandAck, wResult);
    }

    /// <summary>CGObjPC::OnGuildReqB0FA (0x516DA0; 0x70FA {NPC ID}): the level up at a guild NPC (rest kept on an NPC error).</summary>
    public static void OnGuildLevelUpRequest(Game game, PlayerCharacter player, Msg msg) =>
        OnGuildNPCRequest(game, player, msg, GuildOpcodes.LevelUpAck, false, static (guilds, pc) => guilds.RequestLevelUp(pc));

    /// <summary>
    /// CGObjPC::OnGuildReqB0F9 (0x516EA0; 0x70F9 {title, text}): a blocked chat (kind 0) skips
    /// the request; a text with SQL injection is dropped without an answer; else the notice.
    /// </summary>
    public static void OnGuildNoticeRequest(Game game, PlayerCharacter player, Msg msg)
    {
        if (player.NotifyIfBlocked(0))
        {
            msg.SkipRemaining();
            return;
        }
        string title = msg.ReadString();
        string text = msg.ReadString();
        if (ShardDb.CheckSqlInjection(title, out _) == 1)
            return;
        if (ShardDb.CheckSqlInjection(text, out _) == 1)
            return;
        ushort wResult = game.Guilds.RequestNotice(player, title, text);
        if (wResult != 1)
            player.SendError(GuildOpcodes.NoticeAck, wResult);
    }

    /// <summary>
    /// CGObjPC::OnGuildReqB0FB (0x5170B0; 0x70FB {target game ID}): the alliance invitation of a
    /// target (filter 38, else 3); during a siege neither the own guild nor the target's may be in
    /// a fortress's siege (0x4C75); refusals answer 0xB0FB.
    /// </summary>
    /// <remarks>
    /// The original reads the target as a player whatever object the ID found; a target that is
    /// not a player has the guild ID 0 here.
    /// </remarks>
    public static void OnGuildAllianceInviteRequest(Game game, PlayerCharacter player, Msg msg)
    {
        uint dwTargetID = msg.ReadUInt32();
        if (player.FindTarget(game, dwTargetID, PlayerGuild.TargetFilterPlayer, out CharacterObject? target) != 1)
        {
            player.SendError(GuildOpcodes.AllianceInviteAck, GuildError.Invalid);
            return;
        }
        if (game.Siege.IsSiegeRunning)
        {
            if (!game.Siege.Sub635470(player.GuildID) ||
                !game.Siege.Sub635470((target as PlayerCharacter)?.GuildID ?? 0))
            {
                player.SendError(GuildOpcodes.AllianceInviteAck, GuildError.SiegeAllianceInvite);
                return;
            }
        }
        ushort wResult = game.Guilds.CheckAllianceInvite(player, dwTargetID);
        if (wResult != 1)
            player.SendError(GuildOpcodes.AllianceInviteAck, wResult);
    }

    /// <summary>
    /// CGObjPC::OnGuildLeaveAllianceReq (sub_5171D0; 0x70FC): the guild leaves its alliance, not
    /// during the siege of the guild (0x4C76); 0xB0FC on a refusal.
    /// </summary>
    public static void OnGuildLeaveAllianceRequest(Game game, PlayerCharacter player, Msg msg)
    {
        if (!game.Siege.PassesSiegeGuild(player.GuildID))
        {
            player.SendError(GuildOpcodes.LeaveAllianceAck, GuildError.SiegeLeaveAlliance);
            return;
        }
        ushort wResult = game.Guilds.RequestLeaveAlliance(player);
        if (wResult != 1)
            player.SendError(GuildOpcodes.LeaveAllianceAck, wResult);
    }

    /// <summary>
    /// CGObjPC::OnGuildReqB0FD (0x517250; 0x70FD {guild ID}): a guild is put out of the alliance;
    /// during a siege neither the own guild nor that guild may be in a fortress's siege (0x4C77);
    /// 0xB0FD on a refusal.
    /// </summary>
    public static void OnGuildKickAllianceGuildRequest(Game game, PlayerCharacter player, Msg msg)
    {
        uint dwGuildID = msg.ReadUInt32();
        if (game.Siege.IsSiegeRunning &&
            (!game.Siege.Sub635470(player.GuildID) || !game.Siege.Sub635470(dwGuildID)))
        {
            player.SendError(GuildOpcodes.KickAllianceGuildAck, GuildError.SiegeKickAllianceGuild);
            return;
        }
        ushort wResult = game.Guilds.RequestKickAllianceGuild(player, dwGuildID);
        if (wResult != 1)
            player.SendError(GuildOpcodes.KickAllianceGuildAck, wResult);
    }

    /// <summary>CGObjPC::OnGuildReqB103 (0x517300; 0x7103 {NPC ID, CharID}): the master hands the guild over (0xB103 on a refusal).</summary>
    public static void OnGuildTransferMasterRequest(Game game, PlayerCharacter player, Msg msg)
    {
        if (!FindGuildNPC(game, player, msg, out _))
        {
            player.SendError(GuildOpcodes.TransferMasterAck, GuildError.Invalid);
            return;
        }
        uint dwCharID = msg.ReadUInt32();
        ushort wResult = game.Guilds.RequestTransferMaster(player, dwCharID);
        if (wResult != 1)
            player.SendError(GuildOpcodes.TransferMasterAck, wResult);
    }

    /// <summary>CGObjPC::OnGuildReqB104 (0x5173E0; 0x7104 {count, count x {CharID, permission}}): the permissions (0xB104 on a refusal).</summary>
    public static void OnGuildPermissionsRequest(Game game, PlayerCharacter player, Msg msg)
    {
        byte byCount = msg.ReadByte();
        var pairs = new (uint CharID, uint Permission)[byCount];
        for (int i = 0; i < byCount; ++i)
        {
            uint dwCharID = msg.ReadUInt32();
            uint dwPermission = msg.ReadUInt32();
            pairs[i] = (dwCharID, dwPermission);
        }
        ushort wResult = game.Guilds.RequestPermissions(pairs, player);
        if (wResult != 1)
            player.SendError(GuildOpcodes.PermissionsAck, wResult);
    }

    /// <summary>
    /// CGObjPC::OnGuildWarReq (0x518820; 0x7110 {guild name, GUILD_WAR_REQUEST}): the war
    /// declaration (0xB110 on a refusal).
    /// </summary>
    public static void OnGuildWarRequest(Game game, PlayerCharacter player, Msg msg)
    {
        string guildName = msg.ReadString();
        GuildWarRequest request = GuildWarRequest.ReadFromMsg(msg);
        ushort wResult = game.Guilds.RequestWar(guildName, player, request);
        if (wResult != 1)
            player.SendError(GuildOpcodes.WarAck, wResult);
    }

    /// <summary>CGObjPC::OnGuildWarHostileReq (sub_518930; 0x7112 {war ID}): the hostile war request (0xB112 on a refusal).</summary>
    public static void OnGuildWarHostileRequest(Game game, PlayerCharacter player, Msg msg)
    {
        uint dwWarID = msg.ReadUInt32();
        ushort wResult = game.Guilds.RequestWarHostile(player, dwWarID);
        if (wResult != 1)
            player.SendError(GuildOpcodes.WarHostileAck, wResult);
    }

    /// <summary>CGObjPC::OnGuildReqB114 (0x5189A0; 0x7114 {NPC ID}): the booty of the guild.</summary>
    public static void OnGuildBootyInfoRequest(Game game, PlayerCharacter player, Msg msg) =>
        OnGuildNPCRequest(game, player, msg, GuildOpcodes.BootyInfoAck, true, static (guilds, pc) => guilds.RequestBootyInfo(pc));

    /// <summary>CGObjPC::OnGuildReqB113 (0x518A80; 0x7113 {NPC ID}): the master takes the booty.</summary>
    public static void OnGuildBootyRequest(Game game, PlayerCharacter player, Msg msg) =>
        OnGuildNPCRequest(game, player, msg, GuildOpcodes.BootyAck, true, static (guilds, pc) => guilds.RequestBooty(pc));

    /// <summary>CGObjPC::OnGuildReqB105 (0x517600; 0x7105 {NPC ID}): the master election.</summary>
    public static void OnGuildElectionRequest(Game game, PlayerCharacter player, Msg msg) =>
        OnGuildNPCRequest(game, player, msg, GuildOpcodes.ElectionAck, true, static (guilds, pc) => guilds.RequestMasterElection(pc));

    /// <summary>CGObjPC::OnGuildVoteCandidatesReq (sub_5176D0; 0x7106 {vote ID}): the candidates of the vote (0xB106 on a refusal).</summary>
    public static void OnGuildVoteCandidatesRequest(Game game, PlayerCharacter player, Msg msg)
    {
        uint dwVoteID = msg.ReadUInt32();
        ushort wResult = game.Votes.SendCandidates(dwVoteID, player);
        if (wResult != 1)
            player.SendError(GuildOpcodes.VoteCandidatesAck, wResult);
    }

    /// <summary>
    /// CGObjPC::OnGuildVoteReq (0x517730; 0x7107 {NPC ID, vote ID, choice}): the vote at a guild
    /// NPC; refusals skip the rest and answer 0xB107 {2, error}.
    /// </summary>
    public static void OnGuildVoteRequest(Game game, PlayerCharacter player, Msg msg)
    {
        if (!FindGuildNPC(game, player, msg, out _))
        {
            ExchangeCommands.SendRefused(player, msg, GuildOpcodes.VoteAck, GuildError.Invalid);
            return;
        }
        uint dwVoteID = msg.ReadUInt32();
        byte byChoice = msg.ReadByte();
        ushort wResult = game.Votes.CastVote(dwVoteID, player.CharID, byChoice);
        if (wResult != 1)
            ExchangeCommands.SendRefused(player, msg, GuildOpcodes.VoteAck, wResult);
    }

    /// <summary>CGObjPC::OnGuildReqB250 (0x5178B0; 0x7250 {NPC ID}): the job 36 with value 1.</summary>
    public static void OnGuildRequest7250(Game game, PlayerCharacter player, Msg msg) =>
        OnGuildNPCRequest(game, player, msg, GuildOpcodes.Ack7250, true, static (guilds, pc) => guilds.RequestJob36(pc, 1));

    /// <summary>CGObjPC::OnGuildReqB251 (0x517980; 0x7251 {NPC ID}): the job 36 with value 2.</summary>
    public static void OnGuildRequest7251(Game game, PlayerCharacter player, Msg msg) =>
        OnGuildNPCRequest(game, player, msg, GuildOpcodes.Ack7251, true, static (guilds, pc) => guilds.RequestJob36(pc, 2));

    /// <summary>
    /// CGObjPC::OnGuildStorageReq (0x517A50; 0x7252 {NPC ID}): the guild storage at a guild NPC
    /// (3) for a member (0x4C0D) of a guild of level 2 (0x4C4A) who holds the guild lock
    /// (0x4C49); refusals skip the rest and answer 0xB252 {2, error}.
    /// </summary>
    /// <remarks>A request that passes the checks loads the guild chest (<see cref="LoadGuildChest"/>); 1 answers nothing.</remarks>
    public static void OnGuildStorageRequest(Game game, PlayerCharacter player, Msg msg)
    {
        ushort wResult;
        if (!FindGuildNPC(game, player, msg, out NpcNpcObject? npc))
        {
            wResult = GuildError.Invalid;
        }
        else if (player.Guild is not { } guild)
        {
            wResult = GuildError.NoGuild;
        }
        else if (guild.LevelChecked < 2)
        {
            wResult = GuildError.GuildLevel;
        }
        else if (guild.LockMember is not { } locker || locker.CharID != player.CharID)
        {
            // Only the member that holds the guild lock opens the storage.
            wResult = GuildError.NotLocker;
        }
        else
        {
            wResult = LoadGuildChest(game, npc!, player);
            if (wResult == 1)
                return;
        }
        ExchangeCommands.SendRefused(player, msg, GuildOpcodes.StorageAck, wResult);
    }

    /// <summary>
    /// CGObjNPCNPC::OnAvatarStorageRequest with NPCReq_LoadStorage (GObjNPCNPC.cpp:227 / 404,
    /// sub_4C7DA0): an NPC without the guild chest interaction (15) answers 0x1C0F; else an
    /// AQ_CharDataLoader of the guild chest (target 5: the JID, the CharID, the NPC) goes to the
    /// first overlap task: 1, or 2 when it is not posted.
    /// </summary>
    public static ushort LoadGuildChest(Game game, NpcNpcObject npc, PlayerCharacter player)
    {
        if (!npc.HasInteraction(NpcInteraction.GuildChest))
            return NpcTalk.ErrorNoNpcInteraction;
        if (player.CharID == 0)
            Diagnostics.AssertFail("NPCReq_LoadStorage: no ID64");
        GuildChestLoadJob job = new(game);
        job.Init(player.JID, player.CharID, npc.GameID, player.GuildID);
        return GuildChestLoadJob.Post(game, job) ? (ushort)1 : (ushort)2;
    }

    /// <summary>
    /// CGObjPC::OnGuildReqB256 (0x517B70; 0x7256 {CharID, nickname}): a member (0x4C0D) asks
    /// for a nickname; refusals skip the rest and answer 0xB256 {2, error}.
    /// </summary>
    public static void OnGuildNicknameRequest(Game game, PlayerCharacter player, Msg msg)
    {
        if (player.Guild == null)
        {
            ExchangeCommands.SendRefused(player, msg, GuildOpcodes.NicknameAck, GuildError.NoGuild);
            return;
        }
        uint dwCharID = msg.ReadUInt32();
        string text = msg.ReadString();
        ushort wResult = game.Guilds.RequestNickname(text, player, dwCharID);
        if (wResult != 1)
            ExchangeCommands.SendRefused(player, msg, GuildOpcodes.NicknameAck, wResult);
    }

    /// <summary>CGObjPC::OnGuildReqB258 (0x517CC0; 0x7258 {SP}): the skill points donated (0xB258 {2, error} on a refusal).</summary>
    public static void OnGuildDonateSPRequest(Game game, PlayerCharacter player, Msg msg)
    {
        uint dwAmount = msg.ReadUInt32();
        ushort wResult = game.Guilds.RequestDonateSP(dwAmount, player);
        if (wResult != 1)
            ExchangeCommands.SendRefused(player, msg, GuildOpcodes.DonateSPAck, wResult);
    }

    /// <summary>
    /// CGObjPC::OnGuildReqB259 (0x517D60; 0x7259 {NPC ID, attribute}): the mercenary attribute
    /// at a guild NPC; refusals skip the rest and answer 0xB259 {2, error}.
    /// </summary>
    public static void OnGuildMercenaryAttrRequest(Game game, PlayerCharacter player, Msg msg)
    {
        if (!FindGuildNPC(game, player, msg, out _))
        {
            ExchangeCommands.SendRefused(player, msg, GuildOpcodes.MercenaryAttrAck, GuildError.Invalid);
            return;
        }
        byte byAttr = msg.ReadByte();
        ushort wResult = game.Guilds.RequestMercenaryAttr(byAttr, player);
        if (wResult != 1)
            ExchangeCommands.SendRefused(player, msg, GuildOpcodes.MercenaryAttrAck, wResult);
    }

    /// <summary>
    /// CGObjPC::OnGuildReqB0FF (0x517E30; 0x70FF {CharID, authority}): the siege authority of a
    /// member (0xB0FF {2, error} on a refusal).
    /// </summary>
    public static void OnGuildSiegeAuthorityRequest(Game game, PlayerCharacter player, Msg msg)
    {
        uint dwCharID = msg.ReadUInt32();
        byte byAuthority = msg.ReadByte();
        ushort wResult = game.Guilds.RequestSiegeAuthority(byAuthority, player, dwCharID);
        if (wResult != 1)
            ExchangeCommands.SendRefused(player, msg, GuildOpcodes.SiegeAuthorityAck, wResult);
    }

    /// <summary>
    /// CGObjPC::OnGuildInfoReq (0x517E90; 0x7501 {NPC ID}): at a guild NPC (3) a member (0x4C0D)
    /// gets 0xB501 {1, the GP history}.
    /// </summary>
    public static void OnGuildInfoRequest(Game game, PlayerCharacter player, Msg msg)
    {
        if (!FindGuildNPC(game, player, msg, out _))
        {
            player.SendError(GuildOpcodes.InfoAck, GuildError.Invalid);
            return;
        }
        if (player.Guild is not { } guild)
        {
            player.SendError(GuildOpcodes.InfoAck, GuildError.NoGuild);
            return;
        }
        if (player.AllocClientMsg(GuildOpcodes.InfoAck) is not { } ack)
        {
            Diagnostics.AssertFail("CGObjPC::OnGuildInfoReq: no message");
            return;
        }
        ack.WriteByte(1);
        guild.WriteGPHistoryList(ack);
        player.SendClientMsg(ack);
    }
}
