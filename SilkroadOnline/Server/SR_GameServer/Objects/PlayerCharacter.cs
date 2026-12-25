using System.Numerics;
using JmxVsro.GameServer.Login;
using JmxVsro.GameServer.Net;
using JmxVsro.GameServer.Timing;
using JmxVsro.GameServer.Util;
using JmxVsro.NavMesh;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Shard;

namespace JmxVsro.GameServer.Objects;

/// <summary>The values of a player's life state byte +0x11 (<see cref="PlayerCharacter.WorldState"/>).</summary>
public static class PlayerWorldState
{
    /// <summary>Not in the world yet.</summary>
    public const byte None = 0;
    /// <summary>In the world for its client (CGObjPC::OnTownGuardCreated).</summary>
    public const byte InWorld = 1;
    /// <summary>Logged out to move to another game server (reason 2).</summary>
    public const byte Moving = 2;
    /// <summary>Logged out to move to another game server, entering there directly (reason 3).</summary>
    public const byte MovingDirect = 3;
    /// <summary>Logged out.</summary>
    public const byte LoggedOut = 5;
}

/// <summary>
/// A player character (CGObjPC, GObjPC.cpp; made by CGObjFactory::CreateNPC with type
/// 0x00010001 from the loaded character data): its record, its command source and the login steps
/// the lobby and the game run on it.
/// </summary>
/// <remarks>
/// Phase 2 part 2 grows this class step by step. This step has what the login needs: the record,
/// the command source, the enter-game value, the enter-world data (0x3020) and the place of the
/// record. The character data packet (0x3013, its inventory, skills, masteries and quests), the
/// spawn data and the save come with the next step; the commands (<see cref="OnCmd"/>) with part 3.
/// </remarks>
public sealed class PlayerCharacter : PlayerObject
{
    /// <summary>The enter-world data to the client: DWORD game ID, WORD day, BYTE hour, BYTE minute.</summary>
    public const ushort MsgEnterWorldData = 0x3020;
    /// <summary>The layer of a world the player enters (the sub-ID of the world region, CGame::EnterWorld).</summary>
    public const ushort EnterLayer = 1;

    private readonly uint _jid;

    /// <summary>The character of the account <paramref name="dwJID"/> with its <c>_Char</c> record.</summary>
    public PlayerCharacter(uint dwJID, InstancePC record)
    {
        _jid = dwJID;
        Record = record;
    }

    /// <summary>+0x34 the character record (CInstancePC).</summary>
    public InstancePC Record { get; }
    /// <summary>The character ID of the record.</summary>
    public uint CharID => unchecked((uint)Record.CharID);
    /// <summary>The character name of the record.</summary>
    public string Name => Record.CharName16;
    /// <summary>The HP (the record's until the character data of the next step keeps the live values).</summary>
    public uint HP => unchecked((uint)Record.HP);
    /// <inheritdoc/>
    public override uint JID => _jid;

    /// <summary>CGObjChar +m_pCmdSource: the command source, null before the lobby attached one.</summary>
    public CommandSource? CommandSource { get; private set; }
    /// <summary>The login data of the command source.</summary>
    public GameUserInfo? UserInfo => CommandSource?.Info;

    /// <summary>The drop rate of the meter rate (m_fDropRate; <see cref="SetEnterGameValue"/>).</summary>
    public float DropRate { get; private set; } = 1f;
    /// <summary>+0x1CD0 the party matching entry of a server move (copied from the lobby entry).</summary>
    public uint PartyMatchingID { get; set; }
    /// <summary>
    /// The life state byte +0x11 (SetStateByte11, <see cref="PlayerWorldState"/>): 1 while the player
    /// is in the world for its client; the logout sets 2 / 3 (a move to another game server, which
    /// makes the lobby mode of the save 2 / 3) or 5.
    /// </summary>
    public byte WorldState { get; set; }
    /// <summary>sub_4E5940 (IsStateByte11Set): the world state is 1.</summary>
    public override bool IsSpawnedForClient => WorldState == PlayerWorldState.InWorld;

    /// <summary>
    /// CGObjChar::SetCmdSource (slot 308, 0x4A72B0): the command source, whose login data also gives
    /// the client address. A second source is refused (the original asserts).
    /// </summary>
    public bool AttachCommandSource(CommandSource source, IAgentLink? link)
    {
        if (CommandSource != null)
        {
            Diagnostics.AssertFail("CGObjChar::SetCmdSource: has a source");
            return false;
        }
        CommandSource = source;
        Client = new ClientAddress(source.Info.AgentSession, source.Info.ClientID);
        Link = link;
        return true;
    }

    /// <summary>The command source is gone (the player keeps no client address).</summary>
    public CommandSource? DetachCommandSource()
    {
        CommandSource? source = CommandSource;
        CommandSource = null;
        Client = null;
        return source;
    }

    /// <summary>
    /// CGObjPC::SetEnterGameValue (sub_4E4F40; 0x7803): the seconds the account played today. Past
    /// the first meter rate hour the drop rate is 0.5, past the second 0.
    /// </summary>
    public void SetEnterGameValue(ushort wValue, MeterRateConfig meterRate)
    {
        if (wValue > 3600 * meterRate.FirstHour)
            DropRate = wValue > 3600 * meterRate.SecondHour ? 0f : 0.5f;
        else
            DropRate = 1f;
    }

    /// <summary>CGObjPC::SendEnterWorldData (0x3020): the game ID and the game time to the client.</summary>
    public void SendEnterWorldData(GameTime time)
    {
        Msg? msg = AllocClientMsg(MsgEnterWorldData);
        if (msg == null)
            return;
        msg.WriteUInt32(GameID);
        time.Write(msg);
        SendClientMsg(msg);
    }

    /// <summary>
    /// CGObjPC::PrepareEnterWorld (0x34A5, the character data 0x3013, 0x34A6): the character data to
    /// the client. The packet comes with the next step of part 2 (no login reaches it before: the
    /// production loader comes with it).
    /// </summary>
    public void PrepareEnterWorld()
    {
    }

    /// <summary>+0x2300: the DWORD of 0x6903 (the billing of Phase 9 reads it).</summary>
    public uint BillingExtra { get; set; }

    /// <summary>
    /// The place of the record (LatestRegion, PosX/Y/Z), its cell resolved when the player enters
    /// the world.
    /// </summary>
    public NavPlace RecordPlace => new()
    {
        Region = new RegionId(unchecked((ushort)Record.LatestRegion)),
        Position = new Vector3(Record.PosX, Record.PosY, Record.PosZ),
    };

    /// <summary>The world of the record (WorldID).</summary>
    public ushort RecordWorldID => unchecked((ushort)Record.WorldID);

    /// <summary>
    /// CGObjPC::PrepareWorldEntry: the angle the player enters the world with (the record keeps
    /// none; the character data of the next step restores it).
    /// </summary>
    public float PrepareWorldEntry() => Angle;

    /// <summary>CGObjChar::OnCmd: a client packet of the player (the handlers come with part 3).</summary>
    public void OnCmd(Msg msg)
    {
    }

    /// <summary>
    /// CGObjPC::WriteMoveState (slot 292): what the next game server of a moving player needs, after
    /// the 0x7005 mode. The server move of part 3 writes it; nothing until then.
    /// </summary>
    public void WriteMoveState(Msg msg, byte byMode)
    {
    }

    /// <summary>The spawn data of a player (CGObjPC::WriteToStream, mode 2): the next step of part 2.</summary>
    public override void WriteSpawn(SpawnWriter writer) =>
        throw new NotSupportedException("the spawn data of a player comes with Phase 2 part 2, step (b)");
}
