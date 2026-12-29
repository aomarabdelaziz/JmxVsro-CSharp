using System.Globalization;
using System.Numerics;
using JmxVsro.GameServer.Objects;
using JmxVsro.NavMesh;
using JmxVsro.ServerCommon.Guilds;
using JmxVsro.GameServer.Objects.TimedJobs;
using JmxVsro.GameServer.Social.CallUser;
using JmxVsro.GameServer.Social.Guilds;
using JmxVsro.GameServer.Social.Messenger;
using JmxVsro.GameServer.Util;
using JmxVsro.GameServer.World;
using JmxVsro.ServerCommon.Reference;
using JmxVsro.ServerCommon.Shard;

namespace JmxVsro.GameServer;

// The shard manager's packets of CGame::OnUnhandledMsg (Game.cpp) that carry no feature of their
// own: the relays to a player (0x7C00, 0x3C01, 0xB11B, 0xB808), the GM commands the shard manager
// passes on (0x780B), the punishment (0x3C04), the play time (0x3122), the special goods sale
// (0x38E9), the exp ratio event (0x3C90), the suspected users (0x3CC3) and the monster spawn
// (0x34BB).
public sealed partial class Game
{
    /// <summary>The world notice (0x300C) of the shard's events.</summary>
    private const ushort MsgWorldNotice = 0x300C;

    // ---------------------------------------------------------------------------------------
    // 0x7C00: the relayed request of another player

    /// <summary>
    /// GameMsg_7C00_AuthorizeReq (sub_415EB0): {WORD opcode, DWORD JID, payload} for the client of
    /// the player. A guild recall (0x7030) to a player blocked by the quest flag 0x20000 or
    /// teleporting is dropped. The party call (0x751A) is checked first (an error goes back as
    /// 0x3D02 {JID, 0xB51A, 2, error}); the check of the instance entry (0x7D1B) is answered here
    /// as 0xBD1B through 0xBC00. Anything else is relayed unchanged.
    /// </summary>
    public void OnShardAuthorizeReq(Msg msg)
    {
        ushort wOpcode = msg.ReadUInt16();
        uint dwJID = msg.ReadUInt32();
        if (FindPlayerByJID(dwJID) is not { } pc)
        {
            msg.SkipRemaining();
            return;
        }
        if (wOpcode == 0x7030 && (pc.IsQuestBlocked(0x20000) || pc.TeleportState != 0))
            return;

        if (wOpcode == CallUserOpcodes.PartyCallMemberReq)
        {
            if (!CheckPartyCallEntry(pc, msg))
                return;
        }
        else if (wOpcode == CallUserOpcodes.TransactionPartyCall)
        {
            AnswerInstanceEnterCheck(pc, dwJID, msg);
            return;
        }

        if (pc.AllocClientMsg(wOpcode) is { } relay)
        {
            relay.WriteBytes(msg.UnreadSpan);
            pc.SendClientMsg(relay);
        }
        msg.SkipRemaining();
    }

    /// <summary>
    /// The 0x751A part of sub_415EB0: {DWORD, DWORD caller JID, DWORD world / layer, DWORD, string,
    /// BYTE count}; the DWORDs and the string go back to the end of the packet (the client gets
    /// them). False (the error sent to the caller) when the player cannot enter.
    /// </summary>
    private bool CheckPartyCallEntry(PlayerCharacter pc, Msg msg)
    {
        uint dwValue1 = msg.ReadUInt32();
        uint dwCaller = msg.ReadUInt32();
        uint dwWorld = msg.ReadUInt32();
        uint dwValue4 = msg.ReadUInt32();
        string text = msg.ReadString();
        byte byCount = msg.ReadByte();
        msg.WriteUInt32(dwValue1).WriteUInt32(dwCaller).WriteUInt32(dwValue4).WriteString(text);

        ushort wWorldID = (ushort)dwWorld;
        ushort wInstanceID = (ushort)(dwWorld >> 16);
        if (Worlds.FindWorld(wWorldID) is not { } world || world.GetLayer(wInstanceID) is not { } layer)
            return SendInstanceEnterError(dwCaller, 2);
        int nGroup = WorldGroupOf(wWorldID);
        if (nGroup != 0 && pc.TimedJobMgr.HasJobWithID(TimedJobCategory.EnterWorldGroup, nGroup)
            && pc.TimedJobMgr.FindJobWithID(TimedJobCategory.EnterWorldGroup, nGroup) is { } ticket
            && unchecked((uint)ticket.Data1) != layer.InstanceID)
            return SendInstanceEnterError(dwCaller, 0x1C32);
        if (dwWorld == WorldLayerOf(pc))
            return SendInstanceEnterError(dwCaller, CallUserError.SameWorld);
        if (IsOnBattleField(pc))
            return SendInstanceEnterError(dwCaller, 0x1C37);
        short nLimit = world.Ref.WorldMaxUserCount;
        if (nLimit != 0 && (ushort)nLimit <= byCount)
            return SendInstanceEnterError(dwCaller, 0x1C25);
        byte byResult = world.CheckEnter(pc, wInstanceID);
        if (byResult != 1)
            return SendInstanceEnterError(dwCaller, CallUserManager.ToErrorCode(byResult));
        if (pc.State[PlayerStateByte.State0D] != 0)
            return SendInstanceEnterError(dwCaller, 0x1C38);
        if (pc.GuildHostileCount != 0)
            return SendInstanceEnterError(dwCaller, 0x1C39);
        if (!Worlds.CanReturnTo(pc.WorldID))
            return SendInstanceEnterError(dwCaller, 0x1C37);
        if (pc.LifeState == 2)
            return SendInstanceEnterError(dwCaller, 0x1C36);
        if (pc.State[PlayerStateByte.Stall] != 0)
            return SendInstanceEnterError(dwCaller, CallUserError.TeleportState);
        return true;
    }

    /// <summary>
    /// The 0x7D1B part of sub_415EB0: {DWORD, DWORD, DWORD world / layer, BYTE count}: 1 the player
    /// is in that world already, 2 can enter, 3 cannot; with the minutes left of the player's
    /// entry ticket of the world group. 0xBC00 {the two DWORDs, 0xBD1B, JID, result, level, WORD
    /// minutes} to the shard manager.
    /// </summary>
    private void AnswerInstanceEnterCheck(PlayerCharacter pc, uint dwJID, Msg msg)
    {
        uint dwValue1 = msg.ReadUInt32();
        uint dwValue2 = msg.ReadUInt32();
        uint dwWorld = msg.ReadUInt32();
        byte byCount = msg.ReadByte();
        msg.SkipRemaining();

        int nGroup = WorldGroupOf((ushort)dwWorld);
        ushort wMinutes = 0;
        if (nGroup != 0 && pc.TimedJobMgr.HasJobWithID(TimedJobCategory.EnterWorldGroup, nGroup))
        {
            if (pc.TimedJobMgr.FindJobWithID(TimedJobCategory.EnterWorldGroup, nGroup) is not { } ticket)
                return;
            long nSeconds = (long)ticket.TimeToKeep - TimedJobClock.Of(this).Now;
            wMinutes = unchecked((ushort)(nSeconds / 60));
        }

        byte byResult = 2;
        if (dwWorld == WorldLayerOf(pc))
        {
            byResult = 1;
        }
        else
        {
            if (Worlds.FindWorld((ushort)dwWorld) is not { } world)
                return;
            short nLimit = world.Ref.WorldMaxUserCount;
            if (nLimit != 0 && (ushort)nLimit <= byCount)
                byResult = 3;
            if (world.CheckEnter(pc, (ushort)(dwWorld >> 16)) != 1)
                byResult = 3;
            if (pc.State[PlayerStateByte.Stall] != 0 || IsOnBattleField(pc) || pc.State[PlayerStateByte.State0D] != 0
                || pc.GuildHostileCount != 0 || !Worlds.CanReturnTo(pc.WorldID) || pc.LifeState == 2)
                byResult = 3;
        }

        Msg answer = new(0xBC00);
        answer.WriteUInt32(dwValue1).WriteUInt32(dwValue2).WriteUInt16(0xBD1B)
              .WriteUInt32(dwJID).WriteByte(byResult).WriteByte(pc.Level).WriteUInt16(wMinutes);
        ShardManagerSender(answer);
    }

    /// <summary>SendInstanceEnterError: 0x3D02 {JID, 0xB51A, 2, error} to the shard manager; false.</summary>
    private bool SendInstanceEnterError(uint dwJID, ushort wError)
    {
        Msg msg = new(0x3D02);
        msg.WriteUInt32(dwJID).WriteUInt16(CallUserOpcodes.PartyCallMemberAck).WriteByte(2).WriteUInt16(wError);
        ShardManagerSender(msg);
        return false;
    }

    /// <summary>CReferenceData::GetWorldRefID (sub_425E10): the world group of the world (_RefGameWorldBindGameWorldGroup), 0 without.</summary>
    private int WorldGroupOf(ushort wWorldID) =>
        RefData.GameWorldBindGameWorldGroup.TryGetValue(wWorldID, out RefTriggerBind? bind) ? bind.ID2 : 0;

    /// <summary>The player's {WORD world, WORD layer} as one DWORD.</summary>
    private static uint WorldLayerOf(PlayerCharacter pc) => pc.WorldID | ((uint)pc.LayerID << 16);

    /// <summary>CGObjPC::IsInSpecialState128: the reference region of the player is a battle field.</summary>
    private static bool IsOnBattleField(PlayerCharacter pc) => pc.Region?.Ref?.IsBattleField == 1;

    // ---------------------------------------------------------------------------------------
    // 0x3C01, 0x3C04, 0x3122, 0xB11B: one player

    /// <summary>
    /// GameMsg_3C01_AuthorizeFailed (sub_4169D0): {DWORD JID, WORD request, WORD error}: the answer
    /// of the request ((request &amp; 0x3FFF) | 0x8000) {2, error} to the player; 0x706D also clears
    /// the state byte 7; a request without the bit 0x4000 asserts.
    /// </summary>
    public void OnShardAuthorizeFailed(Msg msg)
    {
        uint dwJID = msg.ReadUInt32();
        ushort wRequest = msg.ReadUInt16();
        ushort wError = msg.ReadUInt16();
        if (FindPlayerByJID(dwJID) is not { } pc)
            return;
        if (wRequest == 0x706D)
            pc.PartyState = 0;
        if ((wRequest & Msg.OpRequest) == 0)
            Diagnostics.AssertFail("GameMsg_3C01_AuthorizeFailed: request " + wRequest.ToString("X4", CultureInfo.InvariantCulture));
        if (pc.AllocClientMsg((ushort)((wRequest & 0x3FFF) | Msg.OpAck)) is { } ack)
            pc.SendClientMsg(ack.WriteByte(2).WriteUInt16(wError));
    }

    /// <summary>
    /// GameMsg_3C04_Punishment (sub_416BD0): {DWORD JID, BYTE 1 {BYTE kind, SYSTEMTIME} / 2 {BYTE
    /// kind}}: the extra value of the kind is set to the time / cleared on the player's command source.
    /// </summary>
    public void OnShardPunishment(Msg msg)
    {
        uint dwJID = msg.ReadUInt32();
        if (FindPlayerByJID(dwJID)?.UserInfo is not { } source)
        {
            msg.SkipRemaining();
            return;
        }
        byte byType = msg.ReadByte();
        if (byType == 1)
        {
            byte byKind = msg.ReadByte();
            Span<uint> values = stackalloc uint[4];
            for (int i = 0; i < values.Length; ++i)
                values[i] = msg.ReadUInt32();
            source.SetExtra(byKind, values);
        }
        else if (byType == 2)
        {
            source.ClearExtra(msg.ReadByte());
        }
    }

    /// <summary>
    /// GameMsg_3122_PlayTime (sub_416D00): {DWORD JID, WORD value}: kept with the player
    /// (SetEnterGameValue), then 0x3122 {value, the two meter rate hours} to the client.
    /// </summary>
    public void OnShardPlayTime(Msg msg)
    {
        uint dwJID = msg.ReadUInt32();
        ushort wValue = msg.ReadUInt16();
        if (FindPlayerByJID(dwJID) is not { } pc)
            return;
        pc.SetEnterGameValue(wValue, _services.MeterRate);
        if (pc.AllocClientMsg(0x3122) is { } note)
            pc.SendClientMsg(note.WriteUInt16(wValue).WriteByte(_services.MeterRate.FirstHour).WriteByte(_services.MeterRate.SecondHour));
    }

    /// <summary>
    /// GameMsg_B11B_RelayToClient (sub_4186D0): {DWORD JID, DWORD game ID, payload}: 0xB11A with the
    /// payload to the player while the ID is still the player's ("pPC is NULL" / "PC is not same").
    /// </summary>
    public void OnShardRelayToClient(Msg msg)
    {
        uint dwJID = msg.ReadUInt32();
        uint dwID = msg.ReadUInt32();
        if (FindPlayerByJID(dwJID) is not { } pc)
        {
            msg.SkipRemaining();
            Diagnostics.Log(LogFlags.FatalToFile, "pPC is NULL");
            return;
        }
        if (dwID != pc.GameID)
        {
            msg.SkipRemaining();
            Diagnostics.Log(LogFlags.FatalToFile, "PC is not same");
            return;
        }
        if (pc.AllocClientMsg(0xB11A) is { } relay)
        {
            relay.WriteBytes(msg.UnreadSpan);
            pc.SendClientMsg(relay);
        }
        msg.SkipRemaining();
    }

    // ---------------------------------------------------------------------------------------
    // 0x38E9, 0x3C90: the shard's events

    /// <summary>
    /// GameMsg_38E9_SpecialGoodsSale (sub_416DB0): {WORD type}: 0x0C09 the sale starts (the shard's
    /// b05 1), 0x0C0A it ends (b05 0), 0x0C08 a notice only, anything else asserts; the type goes to
    /// every player as 0x300C.
    /// </summary>
    public void OnShardSpecialGoodsSale(Msg msg)
    {
        ushort wType = msg.ReadUInt16();
        switch (wType)
        {
            case 0x0C08:
                break;
            case 0x0C09:
                Siege.ShardInfo.B05 = 1;
                Diagnostics.Log(0x1000000, "Started Selling Special Goods");
                break;
            case 0x0C0A:
                Siege.ShardInfo.B05 = 0;
                Diagnostics.Log(0x1000000, "Finished Selling Special Goods");
                break;
            default:
                Diagnostics.AssertFail("GameMsg_38E9_SpecialGoodsSale: type " + wType);
                break;
        }
        Worlds.Broadcast(Map.Multicast, new Msg(MsgWorldNotice).WriteUInt16(wType));
    }

    /// <summary>
    /// GameMsg_OnChangeExpRatioEvent (sub_4187C0): {BYTE type}: 1 both exp ratios 1.2 and the notice
    /// 0x0C0E, 2 both 1.0 and 0x0C0F; another type is logged and an empty 0x300C goes out.
    /// </summary>
    public void OnShardExpRatioEvent(Msg msg)
    {
        Msg notice = new(MsgWorldNotice);
        byte byType = msg.UnreadSize >= 1 ? msg.ReadByte() : (byte)2;
        if (byType == 1)
        {
            Config.SetExpRatios(1.2f);
            notice.WriteUInt16(0x0C0E);
            Diagnostics.Log(LogFlags.FatalToFile, string.Create(CultureInfo.InvariantCulture,
                $"OnChangeExpRatioEvent CHANGE_EXP_RATIO_EVENT_START ({(double)1.2f:F6})"));
        }
        else if (byType == 2)
        {
            Config.SetExpRatios(1.0f);
            notice.WriteUInt16(0x0C0F);
            Diagnostics.Log(LogFlags.FatalToFile, "OnChangeExpRatioEvent CHANGE_EXP_RATIO_EVENT_STOP");
        }
        else
        {
            Diagnostics.Log(LogFlags.FatalToFile, $"OnChangeExpRatioEvent, Unhandled Msg has been detected! ({byType})");
        }
        Worlds.Broadcast(Map.Multicast, notice);
    }

    // ---------------------------------------------------------------------------------------
    // 0x3CC3: the suspected users

    /// <summary>
    /// GameMsg_3CC3_SuspectedUser (sub_419390): {DWORD kind}; kind 0 is OnSuspectUsers (sub_4193D0):
    /// {DWORD 0 register / 1 unregister, DWORD count, count JIDs}, each logged.
    /// </summary>
    public void OnShardSuspectedUser(Msg msg)
    {
        uint dwKind = msg.ReadUInt32();
        if (dwKind != 0)
        {
            msg.SkipRemaining();
            return;
        }
        uint dwType = msg.ReadUInt32();
        uint dwCount = msg.ReadUInt32();
        for (uint i = 0; i < dwCount; ++i)
        {
            uint dwJID = msg.ReadUInt32();
            if (dwType == 0)
            {
                SuspectUsers.RegisterUser(dwJID);
                Diagnostics.Log(LogFlags.Fatal, $"Suspected User has been registered JID : {unchecked((int)dwJID)}");
            }
            else if (dwType == 1)
            {
                SuspectUsers.UnregisterUser(dwJID);
                Diagnostics.Log(LogFlags.Fatal, $"Suspected User has been unregistered JID : {unchecked((int)dwJID)}");
            }
        }
    }

    // ---------------------------------------------------------------------------------------
    // 0x34BB: a monster of the shard manager

    /// <summary>
    /// GameMsg_34BB_SpawnMonster (sub_4193D0 .. ): {string code name, WORD region, float x, y, z}: a
    /// monster (a character of type 1-1-2; another reference asserts) in layer 1 of the field
    /// (INS_DEFAULT; nothing without it), on a region of it that can be entered, within 60 of the
    /// place (kind 3, the unique notice on).
    /// </summary>
    public void OnShardSpawnMonster(Msg msg)
    {
        if (Worlds.FindByCodeName("INS_DEFAULT") is not { } field)
        {
            msg.SkipRemaining();
            return;
        }
        string codeName = msg.ReadString();
        ushort wRegionID = msg.ReadUInt16();
        float x = BitConverter.UInt32BitsToSingle(msg.ReadUInt32());
        float y = BitConverter.UInt32BitsToSingle(msg.ReadUInt32());
        float z = BitConverter.UInt32BitsToSingle(msg.ReadUInt32());
        RefObjCommon? refObj = RefData.FindRefObjByCodeName(codeName);
        ushort wType = refObj?.TypeID ?? 0;
        if (refObj is not RefObjChar refChar || (wType & 2) == 0 || (wType & 0x1C) != 4 || (wType & 0x60) != 0x40)
        {
            Diagnostics.AssertFail("GameMsg_34BB_SpawnMonster: " + codeName);
            return;
        }
        if (field.WorldMap?.FindRegion(wRegionID) is not { CanEnterFlag: true })
            return;
        NavPlace place = new(new RegionId(wRegionID), new Vector3(x, y, z));
        Map.Navigation.ResolveCell(ref place);
        if (place.Cell == null)
            return;
        SpawnMonster(place, 1, 1, refChar, null, null, 0.0f, 60.0f, 3, out _, true);
    }

    // ---------------------------------------------------------------------------------------
    // 0x780B: a GM command the shard manager passes on

    /// <summary>
    /// CGame::OnGMCommand (sub_4154D0): {DWORD value, DWORD GM JID, WORD command, its data}: the
    /// command for a player of this server; the answer 0xB80B {value, JID, command, data} goes back
    /// for 1 (find player), 8 (the player's place) and 31 (an NPC's place) when found. 3 returns a
    /// player to town, 10 sets the game hour, 17 / 18 recall a player / a guild. The GM, when here,
    /// logs the command (LogGMCommand).
    /// </summary>
    public void OnShardGmCommand(Msg msg)
    {
        uint dwValue = msg.ReadUInt32();
        uint dwJID = msg.ReadUInt32();
        ushort wCommand = msg.ReadUInt16();
        Msg answer = new(0xB80B);
        answer.WriteUInt32(dwValue).WriteUInt32(dwJID).WriteUInt16(wCommand);
        PlayerCharacter? gm = FindPlayerByJID(dwJID);
        string log = string.Empty;
        bool bSend = false;
        bool bNoAnswer = false;
        switch ((short)wCommand)
        {
            case 1:
            {
                string name = msg.ReadString();
                if (FindPlayerByName(name) is { Region: { } region } target)
                {
                    Vector3 p = target.Place.Position;
                    string text = Gm($"Pos of {name}: {region.Ref?.AreaName ?? string.Empty} ({p.X:F2}, {p.Y:F2}, {p.Z:F2})");
                    answer.WriteString(text);
                    log = Gm("FindPlayer: " + text);
                }
                else
                {
                    bNoAnswer = true;
                }
                bSend = true;
                break;
            }
            case 3:
            {
                string name = msg.ReadString();
                if (FindPlayerByName(name) is { } target)
                {
                    target.ReturnToTown(this, 0);
                    log = Gm("MoveTargetToTown: " + target.Name);
                }
                break;
            }
            case 8:
            {
                string name = msg.ReadString();
                if (FindPlayerByName(name) is { } target)
                {
                    ushort wRegion = target.Place.Region.Value;
                    Vector3 p = target.Place.Position;
                    answer.WriteUInt16(wRegion).WriteSingle(p.X).WriteSingle(p.Y).WriteSingle(p.Z).WriteUInt16(target.WorldID);
                    log = Gm($"MoveToPlayer: {target.Name} [WorldID({target.WorldID}), RegionID({wRegion}), ({p.X:F6}, {p.Y:F6}, {p.Z:F6})]");
                }
                else
                {
                    bNoAnswer = true;
                }
                bSend = true;
                break;
            }
            case 10:
            {
                byte byHour = msg.ReadByte();
                SetHour(byHour);
                log = Gm($"SetTime: {byHour}");
                break;
            }
            case 17:
            {
                string name = msg.ReadString();
                ushort wRegion = msg.ReadUInt16();
                Vector3 pos = ReadVector(msg);
                uint dwWorldRegion = msg.ReadUInt32();
                if (FindPlayerByName(name) is { } target)
                    MovePlayer(target, (ushort)dwWorldRegion, (ushort)(dwWorldRegion >> 16), wRegion, pos, 2);
                log = Gm($"Recall Charactor[{name}] To REGION[{wRegion}] POS[{pos.X:F2},{pos.Y:F2},{pos.Z:F2}]");
                break;
            }
            case 18:
            {
                uint dwGuildID = msg.ReadUInt32();
                ushort wRegion = msg.ReadUInt16();
                Vector3 pos = ReadVector(msg);
                if (Guilds.FindGuild(dwGuildID) is { } guild)
                {
                    RecallGuild(guild, pos, wRegion);
                    log = Gm($"Recall Guild[{guild.Name}] To REGION[{wRegion}] POS[{pos.X:F2},{pos.Y:F2},{pos.Z:F2}]");
                }
                break;
            }
            case 31:
            {
                bNoAnswer = true;
                string codeName = msg.ReadString();
                if (codeName.Length != 0 && FindObjectByCodeName(codeName) is { } obj
                    && Worlds.FindWorld(obj.WorldID) is { } world && world.Ref.Type == 0)
                {
                    ushort wRegion = obj.Place.Region.Value;
                    Vector3 p = obj.Place.Position;
                    answer.WriteUInt16(wRegion).WriteSingle(p.X).WriteSingle(p.Y).WriteSingle(p.Z).WriteUInt16(obj.WorldID);
                    bNoAnswer = false;
                    string objName = (obj as PlayerCharacter)?.Name ?? obj.Ref?.CodeName128 ?? string.Empty;
                    log = Gm($"MoveToNPC: {objName} [WorldID({obj.WorldID}), RegionID({wRegion}), ({p.X:F6}, {p.Y:F6}, {p.Z:F6})]");
                }
                bSend = true;
                break;
            }
        }
        if (bSend && !bNoAnswer)
            ShardManagerSender(answer);
        msg.SkipRemaining();
        if (gm != null)
            JmxVsro.GameServer.Commands.Gm.GmCommands.LogGmCommand(this, gm, log);
    }

    /// <summary>
    /// CGame::SetHour (sub_412BE0): the hour (23 at most) with the current day and minute; the map
    /// gets the new time (CMap::OnTimeChanged, forced).
    /// </summary>
    public void SetHour(byte byHour)
    {
        if (byHour >= 23)
            byHour = 23;
        Time.SetTime(Time.Day, byHour, Time.Minute);
        Time.Hour = byHour;
        Map.OnTimeChanged(Time, true);
    }

    /// <summary>CGuild::Recall (Guild.cpp:1795): every member playing here moves to the place in layer 1 of world 1 (mode 2).</summary>
    private void RecallGuild(Guild guild, Vector3 pos, ushort wRegionID)
    {
        foreach (GuildMember member in guild.Members.Values)
        {
            if (member.Record is { } record && FindPlayerByName(record.CharName) is { } pc)
                MovePlayer(pc, 1, 1, wRegionID, pos, 2);
        }
    }

    private static Vector3 ReadVector(Msg msg)
    {
        float x = BitConverter.UInt32BitsToSingle(msg.ReadUInt32());
        float y = BitConverter.UInt32BitsToSingle(msg.ReadUInt32());
        float z = BitConverter.UInt32BitsToSingle(msg.ReadUInt32());
        return new Vector3(x, y, z);
    }

    // FormatChecked into the 0x200 / 0x400 buffers: the text, cut to 511 characters.
    private static string Gm(FormattableString text)
    {
        string s = text.ToString(CultureInfo.InvariantCulture);
        return s.Length < 0x200 ? s : s[..0x1FF];
    }

    private static string Gm(string text) => text.Length < 0x200 ? text : text[..0x1FF];

    // ---------------------------------------------------------------------------------------
    // 0xB808: the shard's sub-messages

    /// <summary>
    /// CGame::OnShardMsg (sub_414890): {WORD opcode, its data}: 0xAA00 a silk update
    /// (<see cref="OnShardSilkUpdate"/>), 0x300C a notice, 0xB010 a GM answer, 0x7025 / 0xB025 the
    /// shard's messenger; 0xB832 does nothing.
    /// </summary>
    public void OnShardSubMsg(Msg msg)
    {
        ushort wOpcode = msg.ReadUInt16();
        switch (wOpcode)
        {
            case 0xAA00:
                OnShardSilkUpdate(msg);
                break;
            case MsgWorldNotice:
                OnShardNotice(msg);
                break;
            case 0xB010:
                OnShardGmCommandAck(msg);
                break;
            case 0x7025:
            case 0xB025:
                OnShardChat(msg, wOpcode);
                break;
        }
        msg.SkipRemaining();
    }

    /// <summary>
    /// CGame::OnShardMsg_300C_Notice (sub_414970): a unique monster appeared (0x0C05 {DWORD ref,
    /// WORD region, x, y, z}: 0x300C {0x0C05, ref} and "Unique Monster Entered! ..."), was killed
    /// (0x0C06 {DWORD ref, string killer}: 0x300C {0x0C06, ref, killer} and "Unique Monster
    /// Killed! ..."), or a text notice (0x0C16 {string}); the notice goes to every player. Another
    /// kind does nothing.
    /// </summary>
    private void OnShardNotice(Msg msg)
    {
        ushort wKind = msg.ReadUInt16();
        Msg notice = new(MsgWorldNotice);
        switch (wKind)
        {
            case 0x0C05:
            {
                uint dwRefObjID = msg.ReadUInt32();
                ushort wRegionID = msg.ReadUInt16();
                Vector3 p = ReadVector(msg);
                notice.WriteUInt16(wKind).WriteUInt32(dwRefObjID);
                string name = RefData.FindRefObj(unchecked((int)dwRefObjID))?.CodeName128 ?? "UnknownUnique";
                Diagnostics.Log(LogFlags.FatalToFile, string.Create(CultureInfo.InvariantCulture,
                    $"Unique Monster Entered! UNIQUE[{name}] POS[rid:{(short)wRegionID} ({p.X:F2},{p.Y:F2},{p.Z:F2})]"));
                break;
            }
            case 0x0C06:
            {
                uint dwRefObjID = msg.ReadUInt32();
                string killer = msg.ReadString();
                notice.WriteUInt16(wKind).WriteUInt32(dwRefObjID).WriteString(killer);
                string name = RefData.FindRefObj(unchecked((int)dwRefObjID))?.CodeName128 ?? "UnknownUnique";
                Diagnostics.Log(LogFlags.FatalToFile, $"Unique Monster Killed! UNIQUE[{name}] by [{killer}]");
                break;
            }
            case 0x0C16:
                notice.WriteUInt16(wKind).WriteString(msg.ReadString());
                break;
            default:
                return;
        }
        Worlds.Broadcast(Map.Multicast, notice);
    }

    /// <summary>
    /// CGame::OnShardMsg_B010_GMCommandAck (sub_4152E0): {DWORD JID, WORD type}: 1 {string} goes to
    /// the GM as 0xB010 {1, type, text}; 8 / 31 {WORD region, x, y, z, WORD world} move the GM there
    /// (layer 1, mode 2; world 0xFFFF asserts).
    /// </summary>
    private void OnShardGmCommandAck(Msg msg)
    {
        uint dwJID = msg.ReadUInt32();
        ushort wType = msg.ReadUInt16();
        if (FindPlayerByJID(dwJID) is not { } pc)
            return;
        if (wType == 1)
        {
            string text = msg.ReadString();
            if (pc.AllocClientMsg(0xB010) is { } ack)
                pc.SendClientMsg(ack.WriteByte(1).WriteUInt16(wType).WriteString(text));
        }
        else if (wType == 8 || wType == 31)
        {
            ushort wRegionID = msg.ReadUInt16();
            Vector3 pos = ReadVector(msg);
            ushort wWorldID = msg.ReadUInt16();
            if (wWorldID == 0xFFFF)
                Diagnostics.AssertFail("CGame::OnShardMsg_B010_GMCommandAck: world");
            MovePlayer(pc, wWorldID, 1, wRegionID, pos, 2);
        }
    }

    /// <summary>
    /// CGame::OnShardMsg_7025_Chat (sub_414E40): 0x7025 {BYTE type}: 2 {JID, sender, text} a
    /// whisper to the player unless the sender is blocked (0x3026 {2, sender, text}); 6 {sender,
    /// text} and 7 {text} a notice to every player (0x3026 {type, ...}). 0xB025 {BYTE 2, WORD
    /// result, DWORD JID, BYTE value}: the answer of the player's message (0xB025 {1} or {2,
    /// result}, then {2, value}); another type asserts.
    /// </summary>
    private void OnShardChat(Msg msg, ushort wOpcode)
    {
        byte byType = msg.ReadByte();
        if (wOpcode == 0x7025)
        {
            if (byType == 2)
            {
                uint dwJID = msg.ReadUInt32();
                if (FindPlayerByJID(dwJID) is not { } pc)
                    return;
                string sender = msg.ReadString();
                string text = msg.ReadString();
                if (WhisperManager.Find(pc, sender) != 2 && pc.AllocClientMsg(0x3026) is { } chat)
                    pc.SendClientMsg(chat.WriteByte(2).WriteString(sender).WriteString(text));
            }
            else if (byType == 6)
            {
                string sender = msg.ReadString();
                string text = msg.ReadString();
                Worlds.Broadcast(Map.Multicast, new Msg(0x3026).WriteByte(6).WriteString(sender).WriteString(text));
            }
            else if (byType == 7)
            {
                Worlds.Broadcast(Map.Multicast, new Msg(0x3026).WriteByte(7).WriteString(msg.ReadString()));
            }
            return;
        }
        if (byType != 2)
        {
            Diagnostics.AssertFail("CGame::OnShardMsg_7025_Chat: 0xB025 type " + byType);
            return;
        }
        ushort wResult = msg.ReadUInt16();
        uint dwTarget = msg.ReadUInt32();
        byte byValue = msg.ReadByte();
        if (FindPlayerByJID(dwTarget) is not { } player || player.AllocClientMsg(0xB025) is not { } answer)
            return;
        if (wResult == 1)
            answer.WriteByte(1);
        else
            answer.WriteByte(2).WriteUInt16(wResult);
        player.SendClientMsg(answer.WriteByte(byType).WriteByte(byValue));
    }
}
