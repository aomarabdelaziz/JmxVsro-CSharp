using OpenVSRO.BSNet;
using OpenVSRO.ServerFramework;

namespace OpenVSRO.GlobalManager;

// The CAS chat sessions (a chat between a GM and a user, 0x6315 relayed to the user's body and
// 0x3417 sent to the user's session). Only the manager is built at start: nothing in the
// original executable opens, uses or closes a session (the functions are kept there by
// /OPT:NOREF), and nothing of the rewrite calls them either.
public sealed class CASChatSession
{
    public const ushort MsgRelay = 0x6315;  // to the user's body (relayed, context = owner key)
    public const ushort MsgUser = 0x3417;   // to the user's session

    public ServerProcessBase? Process;      // the manager's process (relays)
    public uint State = 2;                  // 2 created or closed, 0 open relayed, 1 open sent
    public uint ChatId;
    public uint OwnerKey;                   // key of the manager's owner map, relay context
    public ushort TargetBody;
    public uint SessionId;                  // the user's session
    public string Text = string.Empty;

    private bool Relay(byte bType, string? text, bool bLstrlen, string failure)
    {
        if (Process == null)
            return false;
        MassiveMsg msg = new(MassiveMode.Write) { Opcode = MsgRelay };
        msg.WriteUInt32(OwnerKey);
        msg.WriteByte(bType);
        msg.WriteUInt32(ChatId);
        if (text != null)
        {
            // The GM's text is cut at its first NUL (lstrlenA).
            int n = bLstrlen ? text.IndexOf('\0') : -1;
            GmUtil.WriteMassiveString(msg, n < 0 ? text : text[..n]);
        }
        if (!Process.RelayMassiveMsgToBody(msg, TargetBody, 0, 0, OwnerKey))
        {
            Log.Printf(0x1000000, failure);
            return false;
        }
        return true;
    }

    private void SendToUser(byte bType, string? text)
    {
        Msg msg = new(MsgUser);
        msg.WriteByte(bType);
        msg.WriteUInt32(ChatId);
        if (text != null)
            msg.WriteString(text);
        NetEngine.Current?.SendMsg(SessionId, msg);
    }

    // 0x6315 {owner key, BYTE 1, chat ID, string} to the target body; state 0.
    public bool SendOpen()
    {
        if (!Relay(1, Text, false, "CAS- Failed to relay chat message from GM"))
            return false;
        State = 0;
        return true;
    }

    // 0x3417 {BYTE 0, chat ID} to the user; state 1.
    public void SendOpenToUser()
    {
        SendToUser(0, null);
        State = 1;
    }

    // 0x3417 {BYTE 1, chat ID}; state 2.
    public void SendCloseToUser()
    {
        SendToUser(1, null);
        State = 2;
    }

    // 0x6315 {owner key, BYTE 3, chat ID}; state 2.
    public bool SendClose()
    {
        if (!Relay(3, null, false, "CAS- Failed to relay close message from GM"))
            return false;
        State = 2;
        return true;
    }

    // 0x3417 {BYTE 2, chat ID}; state 2.
    public void SendClosedToUser()
    {
        SendToUser(2, null);
        State = 2;
    }

    // 0x6315 {owner key, BYTE 2, chat ID, WORD length, text}.
    public bool SendTextFromGM(string text) => Relay(2, text, true, "CAS- Failed to relay chat message from GM");

    // 0x3417 {BYTE 3, chat ID, text}.
    public void SendTextToUser(string text) => SendToUser(3, text);
}

// The manager (g_CASChatManager): chat IDs 0..999.
public sealed class CASChatManager
{
    public static readonly CASChatManager Instance = new();

    private readonly Queue<uint> _ids = new(Enumerable.Range(0, 1000).Select(i => (uint)i));

    public ServerProcessBase? Process;      // never set in the original
    public readonly SortedDictionary<uint, uint> Owners = [];               // owner key -> chat ID
    public readonly SortedDictionary<uint, CASChatSession> Sessions = [];   // chat ID -> session

    public void SetProcess(ServerProcessBase? process) => Process = process;

    // Null (and a log line) for an unknown chat.
    public CASChatSession? Find(uint dwChatId)
    {
        if (Sessions.TryGetValue(dwChatId, out CASChatSession? session))
            return session;
        Log.Printf(0x1000000, $"CAS- Chat session[{dwChatId}] is not exist");
        return null;
    }

    // A new session with the next ID, in both maps.
    public CASChatSession Create(uint dwOwnerKey, ushort wTargetBody, uint dwSessionId, string text)
    {
        uint dwChatId = _ids.Count != 0 ? _ids.Dequeue() : 0;
        CASChatSession session = new()
        {
            Process = Process,
            ChatId = dwChatId,
            OwnerKey = dwOwnerKey,
            TargetBody = wTargetBody,
            SessionId = dwSessionId,
            Text = text,
        };
        Sessions.TryAdd(dwChatId, session);
        Owners.TryAdd(dwOwnerKey, dwChatId);
        return session;
    }

    // Deletes the session, frees its ID.
    public void Remove(uint dwChatId)
    {
        if (!Sessions.Remove(dwChatId, out CASChatSession? session))
        {
            Log.Printf(0x1000000, $"CAS- Chat session[{dwChatId}] is not exist");
            return;
        }
        Owners.Remove(session.OwnerKey);
        _ids.Enqueue(dwChatId);
    }

    public bool HasOwner(uint dwOwnerKey) => Owners.ContainsKey(dwOwnerKey);

    // Chat ID of the owner key, -1 when none.
    public uint FindChatId(uint dwOwnerKey) => Owners.TryGetValue(dwOwnerKey, out uint dwChatId) ? dwChatId : uint.MaxValue;

    // Closes the chats of a user session.
    public void CloseAllOfSession(uint dwSessionId)
    {
        foreach (uint dwChatId in Sessions.Where(p => p.Value.SessionId == dwSessionId).Select(p => p.Key).ToArray())
            CloseFromGM(dwChatId);
    }

    // Closes the owner key's chat from the user side.
    public void CloseByOwnerKey(uint dwOwnerKey)
    {
        if (Owners.TryGetValue(dwOwnerKey, out uint dwChatId))
            CloseFromUser(dwChatId);
    }

    // A new chat, relayed to the target body; false if the owner has one.
    public bool Open(uint dwOwnerKey, ushort wTargetBody, uint dwSessionId, string text, out uint dwChatId)
    {
        dwChatId = 0;
        if (HasOwner(dwOwnerKey))
            return false;
        CASChatSession session = Create(dwOwnerKey, wTargetBody, dwSessionId, text);
        dwChatId = session.ChatId;
        return session.SendOpen();
    }

    public bool OpenToUser(uint dwChatId)
    {
        CASChatSession? session = Find(dwChatId);
        if (session == null)
            return false;
        session.SendOpenToUser();
        return true;
    }

    public bool CloseToUser(uint dwChatId)
    {
        CASChatSession? session = Find(dwChatId);
        if (session == null)
            return false;
        session.SendCloseToUser();
        Remove(dwChatId);
        return true;
    }

    public bool CloseFromGM(uint dwChatId)
    {
        CASChatSession? session = Find(dwChatId);
        if (session == null)
            return false;
        session.SendClose();
        Remove(dwChatId);
        return true;
    }

    public bool CloseFromUser(uint dwChatId)
    {
        CASChatSession? session = Find(dwChatId);
        if (session == null)
            return false;
        session.SendClosedToUser();
        Remove(dwChatId);
        return true;
    }

    public bool SendTextFromGM(uint dwChatId, string text) => Find(dwChatId)?.SendTextFromGM(text) ?? false;

    public bool SendTextToUser(uint dwChatId, string text)
    {
        CASChatSession? session = Find(dwChatId);
        if (session == null)
            return false;
        session.SendTextToUser(text);
        return true;
    }
}
