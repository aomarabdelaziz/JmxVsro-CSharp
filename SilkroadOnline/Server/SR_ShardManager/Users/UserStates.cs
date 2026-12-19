using OpenVSRO.BSNet;
using OpenVSRO.ServerCommon.Shard;
using OpenVSRO.ShardManager.Worlds;

namespace OpenVSRO.ShardManager.Users;

/// <summary>
/// The states of <see cref="User.State"/> (User.h / ClientManagerWorld1.h): the low WORD is the
/// state, the high WORD the step of the login sequence.
/// </summary>
public static class UserStates
{
    public const ushort StateLobby = 0;
    public const ushort StateEntering = 1;
    public const ushort StateInGame = 2;
    public const ushort StateRestoring = 5;

    /// <summary>MAKELONG(0xFFFF, 0): a reset user.</summary>
    public const uint Idle = 0x0000FFFF;
    /// <summary>MAKELONG(0, 0): in the lobby.</summary>
    public const uint Lobby = 0;
    /// <summary>MAKELONG(2, 0): in game.</summary>
    public const uint InGame = 2;
    /// <summary>MAKELONG(1, 1): 0x7802 sent, waiting for 0xB002.</summary>
    public const uint StepPrepare = 0x00010001;
    /// <summary>MAKELONG(1, 2): 0x7803 sent, waiting for 0xB003.</summary>
    public const uint StepEnter = 0x00020001;
    /// <summary>MAKELONG(3, 3): 0x7804 sent to the game server.</summary>
    public const uint StepLogout = 0x00030003;
    /// <summary>MAKELONG(1, 4): 0x6207 sent to the agent.</summary>
    public const uint StepSwitch = 0x00040001;
    /// <summary>MAKELONG(0, 5): the restore of a character is posted to the shard maintainer.</summary>
    public const uint StepRestore = 0x00050000;
    /// <summary>MAKELONG(0, 8): a shard integration rename job runs.</summary>
    public const uint StepRename = 0x00080000;

    /// <summary>MAKELONG(low, high).</summary>
    public static uint Make(ushort low, ushort high) => low | ((uint)high << 16);

    /// <summary>HIWORD: the step.</summary>
    public static ushort Step(uint dwState) => (ushort)(dwState >> 16);
}

/// <summary>
/// The transactions a user waits for (COverlappedJobProxy, User.h; 0x18 bytes at CUser + 0x218):
/// one entry per (other user, request opcode).
/// </summary>
public sealed class PendingJobList
{
    private readonly List<(uint JID, ushort Opcode)> _pending = [];

    /// <summary>m_nCurrent: the index of the current entry, -1 for none.</summary>
    public int Current { get; set; } = -1;

    /// <summary>The entries.</summary>
    public IReadOnlyList<(uint JID, ushort Opcode)> Entries => _pending;

    /// <summary>COverlappedJobProxy::AddPending (0x4289f0): false while an entry is current or when the pair is listed.</summary>
    public bool Add(uint dwJID, ushort wOpcode)
    {
        if (Current >= 0)
            return false;
        foreach ((uint jid, ushort op) in _pending)
        {
            if (jid == dwJID && op == wOpcode)
                return false;
        }
        _pending.Add((dwJID, wOpcode));
        return true;
    }

    /// <summary>COverlappedJobProxy::RemovePending (0x428a60): the first matching entry (the index is a WORD).</summary>
    public void Remove(uint dwJID, ushort wOpcode)
    {
        ushort wCount = (ushort)_pending.Count;
        for (ushort i = 0; i < wCount; ++i)
        {
            if (_pending[i].JID == dwJID && _pending[i].Opcode == wOpcode)
            {
                if (Current == i)
                    Current = -1;
                _pending.RemoveAt(i);
                return;
            }
        }
    }

    /// <summary>COverlappedJobProxy::HasPendingOpcode (0x428b10).</summary>
    public bool HasOpcode(ushort wOpcode)
    {
        foreach ((_, ushort op) in _pending)
        {
            if (op == wOpcode)
                return true;
        }
        return false;
    }

    /// <summary>Every entry dropped (the proxy of a reset user).</summary>
    public void Clear()
    {
        _pending.Clear();
        Current = -1;
    }
}

/// <summary>
/// The character create request of the 0x7007 lobby (sCharCreateData, ShardData.h; 0x34 bytes,
/// CUser + 4 while the name is checked).
/// </summary>
public sealed class CharCreateData
{
    /// <summary>+00 the name.</summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>+1C the model.</summary>
    public uint RefObjID { get; set; }
    /// <summary>+20 the scale.</summary>
    public byte Scale { get; set; }
    /// <summary>+24 chest, legs, shoes, weapon.</summary>
    public uint[] Items { get; } = new uint[4];

    /// <summary>sCharCreateData::GetField30: the fourth start item (the weapon).</summary>
    public uint Weapon => Items[3];

    /// <summary>sCharCreateData::Read (0x41a470): name, model, scale and the four start items.</summary>
    public static CharCreateData Read(Msg msg)
    {
        CharCreateData data = new() { Name = msg.ReadString(), RefObjID = msg.ReadUInt32(), Scale = msg.ReadByte() };
        for (int i = 0; i < 4; ++i)
            data.Items[i] = msg.ReadUInt32();
        return data;
    }
}

/// <summary>The game world context of a user (GameWorldContextEX, User.h; CUser + 0x1F0).</summary>
public sealed class GameWorldContextEx : GameWorldContext
{
    /// <summary>+24 m_pGameWorld: set by GameWorld.EnterLayer.</summary>
    public GameWorld? World { get; set; }

    /// <summary>GameWorldContext_Reset (0x4294d0): world and layer 1, the rest 0, no game world.</summary>
    public void Reset()
    {
        Z = 0;
        WorldID = 1;
        LayerID = 1;
        Y = 0;
        X = 0;
        RegionID = 0;
        CreateTime = 0;
        World = null;
    }

    /// <summary>The world and layer as one DWORD (world in the low WORD).</summary>
    public uint WorldLayer => WorldID | ((uint)LayerID << 16);
}
