using System.Text;

namespace OpenVSRO.Certification.Data;

// The connection strings of Certification.xml are ADO.NET (System.Data.SqlClient) strings. They are
// turned into ODBC strings for the SQL Server ODBC driver:
//  * Data Source / Server / Address -> SERVER; "." and "(local)" mean the local host; a named
//    instance (host\INSTANCE) is resolved by the driver through the SQL Server Browser;
//  * Initial Catalog / Database -> DATABASE, User ID -> UID, Password -> PWD,
//    Integrated Security -> Trusted_Connection;
//  * without a TrustServerCertificate setting the server certificate is not validated (the
//    SqlClient default the original relies on);
//  * Connect Timeout becomes the login timeout.
// A string that already names a Driver is used as it is.
public static class ConnectionStrings
{
    // Installed drivers, newest first, that are tried when none is configured.
    private static readonly string[] s_preferred =
    [
        "ODBC Driver 18 for SQL Server", "ODBC Driver 17 for SQL Server", "ODBC Driver 13.1 for SQL Server",
        "ODBC Driver 13 for SQL Server", "ODBC Driver 11 for SQL Server", "SQL Server Native Client 11.0",
        "SQL Server Native Client 10.0", "SQL Server",
    ];

    public static List<KeyValuePair<string, string>> Parse(string text)
    {
        List<KeyValuePair<string, string>> parts = [];
        int i = 0;
        while (i < text.Length)
        {
            while (i < text.Length && (text[i] == ';' || char.IsWhiteSpace(text[i])))
                ++i;
            if (i >= text.Length)
                break;
            int eq = text.IndexOf('=', i);
            int nextSemi = text.IndexOf(';', i);
            if (eq < 0 || (nextSemi >= 0 && nextSemi < eq))
            {
                // A segment without '=' is skipped.
                i = nextSemi < 0 ? text.Length : nextSemi + 1;
                continue;
            }
            string key = text[i..eq].Trim();
            i = eq + 1;
            while (i < text.Length && text[i] == ' ')
                ++i;
            string value;
            if (i < text.Length && (text[i] == '\'' || text[i] == '"' || text[i] == '{'))
            {
                // Quoted value; a doubled quote is a quote.
                char close = text[i] == '{' ? '}' : text[i];
                StringBuilder sb = new();
                ++i;
                while (i < text.Length)
                {
                    if (text[i] == close)
                    {
                        if (i + 1 < text.Length && text[i + 1] == close)
                        {
                            sb.Append(close);
                            i += 2;
                            continue;
                        }
                        ++i;
                        break;
                    }
                    sb.Append(text[i++]);
                }
                value = sb.ToString();
                int semi = text.IndexOf(';', i);
                i = semi < 0 ? text.Length : semi + 1;
            }
            else
            {
                int semi = text.IndexOf(';', i);
                value = (semi < 0 ? text[i..] : text[i..semi]).Trim();
                i = semi < 0 ? text.Length : semi + 1;
            }
            if (key.Length > 0)
                parts.Add(new(key, value));
        }
        return parts;
    }

    private static bool KeyIs(string key, params string[] names) =>
        names.Any(n => key.Equals(n, StringComparison.OrdinalIgnoreCase));

    private static bool IsTrue(string v) =>
        v.Equals("true", StringComparison.OrdinalIgnoreCase) || v.Equals("yes", StringComparison.OrdinalIgnoreCase)
        || v.Equals("sspi", StringComparison.OrdinalIgnoreCase) || v == "1";

    // Database name of a connection string, for log lines (never the password).
    public static string DatabaseName(string text)
    {
        foreach ((string k, string v) in Parse(text))
        {
            if (KeyIs(k, "initial catalog", "database"))
                return v;
        }
        return "?";
    }

    // Server of a connection string, for display.
    public static string ServerName(string text)
    {
        foreach ((string k, string v) in Parse(text))
        {
            if (KeyIs(k, "data source", "server", "address", "addr", "network address"))
                return v;
        }
        return "?";
    }

    // The ODBC string and the login timeout (seconds) for an ADO.NET string.
    public static (string Odbc, int Timeout) ToOdbc(string ado, string? driver = null)
    {
        List<KeyValuePair<string, string>> parts = Parse(ado);
        int timeout = 15;
        if (parts.Any(p => KeyIs(p.Key, "driver", "dsn")))
            return (ado, timeout);

        List<(string, string)> odbc = [("DRIVER", string.IsNullOrWhiteSpace(driver) ? PickDriver() : driver.Trim())];
        bool trust = false;
        foreach ((string k, string v) in parts)
        {
            if (KeyIs(k, "data source", "server", "address", "addr", "network address"))
                odbc.Add(("SERVER", NormalizeServer(v)));
            else if (KeyIs(k, "initial catalog", "database"))
                odbc.Add(("DATABASE", v));
            else if (KeyIs(k, "user id", "uid", "user"))
                odbc.Add(("UID", v));
            else if (KeyIs(k, "password", "pwd"))
                odbc.Add(("PWD", v));
            else if (KeyIs(k, "integrated security", "trusted_connection"))
            {
                if (IsTrue(v))
                    odbc.Add(("Trusted_Connection", "yes"));
            }
            else if (KeyIs(k, "trustservercertificate", "trust server certificate"))
            {
                trust = true;
                odbc.Add(("TrustServerCertificate", IsTrue(v) ? "yes" : "no"));
            }
            else if (KeyIs(k, "encrypt"))
                odbc.Add(("Encrypt", IsTrue(v) ? "yes" : v.Equals("strict", StringComparison.OrdinalIgnoreCase) ? "strict" : "no"));
            else if (KeyIs(k, "multisubnetfailover", "multi subnet failover"))
                odbc.Add(("MultiSubnetFailover", IsTrue(v) ? "yes" : "no"));
            else if (KeyIs(k, "application name", "app"))
                odbc.Add(("APP", v));
            else if (KeyIs(k, "connect timeout", "connection timeout", "timeout"))
            {
                if (int.TryParse(v, out int t) && t > 0)
                    timeout = t;
            }
        }
        if (!trust)
            odbc.Add(("TrustServerCertificate", "yes"));
        return (string.Join(";", odbc.Select(p => p.Item1 + "=" + Quote(p.Item2))), timeout);
    }

    private static string NormalizeServer(string value)
    {
        string prefix = "";
        string rest = value;
        if (rest.StartsWith("tcp:", StringComparison.OrdinalIgnoreCase))
        {
            prefix = rest[..4];
            rest = rest[4..];
        }
        int cut = rest.IndexOfAny(['\\', ',']);
        string host = cut < 0 ? rest : rest[..cut];
        string tail = cut < 0 ? "" : rest[cut..];
        // "(local)" lets the driver use shared memory (also for a named instance); a TCP port or the
        // tcp: prefix needs a host name.
        if (host is "." or "" || host.Equals("(local)", StringComparison.OrdinalIgnoreCase))
            host = prefix.Length > 0 || tail.StartsWith(',') ? "localhost" : "(local)";
        return prefix + host + tail;
    }

    // ODBC values with separators or braces are written in braces, a closing brace doubled.
    private static string Quote(string v) =>
        v.IndexOfAny([';', '{', '}', '=']) >= 0 || v != v.Trim() ? "{" + v.Replace("}", "}}") + "}" : v;

    // The SQL Server ODBC drivers installed for this process' bitness.
    public static List<string> InstalledDrivers()
    {
        List<string> list = [];
        if (!OperatingSystem.IsWindows())
            return list;
        try
        {
            using Microsoft.Win32.RegistryKey? key =
                Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\ODBC\ODBCINST.INI\ODBC Drivers");
            if (key != null)
            {
                foreach (string name in key.GetValueNames())
                {
                    if (name.Contains("SQL Server", StringComparison.OrdinalIgnoreCase)
                        && string.Equals(key.GetValue(name) as string, "Installed", StringComparison.OrdinalIgnoreCase))
                        list.Add(name);
                }
            }
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
        }
        return list;
    }

    // The newest installed SQL Server driver; "SQL Server" (part of Windows) when none is found.
    public static string PickDriver()
    {
        List<string> installed = InstalledDrivers();
        foreach (string name in s_preferred)
        {
            if (installed.Any(i => i.Equals(name, StringComparison.OrdinalIgnoreCase)))
                return name;
        }
        return installed.FirstOrDefault() ?? "SQL Server";
    }
}
