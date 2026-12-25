namespace JmxVsro.GameServer.Protocol;

/// <summary>The opcodes of the main process of SR_GameServer (MainProcess.h, GS_MSG_*).</summary>
public static class GameOpcodes
{
    /// <summary>GS_MSG_SWITCH_SESSION_REQ (agent): DWORD JID, DWORD agent session.</summary>
    public const ushort SwitchSessionReq = 0x6208;
    /// <summary>GS_MSG_SWITCH_SESSION_ACK: BYTE 1 / 2.</summary>
    public const ushort SwitchSessionAck = 0xA208;
    /// <summary>GS_MSG_PREPARE_USER_REQ (shard manager): BYTE mode, the login data.</summary>
    public const ushort PrepareUserReq = 0x7802;
    /// <summary>GS_MSG_PREPARE_USER_ACK: DWORD JID, BYTE 2, WORD error.</summary>
    public const ushort PrepareUserAck = 0xB002;
    /// <summary>GS_MSG_ENTER_GAME_REQ (shard manager): DWORD JID, WORD.</summary>
    public const ushort EnterGameReq = 0x7803;
    /// <summary>GS_MSG_ENTER_GAME_ACK: DWORD JID, {BYTE 1, BYTE mode} / {BYTE 2, WORD error}.</summary>
    public const ushort EnterGameAck = 0xB003;
    /// <summary>GS_MSG_LOGOUT_REQ (shard manager): DWORD JID.</summary>
    public const ushort LogoutReq = 0x7804;
    /// <summary>GS_MSG_LOGOUT_ACK: DWORD JID, BYTE 1.</summary>
    public const ushort LogoutAck = 0xB004;
    /// <summary>GS_MSG_LOGOUT_LOBBY_ACK: DWORD JID, BYTE 4 (the player was in the lobby).</summary>
    public const ushort LogoutLobbyAck = 0x7005;
    /// <summary>GS_MSG_SHARD_INFO (shard manager): the shard information (ShardInfo).</summary>
    public const ushort ShardInfo = 0x3C06;
    /// <summary>GS_MSG_SET_PC_VALUE (shard manager): DWORD JID, DWORD.</summary>
    public const ushort SetPCValue = 0x6903;
    /// <summary>GS_MSG_RELAY_TO_CLIENT (shard manager): DWORD JID, WORD opcode, payload.</summary>
    public const ushort RelayToClient = 0x3D02;
    /// <summary>GS_MSG_OPEN_MARKET (shard manager): DWORD JID, the sold item notice.</summary>
    public const ushort OpenMarketSoldItem = 0x3510;
    /// <summary>GS_MSG_READY_TO_PLAY (client): DWORD JID.</summary>
    public const ushort ReadyToPlay = 0x3012;
    /// <summary>GS_MSG_RESET_CLIENT_ACK: DWORD JID.</summary>
    public const ushort ResetClientAck = 0x34B6;
    /// <summary>GS_MSG_CHAR_DATA_BEGIN: BYTE 1, to the client of a login (mode 1) before its character data.</summary>
    public const ushort CharDataBegin = 0xB001;
    /// <summary>The start of the character data to the client (no payload; CGObjPC::PrepareEnterWorld).</summary>
    public const ushort CharDataStart = 0x34A5;
    /// <summary>A part of the character data to the client (CGObjPC::SendBufferSplit).</summary>
    public const ushort CharData = 0x3013;
    /// <summary>The end of the character data to the client (no payload).</summary>
    public const ushort CharDataEnd = 0x34A6;
    /// <summary>GS_MSG_RESET_CLIENT: WORD region, to the client of a player whose save is done.</summary>
    public const ushort ResetClient = 0x34B5;
    /// <summary>The game world list request to the shard manager (CGameWorldMgr::RequestGameWorlds, no payload).</summary>
    public const ushort GameWorldListReq = 0x7C10;
    /// <summary>The game world layers the shard manager opens on this server (CGameWorldMgr::OnMsgBC10).</summary>
    public const ushort GameWorldList = 0xBC10;
    /// <summary>A package item flag {DWORD key, BYTE value} (CManager_D6A9B0::OnMsg34BA); also its broadcast to the worlds.</summary>
    public const ushort PackageFlag = 0x34BA;
    /// <summary>The climate times of the shard {BYTE n, (DWORD climate, WORD time)[n]} (CMap::OnShardMsg).</summary>
    public const ushort ClimateTimes = 0x3809;
    /// <summary>A game message relayed to the shard manager: {WORD inner opcode, its payload} (a whisper or notice 0x7025, a unique kill 0x300C).</summary>
    public const ushort ShardRelay = 0x7808;
    /// <summary>The chat of a player to its region, or a whisper to its client: {BYTE type, ...} (CGObjChar::OnChatRequest).</summary>
    public const ushort ChatNotice = 0x3026;
    /// <summary>The answer of a chat request: {1 | 2, WORD error}, type, index.</summary>
    public const ushort ChatAck = 0xB025;
    /// <summary>The chat request (and the opcode a relayed whisper or notice carries).</summary>
    public const ushort ChatReq = 0x7025;
    /// <summary>An emotion to the region: {DWORD game ID, BYTE emotion} (CGObjChar::OnEmotionRequest).</summary>
    public const ushort EmotionNotice = 0x3091;
    /// <summary>The logout of a player, relayed to the shard manager in 0x7808: {DWORD JID} (CGObjPC::vf415).</summary>
    public const ushort LogoutNotice = 0x300A;
    /// <summary>The logout request of a player {BYTE mode}; its answer 0xB005 {1, countdown, mode} or {2, error}.</summary>
    public const ushort PlayerLogoutReq = 0x7005, PlayerLogoutAck = 0xB005;
    /// <summary>The cancel of the logout countdown; its answer 0xB006 {1} or {2, 0}.</summary>
    public const ushort LogoutCancelReq = 0x7006, LogoutCancelAck = 0xB006;
}
