using System.Buffers.Binary;
using OpenVSRO.BSNet;
using OpenVSRO.GlobalManager.Jobs.Smc;
using OpenVSRO.ServerFramework;

namespace OpenVSRO.GlobalManager.Smc;

// The SMC login, the server architecture and the module versions.
public sealed partial class ServiceManager
{
    private const uint SmcVersion = 24;

    /// <summary>Why a login is refused (0xB001 {2, error}).</summary>
    private enum LoginError : byte
    {
        WrongVersion = 1,
        Refused = 2,
        QueryFailed = 3,
        AddressNotAllowed = 4,
    }

    private void RegisterLoginHandlers()
    {
        OnRequest(0x7001, OnLogin);
        OnRequest(0x7002, msg => SendArchitecture(msg.SessionId));
        OnRequest(0x7003, msg => PostJob(SmcModuleVersionsJob.Create(Task, msg.SessionId)));
        OnRequest(0x7004, msg => PostJob(SmcModuleFilesJob.Create(Task, msg.SessionId, moduleId: msg.ReadByte(), contentId: msg.ReadByte())));
    }

    /// <summary>
    /// 0x7001 {account, password, key, DWORD version}: (massive) 0xB001 {1, security, division,
    /// certification data}, {2, error}, or {2} without a version.
    /// </summary>
    private void OnLogin(Msg msg)
    {
        string account = msg.ReadString();
        string password = msg.ReadString();
        string key = msg.ReadString();
        MassiveMsg reply = SmcReply.NewMassive(0xB001);
        if (msg.UnreadSize == 0)
        {
            reply.WriteByte(2).SendTo(msg.SessionId, false);
            return;
        }

        SmcConsole? console = null;
        LoginError? error = msg.ReadUInt32() != SmcVersion
            ? LoginError.WrongVersion
            : Certify(msg.SessionId, account, password, key, out console);
        if (error is LoginError refused)
        {
            reply.WriteByte(2).WriteByte((byte)refused).SendTo(msg.SessionId, false);
            return;
        }

        reply.WriteByte(1).WriteByte(console!.Security).WriteByte(ServerArch.SelfBody!.Division?.Id ?? 0);
        CertData.SerializeRecordLists(reply);
        reply.SendTo(msg.SessionId, false);
        Audit(msg.SessionId, SmcLogType.LoginLogout, $"Login : {account}");
    }

    // _CertifyUser (division DB): the account's nID and security group. Without a row nID stays
    // 0 and the login is refused; the security group must allow the SMC's address.
    private LoginError? Certify(uint sessionId, string account, string password, string key, out SmcConsole? console)
    {
        console = null;
        ServerBody self = ServerArch.SelfBody!;
        string procedure = self.DivisionId is 20 or 29 ? "_CertifyUser_For_SMC" : "_CertifyUser";
        var query = DivisionQuery(8);
        int result = query.ExecuteFormat($"exec {procedure} '{GmUtil.Sql(account)}','{GmUtil.Sql(password)}','{GmUtil.Sql(key)}'");
        uint accountId = BinaryPrimitives.ReadUInt32LittleEndian(query.Buffer);
        byte security = query.Buffer[4];
        if (result < 0)
            return LoginError.QueryFailed;
        if (accountId == 0)
            return LoginError.Refused;
        if (!CertData.ContainsIP(security, CertData.GetSettingValue("SMC_Login")))
            return LoginError.AddressNotAllowed;

        console = new SmcConsole
        {
            SessionId = sessionId,
            AccountId = accountId,
            Account = account,
            Password = password,
            Security = security,
        };
        lock (_consolesSync)
            _consoles.TryAdd(sessionId, console);
        ServerArch.NotifySessions.Add(sessionId);
        return null;
    }

    /// <summary>0x7002: the architecture, (massive) 0xB002 with each record list as (BYTE 1, record)..., BYTE 0.</summary>
    private static void SendArchitecture(uint sessionId)
    {
        MassiveMsg reply = SmcReply.NewMassive(0xB002);
        WriteRecords(reply, ServerArch.Modules);
        WriteRecords(reply, ServerArch.Contents);
        WriteRecords(reply, ServerArch.Divisions);
        WriteRecords(reply, ServerArch.Farms);
        WriteRecords(reply, ServerArch.FarmContents);
        WriteRecords(reply, ServerArch.Shards);
        WriteRecords(reply, ServerArch.Machines);
        WriteRecords(reply, ServerArch.Bodies);
        WriteRecords(reply, ServerArch.Cords);
        reply.SendTo(sessionId, false);
    }

    private static void WriteRecords<T>(MassiveMsg reply, IEnumerable<T>? records) where T : PackedRecord
    {
        foreach (T record in records ?? [])
            reply.WriteByte(1).Write(record.Raw);
        reply.WriteByte(0);
    }
}
