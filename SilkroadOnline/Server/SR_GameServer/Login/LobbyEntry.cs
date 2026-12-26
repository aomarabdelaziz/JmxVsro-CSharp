using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Login;

/// <summary>The results of the login steps: the WORD error of the answers (MainProcess.h GS_LOGIN_*).</summary>
public static class LoginResult
{
    /// <summary>GS_LOGIN_OK.</summary>
    public const ushort Ok = 0x401;
    /// <summary>GS_LOGIN_NO_ENTRY: no lobby entry or no character.</summary>
    public const ushort NoEntry = 0x407;
    /// <summary>GS_LOGIN_BAD_SEQUENCE: the step does not fit the state of the entry.</summary>
    public const ushort BadSequence = 0x40E;
    /// <summary>The JID is in the lobby already, or playing (CLobby::CanEnter).</summary>
    public const ushort Duplicated = 0x411;
    /// <summary>The entry could not be made or entered.</summary>
    public const ushort EntryFailed = 0x415;
    /// <summary>GS_LOGIN_ENTER_WORLD_FAILED.</summary>
    public const ushort EnterWorldFailed = 0x416;
    /// <summary>The character data could not be loaded, or the character not made from it.</summary>
    public const ushort LoadFailed = 0x417;
    /// <summary>No running agent server of the client.</summary>
    public const ushort NoAgentSession = 0x418;
}

/// <summary>The 0x7802 modes of an entry (LobbyEntry +0x140).</summary>
public static class LoginMode
{
    /// <summary>A login from the character selection.</summary>
    public const byte Login = 1;
    /// <summary>A player moving here from another game server (the party follows).</summary>
    public const byte Move = 2;
    /// <summary>A player moving here that enters the world without a client round trip.</summary>
    public const byte MoveDirect = 3;
    /// <summary>The save of a player that left the world (no client to reset).</summary>
    public const byte Logout = 4;
}

/// <summary>The steps of an entry (LobbyEntry +0x144).</summary>
public enum LobbyState
{
    /// <summary>Just made.</summary>
    New = -1,
    /// <summary>The character data is loading.</summary>
    Loading = 0,
    /// <summary>The character is made and waits for 0x7803.</summary>
    Prepared = 1,
    /// <summary>The character data went to the client, which answers 0x3012.</summary>
    CharDataSent = 2,
    /// <summary>A player that left the world while its data is saved.</summary>
    Saving = 3,
}

/// <summary>
/// One player of the lobby (LobbyEntry, Lobby.h; 0x158 bytes): the login data of the 0x7802 request
/// until the player is in the game world, or a player that left the world while its data is saved.
/// </summary>
public sealed class LobbyEntry
{
    /// <summary>An entry waits this long for 0x3012 (s) before the lobby drops it.</summary>
    public const float StaleSeconds = 300f;

    /// <summary>+004 the seconds since the character data was sent.</summary>
    public float Elapsed { get; set; }
    /// <summary>+008 the relay of the shard manager's step this entry answers (0x7802, then 0x7803).</summary>
    public uint RelayID { get; set; }
    /// <summary>+00C the login data.</summary>
    public GameUserInfo Info { get; private set; } = new();
    /// <summary>+138 the character, null until it is loaded, and again once it is in the world.</summary>
    public PlayerCharacter? Player { get; set; }
    /// <summary>+13C the 0x7802 packet: modes 2 and 3 read the party after the character is loaded.</summary>
    public Msg? Request { get; private set; }
    /// <summary>+140 the 0x7802 mode (<see cref="LoginMode"/>).</summary>
    public byte Mode { get; private set; }
    /// <summary>+144 the step.</summary>
    public LobbyState State { get; set; } = LobbyState.New;
    /// <summary>+148 the party of modes 2 and 3.</summary>
    public uint PartyID { get; set; }
    /// <summary>+14C the party matching entry of modes 2 and 3.</summary>
    public uint PartyMatchingID { get; set; }
    /// <summary>+150 the tick of the 0x7802.</summary>
    public uint PrepareTick { get; private set; }
    /// <summary>+154 the tick of the last step.</summary>
    public uint LastTick { get; set; }

    /// <summary>
    /// sub_437030: the entry of a 0x7802 request; the packet is kept (and marked
    /// <see cref="Msg.Retained"/>: modes 2 and 3 read the rest of it later).
    /// </summary>
    public bool Create(Msg request, GameUserInfo info, byte byMode, uint dwTick)
    {
        Info = info;
        Elapsed = 0f;
        Request = request;
        request.Retained = true;
        Mode = byMode;
        State = LobbyState.Loading;
        PrepareTick = dwTick;
        return true;
    }

    /// <summary>sub_4370A0: the entry of a player that left the world (state 3).</summary>
    public bool CreateForPlayer(PlayerCharacter player, byte byMode, uint dwTick)
    {
        Info.JID = player.JID;
        Elapsed = 0f;
        Mode = byMode;
        State = LobbyState.Saving;
        PrepareTick = dwTick;
        Player = player;
        return true;
    }

    /// <summary>sub_4370E0: the seconds are added; true once the entry is older than 300 s.</summary>
    public bool AddElapsed(float fElapsed)
    {
        Elapsed += fElapsed;
        return Elapsed > StaleSeconds;
    }

    /// <summary>
    /// sub_437110: the reason the player enters the world with: mode 1 -> 1, mode 2 -> 2 (dead) or 3
    /// (alive), mode 3 -> 4; mode 4 asserts, other modes 0.
    /// </summary>
    public byte GetEnterFlag()
    {
        switch (Mode)
        {
            case LoginMode.Login:
                return 1;
            case LoginMode.Move:
                return (byte)((Player?.HP ?? 0) != 0 ? 3 : 2);
            case LoginMode.MoveDirect:
                return 4;
            case LoginMode.Logout:
                Diagnostics.AssertFail("LobbyEntry::GetEnterFlag: mode 4");
                return 0;
            default:
                return 0;
        }
    }

    /// <summary>
    /// ~LobbyEntry (sub_436FB0): the character (when it still belongs to the entry) leaves the game
    /// through <paramref name="removePlayer"/>, the packet is let go, the counters are reset.
    /// </summary>
    public void Destroy(Action<PlayerCharacter> removePlayer, uint dwTick)
    {
        if (Player != null)
        {
            removePlayer(Player);
            Player = null;
        }
        Request = null;
        Elapsed = 0f;
        LastTick = dwTick;
        Mode = 0;
    }
}
