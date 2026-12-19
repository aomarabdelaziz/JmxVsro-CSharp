namespace OpenVSRO.ShardManager.Protocol;

/// <summary>The opcodes of the battle arena (BattleArena.cpp) and the flag world (FlagWorld.cpp).</summary>
public static class ArenaOpcodes
{
    /// <summary>OP_BATTLEARENA_NOTICE: shard -&gt; game servers {BYTE type, ...}.</summary>
    public const ushort BattleArenaNotice = 0x34D2;
    /// <summary>OP_BATTLEARENA_CHECK: {BYTE kind, BYTE match, DWORD JID...} to one game server, answered with 0xB4D1.</summary>
    public const ushort BattleArenaCheck = 0x74D1;
    /// <summary>OP_BATTLEARENA_REGISTER_ACK: {BYTE action, DWORD JID, BYTE result, (BYTE kind, BYTE match)}.</summary>
    public const ushort BattleArenaRegisterAck = 0xB4D0;
    /// <summary>OP_FLAGWORLD_NOTICE: shard -&gt; game servers {BYTE type, ...}.</summary>
    public const ushort FlagWorldNotice = 0x34B1;
    /// <summary>OP_FLAGWORLD_LEVEL_REQ: {DWORD JID...} to the game servers of the participants, answered with 0xB4B7.</summary>
    public const ushort FlagWorldLevelReq = 0x74B7;
    /// <summary>OP_FLAGWORLD_REGISTER_ACK: {BYTE type, DWORD JID, BYTE result}.</summary>
    public const ushort FlagWorldRegisterAck = 0xB4B0;
}

/// <summary>The first byte of 0x34D2 (BattleArena.cpp).</summary>
public static class BattleArenaNoticeTypes
{
    /// <summary>JID, world, layer, side.</summary>
    public const byte MemberEntered = 1;
    /// <summary>Kind, begin time, active match flags.</summary>
    public const byte ParticipationBegin = 2;
    /// <summary>Kind.</summary>
    public const byte ParticipationEnd = 3;
    /// <summary>Kind, match (StartGame).</summary>
    public const byte GameStarted = 4;
    /// <summary>Kind.</summary>
    public const byte GameEnd = 5;
    /// <summary>World, layer, kind, match.</summary>
    public const byte LayerOpened = 6;
    /// <summary>World, layer, JID.</summary>
    public const byte MemberAdded = 7;
    /// <summary>JID, ms.</summary>
    public const byte ParticipationTime = 8;
    /// <summary>Kind.</summary>
    public const byte EndPlay = 9;
    /// <summary>World, layer, JID.</summary>
    public const byte MemberRemoved = 11;
    /// <summary>Kind.</summary>
    public const byte FiveMinLeft = 13;
    /// <summary>Kind.</summary>
    public const byte OneMinLeft = 14;
    /// <summary>Kind.</summary>
    public const byte LetsParticipate = 15;
    /// <summary>World, layer, level bracket.</summary>
    public const byte TeamReady = 16;
    /// <summary>Kind.</summary>
    public const byte StopResurrect = 18;
    /// <summary>JID, reason.</summary>
    public const byte Kick = 0xFF;
}

/// <summary>The errors of 0xB4D0 and the kick reasons of 0x34D2 {0xFF, JID, reason}.</summary>
public static class BattleArenaResults
{
    public const byte Invalid = 1;
    public const byte Registered = 2;
    public const byte NotRegistered = 3;
    public const byte NotOpen = 4;
    public const byte PartySize = 14;
    public const byte GuildList = 15;

    /// <summary>Kick: offline or unknown group member (the confirm of a party / guild).</summary>
    public const byte KickOffline = 3;
    /// <summary>Kick: no level bracket.</summary>
    public const byte KickLevel = 5;
    /// <summary>Kick: left over (odd count, too few players).</summary>
    public const byte KickNoPartner = 6;
    /// <summary>Kick: the arena layer could not be opened.</summary>
    public const byte KickNoLayer = 7;
}

/// <summary>The first byte of 0x34B1 (FlagWorld.cpp).</summary>
public static class FlagWorldNoticeTypes
{
    /// <summary>JID, world, layer, side, grade.</summary>
    public const byte Join = 1;
    /// <summary>Begin time.</summary>
    public const byte ParticipationBegin = 2;
    public const byte ParticipationEnd = 3;
    public const byte TeamsDone = 4;
    public const byte GameEnd = 5;
    /// <summary>World, layer.</summary>
    public const byte TeamLayer = 6;
    /// <summary>World, layer, JID.</summary>
    public const byte MemberAdded = 7;
    /// <summary>World, layer, JID.</summary>
    public const byte MemberRemoved = 11;
    public const byte ForceStop = 12;
    public const byte FiveMinLeft = 13;
    public const byte OneMinLeft = 14;
    /// <summary>JID, result.</summary>
    public const byte Result = 0xFF;
}

/// <summary>The results of 0x34B1 {0xFF, JID, result} and of 0xB4B0.</summary>
public static class FlagWorldResults
{
    public const byte Ok = 0;
    public const byte Registered = 2;
    public const byte NotRegistered = 3;
    public const byte NotOpen = 4;
    public const byte BadLevel = 5;
    public const byte NoTeam = 6;
    public const byte NoLayer = 7;
    public const byte Left = 20;
}

/// <summary>The message builders of the battle arena (BattleArena.cpp).</summary>
public static class BattleArenaMessages
{
    /// <summary>AllocNotice: 0x34D2 {type}.</summary>
    public static Msg Notice(byte byType) => new Msg(ArenaOpcodes.BattleArenaNotice).WriteByte(byType);

    /// <summary>WriteTypeAndKind: {type, kind} into a message.</summary>
    public static Msg WriteTypeAndKind(Msg msg, byte byType, byte byKind) => msg.WriteByte(byType).WriteByte(byKind);

    /// <summary>0x34D2 {type, kind}.</summary>
    public static Msg TypeAndKind(byte byType, byte byKind) => Notice(byType).WriteByte(byKind);

    /// <summary>sBattleArenaTeam::AddMember / PopMember: 0x34D2 {7 / 11, world, layer, JID}.</summary>
    public static Msg TeamMember(byte byType, ushort wWorldID, ushort wLayerID, uint dwJID) =>
        Notice(byType).WriteUInt16(wWorldID).WriteUInt16(wLayerID).WriteUInt32(dwJID);

    /// <summary>{2, kind, DWORD begin time, WORD active match flags}.</summary>
    public static Msg WriteParticipationBegin(Msg msg, byte byKind, uint dwTime, ushort wFlags) =>
        WriteTypeAndKind(msg, BattleArenaNoticeTypes.ParticipationBegin, byKind).WriteUInt32(dwTime).WriteUInt16(wFlags);

    /// <summary>0x34D2 {8, JID, DWORD ms} (0x74D0 type 8).</summary>
    public static Msg ParticipationTime(uint dwJID, uint dwTime) =>
        Notice(BattleArenaNoticeTypes.ParticipationTime).WriteUInt32(dwJID).WriteUInt32(dwTime);

    /// <summary>SendRegisterAck_OK (0x66e800): 0xB4D0 {action, JID, 0, kind, match}.</summary>
    public static Msg RegisterAckOk(byte byAction, uint dwJID, byte byKind, byte byMatch) =>
        new Msg(ArenaOpcodes.BattleArenaRegisterAck).WriteByte(byAction).WriteUInt32(dwJID).WriteByte(0).WriteByte(byKind).WriteByte(byMatch);

    /// <summary>SendRegisterAck_Error (0x66e8a0): 0xB4D0 {action, JID, error}.</summary>
    public static Msg RegisterAckError(byte byAction, uint dwJID, byte byError) =>
        new Msg(ArenaOpcodes.BattleArenaRegisterAck).WriteByte(byAction).WriteUInt32(dwJID).WriteByte(byError);

    /// <summary>SendKickUser (0x66e910): 0x34D2 {0xFF, JID, reason}.</summary>
    public static Msg Kick(uint dwJID, byte byReason) =>
        Notice(BattleArenaNoticeTypes.Kick).WriteUInt32(dwJID).WriteByte(byReason);

    /// <summary>StartGame: 0x34D2 {4, kind, match}.</summary>
    public static Msg GameStarted(byte byKind, byte byMatch) =>
        Notice(BattleArenaNoticeTypes.GameStarted).WriteByte(byKind).WriteByte(byMatch);

    /// <summary>0x74D1 {kind, match, first JID} (CArenaCheckBatch).</summary>
    public static Msg Check(byte byKind, byte byMatch, uint dwJID) =>
        new Msg(ArenaOpcodes.BattleArenaCheck).WriteByte(byKind).WriteByte(byMatch).WriteUInt32(dwJID);

    /// <summary>SendLayerOpened: 0x34D2 {6, world, layer, kind, match}.</summary>
    public static Msg LayerOpened(ushort wWorldID, ushort wLayerID, byte byKind, byte byMatch) =>
        Notice(BattleArenaNoticeTypes.LayerOpened).WriteUInt16(wWorldID).WriteUInt16(wLayerID).WriteByte(byKind).WriteByte(byMatch);

    /// <summary>SendMemberEntered: 0x34D2 {1, JID, world, layer, side}.</summary>
    public static Msg MemberEntered(uint dwJID, ushort wWorldID, ushort wLayerID, byte bySide) =>
        Notice(BattleArenaNoticeTypes.MemberEntered).WriteUInt32(dwJID).WriteUInt16(wWorldID).WriteUInt16(wLayerID).WriteByte(bySide);

    /// <summary>SendTeamReady: 0x34D2 {16, world, layer, bracket}.</summary>
    public static Msg TeamReady(ushort wWorldID, ushort wLayerID, byte byBracket) =>
        Notice(BattleArenaNoticeTypes.TeamReady).WriteUInt16(wWorldID).WriteUInt16(wLayerID).WriteByte(byBracket);
}

/// <summary>The message builders of the flag world (FlagWorld.cpp).</summary>
public static class FlagWorldMessages
{
    /// <summary>AllocNotice: 0x34B1 {type}.</summary>
    public static Msg Notice(byte byType) => new Msg(ArenaOpcodes.FlagWorldNotice).WriteByte(byType);

    /// <summary>SendRegisterAck: 0xB4B0 {type, JID, result}.</summary>
    public static Msg RegisterAck(byte byType, uint dwJID, byte byResult) =>
        new Msg(ArenaOpcodes.FlagWorldRegisterAck).WriteByte(byType).WriteUInt32(dwJID).WriteByte(byResult);

    /// <summary>sFlagWorldTeam::AddMember / PopMember: 0x34B1 {7 / 11, world, layer, JID}.</summary>
    public static Msg TeamMember(byte byType, ushort wWorldID, ushort wLayerID, uint dwJID) =>
        Notice(byType).WriteUInt16(wWorldID).WriteUInt16(wLayerID).WriteUInt32(dwJID);

    /// <summary>{2, DWORD begin time}.</summary>
    public static Msg WriteParticipationBegin(Msg msg, uint dwTime) =>
        msg.WriteByte(FlagWorldNoticeTypes.ParticipationBegin).WriteUInt32(dwTime);

    /// <summary>0x34B1 {0xFF, JID, result}.</summary>
    public static Msg Result(uint dwJID, byte byResult) =>
        Notice(FlagWorldNoticeTypes.Result).WriteUInt32(dwJID).WriteByte(byResult);

    /// <summary>0x34B1 {6, world, layer}.</summary>
    public static Msg TeamLayer(ushort wWorldID, ushort wLayerID) =>
        Notice(FlagWorldNoticeTypes.TeamLayer).WriteUInt16(wWorldID).WriteUInt16(wLayerID);

    /// <summary>0x34B1 {1, JID, world, layer, side, grade}.</summary>
    public static Msg Join(uint dwJID, ushort wWorldID, ushort wLayerID, byte bySide, byte byGrade) =>
        Notice(FlagWorldNoticeTypes.Join).WriteUInt32(dwJID).WriteUInt16(wWorldID).WriteUInt16(wLayerID).WriteByte(bySide).WriteByte(byGrade);
}
