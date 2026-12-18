using OpenVSRO.ServerFramework;

namespace OpenVSRO.GatewayServer;

// Second record of the contents 2 and 24 (the original's "dwFreeParam1"): the result of the
// Yahoo age check, read by the login hand-over (minimum ages 15 and 18).
public sealed class CertifyFreeParam
{
    public string Name = string.Empty;
    public int Age;
    public int N20;
    public int N24;
}

// One login being certified (sCertifyParam). Made by the certifier job of the login request
// (0x6102); it travels as the context of the relays to the GlobalManager (0x6200, 0x6111,
// 0x6112) and the AgentServer (0x6203) and of the captcha requests (0x6321).
//
// The original passed the record's address as the DWORD context. Here a record gets a handle
// when it is made (Handle); the contexts carry the handle and Find turns it back into the record.
// Release drops the handle, so an answer that comes after the record was released finds nothing
// (the original used the freed memory).
public sealed class CertifyParam
{
    public const int BlockReasonSize = 0x200;
    public const int BlockEndSize = 0x10;

    private static readonly object s_lock = new();
    private static readonly Dictionary<uint, CertifyParam> s_live = [];
    private static uint s_nextHandle;

    public uint Handle { get; private set; }

    public uint JID;                    // dw0: account number of the certification query
    public uint ContentId;              // dwType: content ID of the login request
    public string Id = string.Empty;    // account name (lower case)
    public string Password = string.Empty;  // as typed (hashed for the queries)
    public byte SecPrimary;             // b40: security group, primary
    public byte SecContent;             // b41: security group, content (3: normal user)
    public string BlockReason = string.Empty;           // _QueryBlockGuide row: the reason text
    public byte[] BlockEnd = new byte[BlockEndSize];    // rest of that row, sent to the client
    public uint SessionId;              // client session
    public uint ClientIP;               // dw258: client address (network order)
    public ushort ClientPort;           // set before the AgentServer login
    public ServerBody? AgentBody;       // AgentServer chosen for the login
    public CertifyFreeParam? FreeParam; // contents 2 and 24 only
    public ushort W26C;                 // extra of the 15-byte _CertifyTB_User row
    public uint Dw270;                  // extra of the 15-byte _CertifyTB_User row
    public string IBUVCode = string.Empty;  // captcha code the client must type

    private CertifyParam()
    {
    }

    // CUserCertifier_OverlapJob_AllocInit: a new, cleared record with a handle.
    public static CertifyParam Alloc()
    {
        CertifyParam param = new();
        lock (s_lock)
        {
            do
            {
                if (++s_nextHandle == 0)
                    ++s_nextHandle;
            } while (s_live.ContainsKey(s_nextHandle));
            param.Handle = s_nextHandle;
            s_live.Add(param.Handle, param);
        }
        return param;
    }

    // The record of a context handle, null when it was released (or 0).
    public static CertifyParam? Find(uint dwHandle)
    {
        if (dwHandle == 0)
            return null;
        lock (s_lock)
            return s_live.GetValueOrDefault(dwHandle);
    }

    public static int LiveCount
    {
        get { lock (s_lock) return s_live.Count; }
    }

    // CertParam_Release: frees the age check record (contents 2 and 24) and drops the handle.
    public void Release()
    {
        if (ContentId == 2 || ContentId == 24)
            FreeParam = null;
        lock (s_lock)
        {
            if (Handle != 0)
                s_live.Remove(Handle);
            Handle = 0;
        }
    }
}
