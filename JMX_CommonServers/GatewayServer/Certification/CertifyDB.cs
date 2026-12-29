using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using JmxVsro.BSLib.DB;
using JmxVsro.BSNet;
using JmxVsro.ServerFramework;

namespace JmxVsro.GatewayServer;

// Results of the certification handlers (CUserCertifier_OverlapJob::m_nResult).
public static class CertifyResult
{
    public const int Ok = 0;
    public const int WrongPassword = 1;     // counted by the GlobalManager (0x6111 {ID, 0})
    public const int Result2 = 2;           // 0xA102 {2, 2, 2}
    public const int Error = 3;             // query failed, no handler; 0xA102 {2, 6}
    public const int NoAccount = 4;         // 0xA102 {2, 2, 3}
    public const int Blocked = 5;           // 0xA102 {2, 2, 1, reason, end}
    public const int WebFailed = 7;         // Joymax login CGI; 0xA102 {2, 6}
}

// The certification handlers: one per division (the publisher's account system), run by the
// certifier processes. nSession is the index of the certifier process and selects the ODBC
// connection of the session pool. Queries go to the gateway database or the account database,
// passwords as lower-case MD5 hex.
public static class CertifyDB
{
    public delegate int Handler(int nSession, CertifyParam param);

    // Divisions 0 and 27 have no handler.
    private static readonly Handler?[] s_handlers =
    [
        null,                           // 0
        CertifyUserWithKey,             // 1
        YahooKoreaUDB,                  // 2
        TBUserExt,                      // 3
        JoymaxCGI,                      // 4
        TBUserExt,                      // 5
        TBUser,                         // 6
        TBUser,                         // 7
        TBUser,                         // 8
        TBUserExt,                      // 9
        TBUserExt,                      // 10
        CertifyUserWithKey,             // 11
        TBUser,                         // 12
        TBUserQuiet,                    // 13
        TBUserQuiet,                    // 14
        TBUserQuiet,                    // 15
        TBUserQuiet,                    // 16
        TBUserQuiet,                    // 17
        CertifyUserWithKey,             // 18
        CertifyUserWithKey,             // 19
        YahooKoreaUDB,                  // 20
        TBUserExt,                      // 21
        TBUserExt,                      // 22
        TBUserExt,                      // 23
        CertifyUserWithBlockGuide,      // 24
        CertifyUserWithBlockGuide,      // 25
        TBUserExt,                      // 26
        null,                           // 27
        TBUserExt,                      // 28
        CertifyUserWithBlockGuide,      // 29
        CertifyUser,                    // 30
        CertifyUserWithKey,             // 31
        CertifyUserWithKey,             // 32
        TBUserExt,                      // 33
        TBUserExt,                      // 34
        TBUser,                         // 35
        TBUserQuiet,                    // 36
    ];

    // UserCertifier_GetHandler: the handler of this server's division; 3 (logged) for divisions
    // without one.
    public static Handler? FindHandler(byte byDivision) =>
        byDivision < s_handlers.Length ? s_handlers[byDivision] : null;

    public static int Certify(int nSession, CertifyParam param)
    {
        byte byDivision = ServerArch.SelfBody?.DivisionId ?? 0;
        Handler? handler = FindHandler(byDivision);
        if (handler == null)
        {
            Log.Printf(0x2000000, $"There is no certification handler!!! you must register it first!!! [Div ID: {byDivision}]");
            return CertifyResult.Error;
        }
        return handler(nSession, param);
    }

    // ---------------------------------------------------------------------------------------
    // Helpers

    // CMD5::GetHexDigest of the password bytes: lower-case hex.
    public static string Md5Hex(string text) =>
        Convert.ToHexStringLower(MD5.HashData(Ansi.Encoding.GetBytes(text)));

    // "exec _CertifyUser '<id>','<md5>','<key>'". The original has the publisher key compiled
    // into the format string; it is not part of the source. It is read from the CertifyUserKey
    // line of the module's Server.cfg block (letters and digits only, since it goes into SQL
    // text). Without a key _CertifyUser refuses the logins.
    public static string CertifyUserSql(string id, string md5)
    {
        StringBuilder key = new();
        foreach (char c in ServerGlobals.FindExtraValue("CertifyUserKey") ?? string.Empty)
        {
            if (char.IsAsciiLetterOrDigit(c))
                key.Append(c);
        }
        return $"exec _CertifyUser '{GatewayData.EscapeSqlQuotes(id)}','{md5}','{key}'";
    }

    private static string TBUserSql(CertifyParam param) =>
        $"exec _CertifyTB_User '{GatewayData.EscapeSqlQuotes(param.Id)}','{Md5Hex(param.Password)}'";

    // _QueryBlockGuide into the reason of the record (account database): Blocked, or Error when
    // the query fails.
    private static int QueryBlockGuide(int nSession, CertifyParam param, uint dwJID)
    {
        DBQuery query = new(GatewayData.AccountDB, nSession, CertifyParam.BlockReasonSize + CertifyParam.BlockEndSize);
        if (query.ExecuteFormat($"exec _QueryBlockGuide {(int)dwJID}") < 0)
            return CertifyResult.Error;
        ReadOnlySpan<byte> row = query.Buffer.AsSpan(0, query.RowSize);
        param.BlockReason = Ansi.GetFixedString(row[..CertifyParam.BlockReasonSize]);
        param.BlockEnd = row.Slice(CertifyParam.BlockReasonSize, CertifyParam.BlockEndSize).ToArray();
        return CertifyResult.Blocked;
    }

    // _CertifyTB_User / _CertifyUser on the gateway database, row {BYTE result, DWORD JID,
    // BYTE, BYTE}: result 0 JID and groups, 3 blocked (_QueryBlockGuide), otherwise a wrong
    // password.
    private static int CertifyWithRow7(int nSession, CertifyParam param, string sql, bool bLogIncorrect)
    {
        DBQuery query = new(GatewayData.GatewayDB, nSession, 7) { HideQueryText = true };     // the password
        if (query.ExecuteFormat(sql) != 0)
            return CertifyResult.Error;
        DBRowReader row = query.Row();
        byte byResult = row.ReadByte();
        uint dwJID = row.ReadUInt32();
        byte bySecPrimary = row.ReadByte();
        byte bySecContent = row.ReadByte();
        if (byResult == 0)
        {
            param.JID = dwJID;
            param.SecPrimary = bySecPrimary;
            param.SecContent = bySecContent;
            return CertifyResult.Ok;
        }
        if (byResult == 3)
            return QueryBlockGuide(nSession, param, dwJID);
        if (bLogIncorrect)
            Log.Printf(0x2000000, $"Incorrect ID or PWD: {param.Id}");
        return CertifyResult.WrongPassword;
    }

    // The same with the 15-byte row {BYTE, DWORD, BYTE, BYTE, WORD, WORD, DWORD} that also
    // fills W26C and Dw270.
    private static int CertifyWithRow15(int nSession, CertifyParam param)
    {
        DBQuery query = new(GatewayData.GatewayDB, nSession, 15) { HideQueryText = true };    // the password
        if (query.ExecuteFormat(TBUserSql(param)) != 0)
            return CertifyResult.Error;
        DBRowReader row = query.Row();
        byte byResult = row.ReadByte();
        uint dwJID = row.ReadUInt32();
        byte bySecPrimary = row.ReadByte();
        byte bySecContent = row.ReadByte();
        ushort w7 = row.ReadUInt16();
        row.ReadUInt16();
        uint dwB = row.ReadUInt32();
        if (byResult == 0)
        {
            param.JID = dwJID;
            param.SecPrimary = bySecPrimary;
            param.SecContent = bySecContent;
            param.Dw270 = dwB;
            param.W26C = w7;
            return CertifyResult.Ok;
        }
        if (byResult == 3)
            return QueryBlockGuide(nSession, param, dwJID);
        return CertifyResult.WrongPassword;
    }

    // Certify_TBUser (logs "Incorrect ID or PWD").
    public static int TBUser(int nSession, CertifyParam param) =>
        CertifyWithRow7(nSession, param, TBUserSql(param), true);

    // Certify_TBUser_3 / Certify_TBUser_4 (separate copies in the original, without the log).
    public static int TBUserQuiet(int nSession, CertifyParam param) =>
        CertifyWithRow7(nSession, param, TBUserSql(param), false);

    // Certify_TBUser_Ext / DB_CertifyTBUser_WithBlockGuide.
    public static int TBUserExt(int nSession, CertifyParam param) => CertifyWithRow15(nSession, param);

    // DB_CertifyUser_WithBlockGuide: _CertifyUser with the publisher key on the gateway
    // database, otherwise as TBUserQuiet.
    public static int CertifyUserWithBlockGuide(int nSession, CertifyParam param) =>
        CertifyWithRow7(nSession, param, CertifyUserSql(param.Id, Md5Hex(param.Password)), false);

    // _CertifyUser with the publisher key on the account database, row {DWORD JID, BYTE, BYTE}:
    // JID 0 wrong password; groups 127/127 blocked; otherwise Ok.
    public static int CertifyUserWithKey(int nSession, CertifyParam param) =>
        CertifyUserOnAccountDB(nSession, param, true);

    // DB_CertifyUser: the same without the block check.
    public static int CertifyUser(int nSession, CertifyParam param) =>
        CertifyUserOnAccountDB(nSession, param, false);

    private static int CertifyUserOnAccountDB(int nSession, CertifyParam param, bool bCheckBlock)
    {
        DBQuery query = new(GatewayData.AccountDB, nSession, 6) { HideQueryText = true };     // the password
        if (query.ExecuteFormat(CertifyUserSql(param.Id, Md5Hex(param.Password))) != 0)
            return CertifyResult.Error;
        DBRowReader row = query.Row();
        uint dwJID = row.ReadUInt32();
        byte bySecPrimary = row.ReadByte();
        byte bySecContent = row.ReadByte();
        if (dwJID == 0)
            return CertifyResult.WrongPassword;
        if (bCheckBlock && bySecPrimary == 127 && bySecContent == 127)
            return QueryBlockGuide(nSession, param, dwJID);
        param.JID = dwJID;
        param.SecPrimary = bySecPrimary;
        param.SecContent = bySecContent;
        return CertifyResult.Ok;
    }

    // ---------------------------------------------------------------------------------------
    // Web certification

    private static readonly HttpClient s_http = new(new SocketsHttpHandler
    {
        UseCookies = false,
        AllowAutoRedirect = true,
    })
    {
        Timeout = TimeSpan.FromSeconds(30),
    };

    // Http_GetUrlContent: GET of the URL (no cache); the answer must be shorter than cbBuffer
    // bytes and not empty. elapsed gets the time taken. False on errors (logged).
    public static bool GetUrlContent(string url, int cbBuffer, out string answer, out uint dwElapsed)
    {
        answer = string.Empty;
        dwElapsed = 0;
        if (url.Length < 1)
            return false;
        Stopwatch watch = Stopwatch.StartNew();
        byte[] body;
        try
        {
            using HttpRequestMessage request = new(HttpMethod.Get, url);
            request.Headers.UserAgent.ParseAdd("GatewayServer");
            request.Headers.CacheControl = new System.Net.Http.Headers.CacheControlHeaderValue { NoCache = true };
            using HttpResponseMessage response = s_http.Send(request);
            using Stream stream = response.Content.ReadAsStream();
            using MemoryStream copy = new();
            byte[] chunk = new byte[4096];
            int nRead;
            while ((nRead = stream.Read(chunk, 0, chunk.Length)) > 0)
            {
                if (copy.Length + nRead >= cbBuffer)
                {
                    Log.Printf(0x2000001, $"({485}), (0)");
                    return false;
                }
                copy.Write(chunk, 0, nRead);
            }
            body = copy.ToArray();
        }
        catch (Exception e)
        {
            Log.Printf(0x2000001, $"({468}), ({e.Message}) - {url}");
            return false;
        }
        if (body.Length == 0)
        {
            Log.Printf(0x2000001, $"({506}), (0)");
            return false;
        }
        answer = Ansi.Encoding.GetString(body);
        dwElapsed = (uint)watch.ElapsedMilliseconds;
        return true;
    }

    // String_SplitAtDelimiter: the part before the first '\x05' goes to head, the rest after it
    // to tail. False without a delimiter.
    public static bool SplitAtDelimiter(string text, out string head, out string tail)
    {
        int nPos = text.IndexOf('\x05');
        if (nPos < 0)
        {
            head = string.Empty;
            tail = text;
            return false;
        }
        head = text[..nPos];
        tail = text[(nPos + 1)..];
        return true;
    }

    // Certify_YahooKorea: the Yahoo login check of the account; Ok, WrongPassword or Error. The
    // log lines carry the account name only (the original logged the password too).
    public static int YahooKorea(string id, string password)
    {
        string escapedId = Uri.EscapeDataString(id);
        string escapedPassword = Uri.EscapeDataString(password);
        string url = $"http://login.korea.yahoo.com/config/isp_verify_user?.src=mmo&l={escapedId}&p={escapedPassword}";
        if (!GetUrlContent(url, 0x100, out string answer, out uint dwElapsed))
        {
            Log.Printf(0x2000001, $"GetCGIResultString Failed!! ({escapedId})");
            return CertifyResult.Error;
        }
        Log.Printf(0x2000001, $"[Yahoo] Certification elapsed time is {dwElapsed} ms !! ({escapedId})");
        if (answer.Contains("OK:0", StringComparison.Ordinal) || answer.Contains("NOMAIL:0", StringComparison.Ordinal))
            return CertifyResult.Ok;
        if (!answer.Contains("Invalid Password", StringComparison.Ordinal))
            Log.Printf(0x1000000, $"unconditional error code : {answer}");
        return CertifyResult.WrongPassword;
    }

    // Certify_YahooAgeCheck: fills the age check record of the account; Ok or Error.
    public static int YahooAgeCheck(string id, CertifyFreeParam free)
    {
        string url = $"http://kr.udbp.yahoo.com/udbproxy.html?_login={id}&_src=silkroad";
        if (!GetUrlContent(url, 0x400, out string answer, out uint dwElapsed))
            return CertifyResult.Error;
        if (dwElapsed > 500)
            Log.Printf(0x2000001, $"elapsed time for yahoo age checking is {dwElapsed} ms !!");
        return ParseAgeCheck(id, answer, free);
    }

    // The answer of the age check: name \x05 field \x05 age \x05 value \x05 ...
    public static int ParseAgeCheck(string id, string answer, CertifyFreeParam free)
    {
        if (answer.Length == 0)
        {
            Log.Printf(0, $"failed to check age: result string empty({id})");
            return CertifyResult.Error;
        }
        if (answer.Contains("error:", StringComparison.Ordinal))
        {
            Log.Printf(0, $"failed to check age: {answer}");
            return CertifyResult.Error;
        }
        if (!SplitAtDelimiter(answer, out free.Name, out string rest))
            return CertifyResult.Error;
        if (!SplitAtDelimiter(rest, out _, out rest) || !SplitAtDelimiter(rest, out string token, out rest))
            return CertifyResult.Error;
        free.Age = ServerConfig.Atol(token);
        if (!SplitAtDelimiter(rest, out token, out _))
            return CertifyResult.Error;
        free.N20 = ServerConfig.Atol(token);
        if (token.Length < 1)
            return CertifyResult.Error;
        free.N24 = (sbyte)Ansi.Encoding.GetBytes(token)[^1];
        return CertifyResult.Ok;
    }

    // Certify_YahooKoreaUDB: "#$" accounts through _CertifyUser_SU, the others through the Yahoo
    // login check, _CertifyUser and the age check; then _GetUserSecurityGroup.
    public static int YahooKoreaUDB(int nSession, CertifyParam param)
    {
        if (param.Id.Contains("#$", StringComparison.Ordinal))
        {
            DBQuery query = new(GatewayData.AccountDB, nSession, 5) { HideQueryText = true };     // the password
            if (query.ExecuteFormat($"exec _CertifyUser_SU '{GatewayData.EscapeSqlQuotes(param.Id)}','{GatewayData.EscapeSqlQuotes(param.Password)}'") != 0)
                return CertifyResult.Error;
            DBRowReader row = query.Row();
            byte byResult = row.ReadByte();
            uint dwJID = row.ReadUInt32();
            if (byResult != 0)
                return byResult == 2 ? CertifyResult.Result2 : CertifyResult.WrongPassword;
            if (dwJID == 0)
                return CertifyResult.WrongPassword;
            param.JID = dwJID;
        }
        else
        {
            int nResult = YahooKorea(param.Id, param.Password);
            if (nResult != 0)
            {
                Log.Printf(0x2000001, $"UDB Processing Failed!!! ({nResult})");
                return nResult;
            }
            if (GatewayData.AccountDB == null)
            {
                Log.Printf(0x2000001, "g_DBHandle_Web == NULL");
                return CertifyResult.Error;
            }
            DBQuery query = new(GatewayData.AccountDB, nSession, 5);
            if (query.ExecuteFormat($"exec _CertifyUser '{GatewayData.EscapeSqlQuotes(param.Id)}'") != 0)
            {
                Log.Printf(0x2000001, $"_CertifyUser Query Failed ({query.Query})");
                return CertifyResult.Error;
            }
            DBRowReader row = query.Row();
            byte byResult = row.ReadByte();
            uint dwJID = row.ReadUInt32();
            switch (byResult)
            {
                case 0:
                    break;
                case 1:
                    Log.Printf(0x1000000, $"there is no additional account info! [{param.Id}]");
                    return CertifyResult.NoAccount;
                case 2:
                    return CertifyResult.Result2;
                case 3:
                    return QueryBlockGuide(nSession, param, dwJID);
                default:
                    return CertifyResult.WrongPassword;
            }
            if (dwJID == 0)
                return CertifyResult.WrongPassword;
            param.JID = dwJID;
            if (param.FreeParam == null)
            {
                Log.Printf(0x2000001, "pParam->dwFreeParam1 == NULL (D:\\WORK2005\\JMX_CommonServers\\GatewayServer\\UserCertifier.cpp, 1131)");
                return CertifyResult.Error;
            }
            nResult = YahooAgeCheck(param.Id, param.FreeParam);
            if (nResult != 0)
                return nResult;
        }

        DBQuery groups = new(GatewayData.GatewayDB, nSession, 2);
        if (groups.ExecuteFormat($"exec _GetUserSecurityGroup '{GatewayData.EscapeSqlQuotes(param.Id)}'") != 0)
        {
            param.SecPrimary = 3;
            param.SecContent = 3;
        }
        else
        {
            param.SecPrimary = groups.Buffer[0];
            param.SecContent = groups.Buffer[1];
        }
        return CertifyResult.Ok;
    }

    // Certify_JoymaxCGI: Joymax web login (checkUser.cgi), then _CertifyTB_User_Portal.
    public static int JoymaxCGI(int nSession, CertifyParam param)
    {
        string url = $"http://cgi.joymax.com/property/silkroadonline/checkUser.cgi?userid={param.Id}&pwd={Md5Hex(param.Password)}&userip={param.ClientIP}";
        if (!GetUrlContent(url, 0x1000, out string answer, out uint dwElapsed))
        {
            Log.Printf(0x2000000, $"Failed to request to property Login CGI: can't open URL!. URL({url}), Elapsed time({dwElapsed})");
            return CertifyResult.WebFailed;
        }
        Log.Printf(0, $"Login CGI result({answer})");

        int nPos = answer.IndexOf('|');
        // Without a '|' the whole answer is compared (as the original).
        if (nPos == 0 || (nPos < 0 ? answer : answer[..nPos]) != "0")
        {
            Log.Printf(0, $"Fail to certify from Session Server. UID({param.Id})");
            return CertifyResult.WebFailed;
        }
        Log.Printf(0, $"Success to Login from Session Server. UID({param.Id})");

        DBQuery query = new(GatewayData.GatewayDB, nSession, 7);
        if (query.ExecuteFormat($"exec _CertifyTB_User_Portal '{GatewayData.EscapeSqlQuotes(param.Id)}'") != 0)
        {
            Log.Printf(0x2000000, $"_CertifyTB_User : Error : {1267}");
            return CertifyResult.Error;
        }
        DBRowReader row = query.Row();
        byte byResult = row.ReadByte();
        uint dwJID = row.ReadUInt32();
        byte bySecPrimary = row.ReadByte();
        byte bySecContent = row.ReadByte();
        if (byResult == 0)
        {
            Log.Printf(0, "Login success at sro");
            param.JID = dwJID;
            param.SecPrimary = bySecPrimary;
            param.SecContent = bySecContent;
            return CertifyResult.Ok;
        }

        Log.Printf(0, "Login fail at sro. send Login fail msg to session server");
        int nStart = nPos + 1;
        int nEnd = nPos < 0 ? -1 : answer.IndexOf('|', nStart);
        if (nEnd < 0 || nEnd == nStart)
        {
            Log.Printf(0x2000000, $"Fail to parsing at result of Login CGI. CGI result({answer})");
        }
        else
        {
            url = $"http://cgi.joymax.com/property/silkroadonline/LoginFail.cgi?jid={answer[nStart..nEnd]}";
            if (!GetUrlContent(url, 0x1000, out _, out dwElapsed))
                Log.Printf(0x2000000, $"Failed to request to property Login fail CGI: can't open URL!. URL({url}), Elapsed time({dwElapsed})");
        }
        if (byResult != 3)
            return CertifyResult.WrongPassword;
        return QueryBlockGuide(nSession, param, dwJID);
    }
}
