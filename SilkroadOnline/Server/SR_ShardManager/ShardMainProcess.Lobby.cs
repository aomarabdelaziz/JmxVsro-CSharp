using OpenVSRO.BSLib.DB;
using OpenVSRO.ServerCommon.Db;
using OpenVSRO.ServerCommon.Records;
using OpenVSRO.ShardManager.Characters;
using OpenVSRO.ShardManager.Jobs;
using OpenVSRO.ShardManager.Protocol;
using OpenVSRO.ShardManager.Users;
using OpenVSRO.ShardManager.Util;

namespace OpenVSRO.ShardManager;

// The character lobby 0x7007 (MainProcessUser.cpp) and the answers of the shard maintainer and
// the crest uploader (0x380E, MainProcessServer.cpp).
public sealed partial class ShardMainProcess
{
    /// <summary>The 0x7007 actions.</summary>
    public static class LobbyActions
    {
        public const byte Create = 1;
        public const byte List = 2;
        public const byte Delete = 3;
        public const byte CheckName = 4;
        public const byte Restore = 5;
        /// <summary>A deleted character was removed for good (0x380E 1).</summary>
        public const byte Removed = 6;
    }

    /// <summary>The 0x380E types between the main process and the shard maintainer.</summary>
    public static class MaintainerTypes
    {
        /// <summary>Maintainer: a character was deleted for good {JID, CharID, guild, name}.</summary>
        public const ushort Removed = 1;
        /// <summary>Main process: restore {JID, CharID, DWORD}.</summary>
        public const ushort Restore = 2;
        /// <summary>Maintainer: the restore answer {JID, CharID, BYTE result, [BYTE error]}.</summary>
        public const ushort RestoreResult = 3;
        /// <summary>Main process: a deleted character (the _DeletedChar record attached).</summary>
        public const ushort Deleted = 4;
        /// <summary>Crest uploader: a guild crest {request, session, ID, revision, BYTE result}.</summary>
        public const ushort GuildCrest = 5;
        /// <summary>Crest uploader: an alliance crest.</summary>
        public const ushort AllianceCrest = 6;
    }

    /// <summary>
    /// CMainProcess::SendCharLobbyAck_B007 (0x40ef80): 0xB007 {action, 1 | 2 WORD error} to the
    /// client through its agent; nothing without one of the sessions.
    /// </summary>
    public void SendCharLobbyAck(uint dwClientSession, uint dwAgentSession, byte byAction, ushort wResult)
    {
        if (dwAgentSession == 0 || dwClientSession == 0)
            return;
        SendToSession(dwAgentSession, BuildCharLobbyAck(dwClientSession, byAction, wResult));
    }

    /// <summary>The 0x2209 of <see cref="SendCharLobbyAck"/>.</summary>
    public static Msg BuildCharLobbyAck(uint dwClientSession, byte byAction, ushort wResult)
    {
        Msg msg = MsgExtensions.Build2209(ShardOpcodes.CharLobbyAck, dwClientSession).WriteByte(byAction);
        if (wResult == ShardResults.Ok)
            msg.WriteByte(1);
        else
            msg.WriteByte(2).WriteUInt16(wResult);
        return msg;
    }

    /// <summary>0x7007 {BYTE action, ..., trailing JID}: the lobby actions; an error is answered 0xB007 {action, 2, error}.</summary>
    private void OnMsg_7007(Msg msg, uint dwRelayID, uint dwContext)
    {
        uint dwJID = msg.PopTrailingUInt32();
        byte byAction = msg.ReadByte();
        ushort wResult;
        switch (byAction)
        {
            case LobbyActions.Create:
                wResult = OnCharLobbyCreate(dwJID, msg);
                break;
            case LobbyActions.List:
                wResult = OnCharLobbyList(dwJID, msg);
                break;
            case LobbyActions.Delete:
                wResult = OnCharLobbyDelete(dwJID, msg);
                break;
            case LobbyActions.CheckName:
                wResult = OnCharLobbyCheckName(dwJID, msg);
                break;
            case LobbyActions.Restore:
                wResult = OnCharLobbyRestore(dwJID, msg);
                break;
            default:
                Diagnostics.AssertFail("CMainProcess::OnMsg_7007: action");
                return;
        }
        if (wResult != ShardResults.Ok && Users.FindUserByJID(dwJID) is { } user)
            SendCharLobbyAck(user.LoginInfo.ClientSessionID, msg.SessionId, byAction, wResult);
    }

    /// <summary>CMainProcess::OnCharLobbyList (0x40f110): 0xB007 {2, 1, character list}.</summary>
    private ushort OnCharLobbyList(uint dwJID, Msg msg)
    {
        User? user = Users.FindUserByJID(dwJID);
        if (user == null)
            return ShardResults.NoUser;
        if (user.State != 0)
            return ShardResults.Busy;
        Msg reply = MsgExtensions.Build2209(ShardOpcodes.CharLobbyAck, user.LoginInfo.ClientSessionID).WriteByte(2).WriteByte(1);
        user.WriteCharList(reply);
        SendToSession(msg.SessionId, reply);
        return ShardResults.Ok;
    }

    /// <summary>
    /// CMainProcess::IsValidCharName (0x40f200): no space, no SQL injection token, allowed by the
    /// abuse filter.
    /// </summary>
    public bool IsValidCharName(string name)
    {
        if (name.Contains(' '))
            return false;
        if (ShardDb.CheckSqlInjection(name, out _) == 1)
            return false;
        return StringCheck.IsAllowedName(name);
    }

    /// <summary>The checks of <see cref="CheckCharNameAvailable"/> before the DB: 2..12 bytes (0x40C), a valid name (0x40D).</summary>
    public ushort CheckCharNameFormat(string name)
    {
        if ((uint)(ShardText.AnsiLength(name) - 2) > 10)
            return ShardResults.NameLength;
        if (!IsValidCharName(name))
            return ShardResults.NameNotAllowed;
        return ShardResults.Ok;
    }

    /// <summary>CharName_CheckAvailable (0x40f300): the format and _IsExistingCharName (0x410 taken).</summary>
    public ushort CheckCharNameAvailable(string name)
    {
        ushort wResult = CheckCharNameFormat(name);
        if (wResult != ShardResults.Ok)
            return wResult;
        if (ShardDbQueries.IsExistingCharName(_services.Db, name))
            return ShardResults.NameTaken;
        return ShardResults.Ok;
    }

    /// <summary>
    /// CMainProcess::OnCharLobbyCreate (0x40f3e0): {create data}. A valid request is noted with
    /// the GlobalManager (0x620E {shard, JID, name}) and the character created at once; the
    /// answer (also for a name that is not available) is sent by CharLobby_SendCreateResult.
    /// </summary>
    private ushort OnCharLobbyCreate(uint dwJID, Msg msg)
    {
        User? user = Users.FindUserByJID(dwJID);
        if (user == null)
            return ShardResults.NoUser;
        if (user.State != 0)
            return ShardResults.Busy;
        ushort wResult;
        int nCount = Users.GetCharCountByJID(dwJID);
        if (nCount == -1)
        {
            wResult = ShardResults.NoUser;
        }
        else if (nCount >= 4)
        {
            wResult = ShardResults.TooManyChars;
        }
        else
        {
            CharCreateData data = CharCreateData.Read(msg);
            Span<int> items = [(int)data.Items[0], (int)data.Items[1], (int)data.Items[2], (int)data.Items[3]];
            if (!_services.RefData.CharGen.ValidateNewCharacter((int)data.RefObjID, items))
            {
                wResult = ShardResults.InvalidCreateData;
            }
            else if (data.Weapon == 0)
            {
                wResult = ShardResults.NoCreateData;
            }
            else
            {
                wResult = CheckCharNameAvailable(data.Name);
                if (wResult == ShardResults.Ok)
                {
                    user.CreateData = data;
                    Msg request = new Msg(ShardOpcodes.CharCreateReq).WriteUInt16(ShardID).WriteUInt32(dwJID).WriteString(data.Name);
                    RelayMsgToBody(request, GlobalManagerID, 0, 0, dwJID);
                }
                SendCreateResult(wResult, user);
                return ShardResults.Ok;
            }
        }
        user.SetState(0);
        return wResult;
    }

    /// <summary>CharLobby_SendCreateResult (0x40f600): the character created (0x406 on failure), the lobby state, 0xB007 {1, ...}.</summary>
    private void SendCreateResult(ushort wResult, User user)
    {
        if (wResult == ShardResults.Ok && !user.CreateCharacter())
            wResult = ShardResults.CreateFailed;
        user.SetState(0);
        SendCharLobbyAck(user.LoginInfo.ClientSessionID, user.LoginInfo.AgentSessionID, LobbyActions.Create, wResult);
    }

    /// <summary>
    /// CMainProcess::OnCharLobbyDelete (0x40f8e0): {string name}. A guild master or training camp
    /// leader may not be deleted. _DeleteCharTemporal, then the _DeletedChar row goes to the shard
    /// maintainer (0x380E 4) and the client gets 0xB007 {3, 1}.
    /// </summary>
    private ushort OnCharLobbyDelete(uint dwJID, Msg msg)
    {
        User? user = Users.FindUserByJID(dwJID);
        if (user == null)
            return ShardResults.NoUser;
        if (user.State != 0)
            return ShardResults.Busy;
        ProcessTask? maintainer = _services.Maintainer.Owner;
        if (maintainer == null)
            return ShardResults.InvalidName;
        string name = msg.ReadString();
        if (name.Length == 0)
            return ShardResults.SelectNoCharacter;
        if (ShardDb.CheckSqlInjection(name, out _) == 1)
            return ShardResults.SelectNoCharacter;
        Character? character = user.FindCharacterByName(name);
        if (character == null)
            return ShardResults.NoCharacter;
        uint dwCharID = character.CharID;
        if (_services.Guilds.IsMemberMaster((uint)character.Record!.GuildID, dwCharID))
            return ShardResults.InvalidName;
        if (_services.TrainingCamps.FindCampByChar(dwCharID) is { } camp && camp.IsMemberLeader(dwCharID))
            return ShardResults.InvalidName;
        if (!Users.DeleteCharTemporal(dwJID, name))
            return ShardResults.InvalidName;

        DBTable? table = _services.Db.GetTable(ShardTableSlot.DeletedChar);
        InstanceDeletedChar row = table?.CreateRecord<InstanceDeletedChar>() ?? new InstanceDeletedChar();
        row.CharID = (int)dwCharID;
        row.UserJID = (int)dwJID;
        row.DeletedDate = DBTimestamp.FromDateTime(DateTime.Now);
        Msg request = new Msg(ShardOpcodes.DeletedChar) { Attachment = row }.WriteUInt16(MaintainerTypes.Deleted);
        maintainer.Queue.Push(request);
        SendCharLobbyAck(user.LoginInfo.ClientSessionID, user.LoginInfo.AgentSessionID, LobbyActions.Delete, ShardResults.Ok);
        return ShardResults.Ok;
    }

    /// <summary>CMainProcess::OnCharLobbyCheckName (0x40fbc0): {string name}: 0xB007 {4, 1} when available.</summary>
    private ushort OnCharLobbyCheckName(uint dwJID, Msg msg)
    {
        User? user = Users.FindUserByJID(dwJID);
        if (user == null)
            return ShardResults.NoUser;
        if (user.State != 0)
            return ShardResults.Busy;
        ushort wResult = CheckCharNameAvailable(msg.ReadString());
        if (wResult == ShardResults.Ok)
            SendCharLobbyAck(user.LoginInfo.ClientSessionID, user.LoginInfo.AgentSessionID, LobbyActions.CheckName, ShardResults.Ok);
        return wResult;
    }

    /// <summary>
    /// CMainProcess::OnCharLobbyRestore (0x40fd00): {string name}: the restore of the deleted
    /// character goes to the shard maintainer (0x380E 2 {JID, CharID, DWORD}); its answer is
    /// 0x380E 3. An injected name answers 0x407, an unknown one 0x419.
    /// </summary>
    private ushort OnCharLobbyRestore(uint dwJID, Msg msg)
    {
        User? user = Users.FindUserByJID(dwJID);
        if (user == null)
            return ShardResults.NoUser;
        if (user.State != 0)
            return ShardResults.Busy;
        string name = msg.ReadString();
        if (ShardDb.CheckSqlInjection(name, out _) == 1)
            return ShardResults.NoUser;
        // CharLobby_GetCharRestoreInfo_404BD0: the deleted character of that name.
        if (user.FindCharacterByName(name) is not { IsDeleted: true } character)
            return ShardResults.NoDeletedChar;
        uint dwCharID = character.CharID;
        ProcessTask? maintainer = _services.Maintainer.Owner;
        if (maintainer == null)
            return ShardResults.InvalidName;
        user.SetState(UserStates.StepRestore);
        Msg request = new Msg(ShardOpcodes.DeletedChar).WriteUInt16(MaintainerTypes.Restore).WriteUInt32(user.LoginInfo.JID)
            .WriteUInt32(dwCharID).WriteUInt32(user.LoginInfo.Dw018);
        maintainer.Queue.Push(request);
        return ShardResults.Ok;
    }

    /// <summary>
    /// 0x380E {WORD type, ...}: the answers of the shard maintainer (1 a character deleted for
    /// good, 3 the restore result) and of the crest uploader (5 guild, 6 alliance).
    /// </summary>
    private void OnMsg_380E(Msg msg, uint dwRelayID, uint dwContext)
    {
        ushort wType = msg.ReadUInt16();
        switch (wType)
        {
            case MaintainerTypes.Removed:
            {
                // The user's lobby, the GlobalManager (0x620F), the guild and the camp forget it.
                uint dwJID = msg.ReadUInt32();
                uint dwCharID = msg.ReadUInt32();
                uint dwGuildID = msg.ReadUInt32();
                string name = msg.ReadString();
                User? user = Users.FindUserByJID(dwJID);
                // A connected account may not have loaded its lobby list yet; the maintainer
                // captured the name, so the GlobalManager still gets 0x620F.
                if (user != null && user.RemoveCharacterByID(dwCharID) is { } removedName)
                {
                    if (user.State == UserStates.Lobby)
                    {
                        Msg ack = MsgExtensions.Build2209(ShardOpcodes.CharLobbyAck, user.LoginInfo.ClientSessionID)
                            .WriteByte(LobbyActions.Removed).WriteByte(1).WriteString(removedName);
                        SendToSession(user.LoginInfo.AgentSessionID, ack);
                    }
                    name = removedName;
                }
                Msg removed = new Msg(ShardOpcodes.CharDeleteReq).WriteUInt16(ShardID).WriteUInt32(dwJID).WriteString(name);
                if (!RelayMsgToBody(removed, GlobalManagerID, 0, 0, dwJID))
                    Log.Printf(LogFlags.Fatal, "Division Manager Relay Msg Failed!!! (5881)");
                if (dwGuildID != 0)
                    _services.Guilds.RemoveMember(dwGuildID, dwCharID, 3);
                if (_services.TrainingCamps.FindCampByChar(dwCharID) is { } camp)
                    _services.TrainingCamps.KickMember(3, camp.GetID(), dwCharID);
                break;
            }
            case MaintainerTypes.RestoreResult:
            {
                uint dwJID = msg.ReadUInt32();
                uint dwCharID = msg.ReadUInt32();
                byte byResult = msg.ReadByte();
                User? user = Users.FindUserByJID(dwJID);
                if (user == null)
                    break;
                if (user.State != UserStates.StepRestore)
                {
                    DisconnectUser(dwJID, 6);
                    break;
                }
                if (byResult == 1)
                    user.CancelCharDeletion(dwCharID);
                user.SetState(UserStates.Lobby);
                Msg ack = MsgExtensions.Build2209(ShardOpcodes.CharLobbyAck, user.LoginInfo.ClientSessionID).WriteByte(LobbyActions.Restore);
                if (byResult == 1)
                    ack.WriteByte(1);
                else
                    ack.WriteByte(2).WriteByte(msg.ReadByte());
                SendToSession(user.LoginInfo.AgentSessionID, ack);
                break;
            }
            case MaintainerTypes.GuildCrest:
            case MaintainerTypes.AllianceCrest:
            {
                uint dwRequestID = msg.ReadUInt32();
                uint dwSessionID = msg.ReadUInt32();
                uint dwID = msg.ReadUInt32();
                uint dwCrestRev = msg.ReadUInt32();
                byte byResult = msg.ReadByte();
                if (byResult == 2)
                    _services.Guilds.SendCrestError(dwRequestID, dwSessionID);
                else
                    _services.Guilds.OnCrestRevUpdate((byte)(wType != MaintainerTypes.GuildCrest ? 2 : 1), dwRequestID, dwSessionID, dwID, (int)dwCrestRev);
                break;
            }
        }
    }
}
