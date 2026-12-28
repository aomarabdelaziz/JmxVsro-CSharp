using System.Text;

namespace JmxVsro.GameServer.Logging;

/// <summary>
/// The message abusers of CUserMsgDumpMgr (CSuspectUserManager, UserMsgDumpMgr.cpp, 0xD6A964):
/// the count of a user's suspicious messages and the packet log of the one past the limit.
/// </summary>
/// <remarks>
/// The game owns the manager (the original's singleton). Only the part of the automatic command
/// request is here (CountMsg, LogPacket); the per-user message dump (RegisterUser, LogMsg of
/// CGObjPC::DispatchMsg) is not ported.
/// </remarks>
public sealed class SuspectUserManager
{
    /// <summary>MSG_ABUSE_LIMIT: the counted messages of a user before the one that is logged.</summary>
    public const uint MsgAbuseLimit = 500;
    /// <summary>MSG_ABUSE_LOGGED: the count of a user once logged (no more logs).</summary>
    public const uint MsgAbuseLogged = 10000;
    // The bytes of a line of the hex dump of LogPacket.
    private const int LogPacketHexWidth = 0x50;

    // +1C m_mapMsgCount: JID -> the messages counted (MsgAbuseLogged once logged).
    private readonly Dictionary<uint, uint> _msgCount = [];
    private readonly string _directory;

    /// <summary>A manager whose files go to <paramref name="directory"/> (the original: the current directory).</summary>
    public SuspectUserManager(string directory) => _directory = directory;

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
