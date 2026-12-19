using OpenVSRO.ShardManager.Admin;
using OpenVSRO.ShardManager.Characters;
using OpenVSRO.ShardManager.Guilds;
using OpenVSRO.ShardManager.Protocol;
using OpenVSRO.ShardManager.Users;
using OpenVSRO.ShardManager.Util;
using OpenVSRO.ShardManager.Worlds;

namespace OpenVSRO.ShardManager;

// The shard integration renames, the temple requests and the unique spawn (MainProcessEvent.cpp).
public sealed partial class ShardMainProcess
{
    /// <summary>The 0x7450 types.</summary>
    public static class RenameTypes
    {
        public const byte Char = 1;
        public const byte Guild = 2;
        public const byte CheckGuildName = 3;
    }

    /// <summary>CGuildManager::IsValidGuildName: too short.</summary>
    public const ushort GuildNameTooShort = 0x4C18;
    /// <summary>CGuildManager::IsValidGuildName: too long.</summary>
    public const ushort GuildNameTooLong = 0x4C19;
    /// <summary>CGuildManager::IsValidGuildName: in use.</summary>
    public const ushort GuildNameInUse = 0x4C1A;

    /// <summary>
    /// 0x7450 {BYTE type, ..., trailing JID}: the renames of a shard integration ('@' in the
    /// name): 1 a character {old, new name}, 2 a guild {character, new guild name}, 3 checks a
    /// guild name. A rename runs as <see cref="CharRenameJob"/>; its end is
    /// <see cref="OnIntegrateResult"/>. An error is answered 0xB450 {type, 2, WORD error}.
    /// </summary>
    private void OnMsg_7450(Msg msg, uint dwRelayID, uint dwContext)
    {
        uint dwJID = msg.PopTrailingUInt32();
        byte byType = msg.ReadByte();
        User? user = Users.FindUserByJID(dwJID);
        if (user == null)
            return;
        ushort wError = 2;
        switch (byType)
        {
            case RenameTypes.Char:
            {
                string oldName = msg.ReadString();
                string newName = msg.ReadString();
                if (!ShardText.ContainsAtSign(oldName))
                    break;
                ushort wCheck = CheckCharNameAvailable(newName);
                if (wCheck is ShardResults.NameLength or ShardResults.NameNotAllowed)
                {
                    wError = 7;
                    break;
                }
                if (wCheck == ShardResults.NameTaken)
                {
                    wError = 6;
                    break;
                }
                if (user.FindCharacterByName(oldName) is not { } character)
                    break;
                if (StartRename(user, newName, msg, dwJID, RenameTypes.Char, character.CharID, oldName))
                    return;
                break;
            }
            case RenameTypes.Guild:
            {
                string charName = msg.ReadString();
                // The original tests the WORD result with '!', which never holds.
                if (CheckCharNameAvailable(charName) == 0)
                    break;
                if (user.FindCharacterByName(charName) is not { } character)
                    break;
                uint dwGuildID = (uint)character.Record!.GuildID;
                if (dwGuildID == 0)
                    break;
                Guild? guild = _services.Guilds.FindGuildT(dwGuildID);
                if (guild == null || !guild.IsMemberMaster(character.CharID))
                    break;
                string oldName = string.Empty;
                guild.GetName(ref oldName);
                if (!ShardText.ContainsAtSign(oldName))
                    break;
                string newName = msg.ReadString();
                ushort wCheck = _services.Guilds.IsValidGuildName(newName);
                if (wCheck is GuildNameTooShort or GuildNameTooLong)
                {
                    wError = 7;
                    break;
                }
                if (wCheck == GuildNameInUse)
                {
                    wError = 6;
                    break;
                }
                if (StartRename(user, newName, msg, dwJID, RenameTypes.Guild, dwGuildID, oldName))
                    return;
                break;
            }
            case RenameTypes.CheckGuildName:
            {
                string name = msg.ReadString();
                ushort wCheck = _services.Guilds.IsValidGuildName(name);
                if (wCheck is GuildNameTooShort or GuildNameTooLong)
                {
                    wError = 7;
                    break;
                }
                if (wCheck == GuildNameInUse)
                {
                    wError = 6;
                    break;
                }
                if (wCheck == 1)
                {
                    Msg ok = MsgExtensions.Build2209(ShardOpcodes.RenameAck, user.LoginInfo.ClientSessionID).WriteByte(byType).WriteByte(1);
                    SendToSession(msg.SessionId, ok);
                }
                return;
            }
            default:
                return;
        }
        Msg ack = MsgExtensions.Build2209(ShardOpcodes.RenameAck, user.LoginInfo.ClientSessionID).WriteByte(byType).WriteByte(2).WriteUInt16(wError);
        SendToSession(msg.SessionId, ack);
    }

    // The rename job of 0x7450; the user waits for it (state MAKELONG(0, 8)).
    private bool StartRename(User user, string newName, Msg msg, uint dwJID, byte byType, uint dwID, string oldName)
    {
        CharRenameJob job = CharRenameJob.Create(_services);
        if (!job.Init(newName, msg, dwJID, byType, dwID, oldName))
        {
            job.ReturnToPool();
            return false;
        }
        if (!PostShardOverlapJob(job))
            return false;
        user.SetState(UserStates.StepRename);
        return true;
    }

    /// <summary>
    /// ShardIntegrate_OnQueryResult_B450 (AQ_CharDataEditor2::OnIntegrateResult): the end of a
    /// rename job. A renamed character goes to the GlobalManager (0x6210) and the character
    /// list, a renamed guild to the guild; the user gets 0xB450 {type, 1 | 2, 8}.
    /// </summary>
    public void OnIntegrateResult(CharRenameJob job, bool bSucceeded)
    {
        byte byType = job.Type;
        Msg? ack = null;
        User? user = Users.FindUserByJID(job.Param);
        if (user != null)
        {
            user.SetState(UserStates.Lobby);
            ack = MsgExtensions.Build2209(ShardOpcodes.RenameAck, user.LoginInfo.ClientSessionID).WriteByte(byType);
        }
        if (bSucceeded)
        {
            if (byType == RenameTypes.Char)
            {
                Msg renamed = new Msg(ShardOpcodes.CharRenameReq).WriteUInt16(ShardID).WriteUInt32(job.Param)
                    .WriteString(job.NewName).WriteString(job.OldName);
                RelayMsgToBody(renamed, GlobalManagerID, 0, 0, 0);
                // The user may be gone (the original looks the character up through NULL).
                user?.FindCharacterByName(job.OldName)?.ApplyRename(job.NewName);
            }
            else if (byType == RenameTypes.Guild)
            {
                _services.Guilds.FindGuildT(job.CharID)?.Rename(job.NewName);
            }
            else
            {
                Log.Printf(LogFlags.Fatal, $"unknown query type for shard integrating... [{byType}]");
                bSucceeded = false;
            }
        }
        if (ack != null)
        {
            if (bSucceeded)
                ack.WriteByte(1);
            else
                ack.WriteByte(2).WriteByte(8);
            SendToSession(job.SessionID, ack);
        }
    }

    /// <summary>0x34BB {BYTE flag}: the level 3 uniques (0 spawn them, 1 ask the GlobalManager).</summary>
    private void OnMsg_34BB(Msg msg, uint dwRelayID, uint dwContext) => BroadcastL3Uniques(msg.ReadByte());

    /// <summary>
    /// 0x74DB {string temple, BYTE kind, DWORD count}: kind 1 and 3 add to the hunter, kind 2 to
    /// the robber count of the association reputation.
    /// </summary>
    private void OnMsg_74DB(Msg msg, uint dwRelayID, uint dwContext)
    {
        string temple = msg.ReadString();
        byte byKind = msg.ReadByte();
        uint dwCount = msg.ReadUInt32();
        if (byKind is 1 or 3)
            _services.Reputation.AddHunterPoint(temple, (int)dwCount);
        else if (byKind == 2)
            _services.Reputation.AddRobberPoint(temple, (int)dwCount);
    }

    private static void WriteTempleTime(Msg msg, DateTime t) =>
        msg.WriteByte((byte)t.Month).WriteByte((byte)t.Day).WriteByte((byte)t.Hour).WriteByte((byte)t.Minute);

    private void WriteTempleCounts(Msg msg, string temple) =>
        msg.WriteUInt32(_services.Reputation.GetHunterPoint(temple)).WriteUInt32(_services.Reputation.GetRobberPoint(temple));

    /// <summary>
    /// 0x7CDC: the temple schedule for a game server: 0xBCDC {0, Anubis/Isis winner, open and
    /// close time, counts, Haroeris/Seth winner, open and close time, counts}, or {1} while a game
    /// server of the shard is not ready or a schedule is unknown.
    /// </summary>
    private void OnMsg_7CDC(Msg msg, uint dwRelayID, uint dwContext)
    {
        DateTime open = default, close = default, haroerisOpen = default, haroerisClose = default;
        bool bReady = AreAllGameServersReady();
        if (bReady && !_services.Temples.QueryAnubisAndIsisNextOpenTime(out open, out close))
        {
            Log.Printf(LogFlags.Fatal, "Temple : Reputation Check Faild ! - CShardSJ_TempleOfAnubisAndIsisGate ");
            bReady = false;
        }
        if (bReady && !_services.Temples.QueryHaroerisAndSethNextOpenTime(out haroerisOpen, out haroerisClose))
        {
            Log.Printf(LogFlags.Fatal, "Temple : Reputation Check Faild ! - CShardSJ_TempleOfHaroerisGate ");
            bReady = false;
        }
        Msg ack = new(ShardOpcodes.TempleScheduleAck);
        if (bReady)
        {
            ack.WriteByte(0).WriteByte(_services.Reputation.GetAnubisWinner());
            WriteTempleTime(ack, open);
            WriteTempleTime(ack, close);
            WriteTempleCounts(ack, "TEMPLE_ANUBIS");
            ack.WriteByte(_services.Reputation.GetHaroerisWinner());
            WriteTempleTime(ack, haroerisOpen);
            WriteTempleTime(ack, haroerisClose);
            WriteTempleCounts(ack, "TEMPLE_HAROERIS");
        }
        else
        {
            ack.WriteByte(1);
        }
        SendToSession(msg.SessionId, ack);
    }

    /// <summary>
    /// 0x7CE6 {BYTE action, ...}: the temple worlds of a game server. 1 opens the Seth temple
    /// (0xBCE6 {2, the two WORDs, world, layer}), 3 sets the close time of a layer, 4 checks the
    /// capacity of a layer for a user (0xBCE6 {5, result, JID, rest}), 6 reserves the enter.
    /// </summary>
    private void OnMsg_7CE6(Msg msg, uint dwRelayID, uint dwContext)
    {
        byte byAction = msg.ReadByte();
        Msg ack = new(ShardOpcodes.TempleWorldAck);
        switch (byAction)
        {
            case 1:
            {
                ushort w1 = msg.ReadUInt16();
                ushort w2 = msg.ReadUInt16();
                if (TempleSethOpenGameWorld(out ushort wWorldID, out ushort wLayerID))
                {
                    ack.WriteByte(2).WriteUInt16(w1).WriteUInt16(w2).WriteUInt16(wWorldID).WriteUInt16(wLayerID);
                    SendToSession(msg.SessionId, ack);
                }
                break;
            }
            case 3:
            {
                ushort wWorldID = msg.ReadUInt16();
                ushort wLayerID = msg.ReadUInt16();
                ushort wSeconds = msg.ReadUInt16();
                if (_services.GameWorlds.FindWorld(wWorldID) is not { } world)
                {
                    Diagnostics.AssertFail("CMainProcess::OnMsg_7CE6: no world");
                    break;
                }
                world.SetLayerCloseTime(wLayerID, 1000u * wSeconds);
                break;
            }
            case 4:
            {
                uint dwWorldLayer = msg.ReadUInt32();
                uint dwJID = msg.ReadUInt32();
                if (_services.GameWorlds.FindWorld((ushort)dwWorldLayer) is not { } world)
                {
                    Diagnostics.AssertFail("CMainProcess::OnMsg_7CE6: no world");
                    break;
                }
                byte byResult = world.CheckLayerCapacity((ushort)(dwWorldLayer >> 16), Users.FindUserByJID(dwJID));
                ack.WriteByte(5).WriteByte(byResult).WriteUInt32(dwJID).AppendUnread(msg);
                SendToSession(msg.SessionId, ack);
                break;
            }
            case 6:
            {
                uint dwWorldLayer = msg.ReadUInt32();
                uint dwJID = msg.ReadUInt32();
                // The player can leave between the capacity check and the reservation.
                if (Users.FindUserByJID(dwJID) is { CharID: not 0 } user)
                    _services.GameWorlds.ReserveEnter(dwWorldLayer, user);
                break;
            }
        }
    }
}
