using System.Text;
using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Objects;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Logging;

/// <summary>
/// The message abusers of CUserMsgDumpMgr (CSuspectUserManager, UserMsgDumpMgr.cpp, 0xD6A964):
/// the count of a user's suspicious messages and the packet log of the one past the limit.
/// </summary>
/// <remarks>
/// The game owns the manager (the original's singleton). The shard manager names the suspected
/// users (0x3CC3: <see cref="RegisterUser"/>); every message such a player sends is dumped
/// (<see cref="LogMsg"/>, from the player's dispatch).
/// </remarks>
public sealed class SuspectUserManager
{
    /// <summary>MSG_ABUSE_LIMIT: the counted messages of a user before the one that is logged.</summary>
    public const uint MsgAbuseLimit = 500;
    /// <summary>MSG_ABUSE_LOGGED: the count of a user once logged (no more logs).</summary>
    public const uint MsgAbuseLogged = 10000;
    // The bytes of a line of the hex dump of LogPacket.
    private const int LogPacketHexWidth = 0x50;

    /// <summary>USER_MSG_DUMP_PER_FILE: the messages of one dump file of a suspected user.</summary>
    public const uint UserMsgDumpPerFile = 3000;

    // +04 m_mapDumpUser: JID -> the messages dumped so far (starts at 1).
    private readonly Dictionary<uint, uint> _dumpUsers = [];
    // +1C m_mapMsgCount: JID -> the messages counted (MsgAbuseLogged once logged).
    private readonly Dictionary<uint, uint> _msgCount = [];
    private readonly string _directory;

    /// <summary>A manager whose files go to <paramref name="directory"/> (the original: the current directory).</summary>
    public SuspectUserManager(string directory) => _directory = directory;

    /// <summary>CUserMsgDumpMgr::RegisterUser (sub_5273C0): the JID is dumped from now on (count 1).</summary>
    public void RegisterUser(uint dwJID) => _dumpUsers.TryAdd(dwJID, 1);

    /// <summary>CUserMsgDumpMgr::UnregisterUser (sub_527420): the JID is not dumped any more.</summary>
    public void UnregisterUser(uint dwJID) => _dumpUsers.Remove(dwJID);

    /// <summary>True while the JID is dumped.</summary>
    public bool IsRegistered(uint dwJID) => _dumpUsers.ContainsKey(dwJID);

    /// <summary>
    /// CUserMsgDumpMgr::LogMsg (sub_527710, CGObjPC::DispatchMsg): the message of a registered
    /// player as one line "%d\t%s\t%d\t%04X\t%d\t%I64d\t%I64d\t%I64d\t%s\t%s\t%s\t%s\r\n" (the
    /// count, the time, the low DWORD of the ID64, the opcode, the state byte 6, the gold, the
    /// chest gold, the guild chest gold, the hex of the message, the inventory, the silk pet's
    /// inventory, the chest) appended to UserMsgDump_NAME_NNNN.log (3000 messages a file).
    /// </summary>
    public void LogMsg(PlayerCharacter pc, Msg msg, ReferenceData refData)
    {
        uint dwJID = pc.JID;
        if (!_dumpUsers.TryGetValue(dwJID, out uint dwCount))
            return;
        DateTime now = DateTime.Now;
        string strTime = $"{now.Year}-{now.Month:D2}-{now.Day:D2} {now.Hour:D2}:{now.Minute:D2}:{now.Second:D2}";
        int nLen = (ushort)((msg.SizeField & 0x7FFF) + Msg.HeaderSize);
        StringBuilder hex = new(nLen * 3);
        AppendHex(hex, msg.Data, nLen, nLen);
        StringBuilder inventory = new();
        AppendItems(inventory, pc.Inventory, refData);
        StringBuilder silkPet = new();
        if (pc.CosMgr.FindSilkPet() is { } pet)
            AppendItems(silkPet, pet.Inventory, refData);
        StringBuilder chest = new();
        AppendItems(chest, pc.Chest, refData);
        string line = string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"{dwCount}\t{strTime}\t{unchecked((int)pc.CharID)}\t{msg.Opcode:X4}\t{pc.State[PlayerStateByte.Stall]}\t{pc.Record.RemainGold}\t{pc.ChestGold}\t{pc.GuildChestGold}\t{hex}\t{inventory}\t{silkPet}\t{chest}\r\n");
        string path = Path.Combine(_directory, $"UserMsgDump_{pc.Name}_{dwCount / UserMsgDumpPerFile:D4}.log");
        try
        {
            File.AppendAllText(path, line, Encoding.Latin1);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
        _dumpUsers[dwJID] = dwCount + 1;
    }

    // sub_527540: "[%d]%s (%I64d,%I64d,%d,%d) " per item of the storage ("Unknown Obj" without a reference).
    private static void AppendItems(StringBuilder output, ItemStorage? storage, ReferenceData refData)
    {
        if (storage == null)
            return;
        for (int i = 0; i < storage.Capacity; ++i)
        {
            if (storage[i] is not { } item)
                continue;
            string codeName = item.Record.RefObj?.CodeName128 ?? "Unknown Obj";
            output.Append(System.Globalization.CultureInfo.InvariantCulture,
                $"[{i}]{codeName} ({item.ID64},{item.Record.Serial64},{item.Record.Data},{item.GetOptLevel(refData, true, 0)}) ");
        }
    }

    /// <summary>
    /// CUserMsgDumpMgr::CountMsg (sub_527C80): 1 for the first message of a user, 2 once its log
    /// was written, else the count grows and passes <see cref="MsgAbuseLimit"/> once (then it
    /// becomes <see cref="MsgAbuseLogged"/> and 0 asks for the log), 1 below it.
    /// </summary>
    public byte CountMsg(uint dwJID)
    {
        if (!_msgCount.TryGetValue(dwJID, out uint dwCount))
        {
            _msgCount.Add(dwJID, 1);
            return 1;
        }
        if (dwCount >= MsgAbuseLogged)
            return 2;
        ++dwCount;
        if (dwCount > MsgAbuseLimit)
        {
            _msgCount[dwJID] = MsgAbuseLogged;
            return 0;
        }
        _msgCount[dwJID] = dwCount;
        return 1;
    }

    /// <summary>
    /// CUserMsgDumpMgr::LogPacket (sub_527D40): the line of the message (<see cref="FormatPacketLine"/>)
    /// is appended to MsgAbuserDump_YYYY_MM_DD.txt (of the local date); a file that cannot be opened
    /// is skipped.
    /// </summary>
    public void LogPacket(uint dwJID, Msg msg)
    {
        DateTime now = DateTime.Now;
        string line = FormatPacketLine(now, dwJID, msg);
        string path = Path.Combine(_directory, FormatFileName(now));
        try
        {
            File.AppendAllText(path, line, Encoding.Latin1);
        }
        catch (IOException)
        {
            // fopen_s failed: nothing is written.
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    /// <summary>The file of LogPacket: "MsgAbuserDump_%04d_%02d_%02d.txt".</summary>
    public static string FormatFileName(DateTime time) =>
        $"MsgAbuserDump_{time.Year:D4}_{time.Month:D2}_{time.Day:D2}.txt";

    /// <summary>
    /// The line of LogPacket: "%s\t%d User\tMsg : %04X\tRemain : %d\tHex : %s" with the time
    /// (GS_FormatTimestamp "%d-%02d-%02d %02d:%02d:%02d"), the JID, the opcode, the unread bytes
    /// (a WORD) and the hex of the header and the payload ("%02X " per byte, "\r\n" before every
    /// 0x50th byte). No line end follows.
    /// </summary>
    public static string FormatPacketLine(DateTime time, uint dwJID, Msg msg)
    {
        string strTime = $"{time.Year}-{time.Month:D2}-{time.Day:D2} {time.Hour:D2}:{time.Minute:D2}:{time.Second:D2}";
        int nLen = (ushort)((msg.SizeField & 0x7FFF) + Msg.HeaderSize);
        StringBuilder hex = new(nLen * 3 + nLen / LogPacketHexWidth * 2);
        AppendHex(hex, msg.Data, nLen, LogPacketHexWidth);
        ushort wRemain = unchecked((ushort)(msg.WritePos - msg.ReadPos));
        return $"{strTime}\t{(int)dwJID} User\tMsg : {msg.Opcode:X4}\tRemain : {wRemain}\tHex : {hex}";
    }

    // sub_527470: "%02X " per byte, "\r\n" before every nWidth-th (the bytes past the buffer are not there).
    private static void AppendHex(StringBuilder output, byte[] data, int nLen, int nWidth)
    {
        for (int i = 0; i < nLen; ++i)
        {
            if (i % nWidth == 0 && i != 0)
                output.Append("\r\n");
            byte by = i < data.Length ? data[i] : (byte)0;
            output.Append(by.ToString("X2")).Append(' ');
        }
    }
}
