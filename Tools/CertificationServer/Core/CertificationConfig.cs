using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace OpenVSRO.Certification;

public enum CertSecurityMode
{
    // Handshake option 0x01, no packet security (what Replace.Certification sends).
    None,
    // Options 0x06: Blowfish key and count/CRC seeds, as a BSNet server without key exchange.
    Basic,
}

public sealed class ConfigException(string message) : Exception(message);

public sealed class BillingConfig
{
    public string IP { get; set; } = "127.0.0.1";
    public ushort Port { get; set; } = 15778;
    // Account database (SRO_VT_ACCOUNT), ADO.NET form.
    public string ConnectionString { get; set; } = "";
    // Extension: ODBC driver for the account database; empty picks an installed one.
    public string? OdbcDriver { get; set; }
    public List<string> WhitelistHosts { get; set; } = [];
    public List<string> WhitelistIPs { get; set; } = [];
    // Extension: SR_GameServer.exe to read the silk data hash key from, as written in the file.
    public string? SilkHashKeySource { get; set; }
    // Extension: the key itself instead of the binary.
    public string? SilkHashKey { get; set; }
}

// Certification.xml, the configuration file of Replace.Certification (XmlSerializer of
// CertificationConfig), read as it is. The elements marked "extension" are ignored by the .NET
// tool, so one file serves both:
//
//   <CertificationConfig>
//     <CertificationConnectionString>...SRO_CERTIFICATION...</CertificationConnectionString>
//     <CertificationOdbcDriver>ODBC Driver 18 for SQL Server</CertificationOdbcDriver>  (extension)
//     <Billing IP="127.0.0.1" Port="15778">
//       <ConnectionString>...SRO_VT_ACCOUNT...</ConnectionString>
//       <OdbcDriver/>                                                   (extension)
//       <WhitelistHosts><string>localhost</string></WhitelistHosts>
//       <WhitelistIPs><string>127.0.0.1</string></WhitelistIPs>
//       <SilkHashKeySource>..\SR_GameServer.exe</SilkHashKeySource>     (extension)
//       <SilkHashKey/>                                                  (extension)
//     </Billing>
//     <CertificationModule>Certification</CertificationModule>          (extension)
//     <Security Mode="None" ConstantsSource="..\GatewayServer.exe"/>    (extension)
//     <Listen IP="" Port=""/>                                           (extension)
//   </CertificationConfig>
public sealed class CertificationConfig
{
    public const string FileName = "Certification.xml";

    public string Path { get; set; } = "";
    public string CertificationConnectionString { get; set; } = "";
    public string? CertificationOdbcDriver { get; set; }
    public BillingConfig? Billing { get; set; }
    public string CertificationModule { get; set; } = "Certification";
    public CertSecurityMode SecurityMode { get; set; } = CertSecurityMode.None;
    // Read for compatibility; the C# server has the CRC seed table of BSNet and does not need it.
    public string? SecurityConstantsSource { get; set; }
    public string? ListenIP { get; set; }
    public ushort? ListenPort { get; set; }
    // Read for compatibility; the C# server sends no crash reports.
    public string? CrashReportDsn { get; set; }

    public string BaseDirectory => System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(Path)) ?? ".";

    // Relative paths are relative to the configuration file.
    public string ResolvePath(string path) =>
        System.IO.Path.IsPathRooted(path) ? path : System.IO.Path.GetFullPath(System.IO.Path.Combine(BaseDirectory, path));

    // Looks for the file: the given path, then <exe dir>\Config\Certification.xml,
    // <exe dir>\Certification.xml, then the same two in the current directory.
    public static string? Find(string? argument)
    {
        if (!string.IsNullOrEmpty(argument))
            return argument;
        string exe = AppContext.BaseDirectory;
        string cwd = Directory.GetCurrentDirectory();
        string[] candidates =
        [
            System.IO.Path.Combine(exe, "Config", FileName), System.IO.Path.Combine(exe, FileName),
            System.IO.Path.Combine(cwd, "Config", FileName), System.IO.Path.Combine(cwd, FileName),
        ];
        return candidates.FirstOrDefault(File.Exists);
    }

    // Where a new file is created when there is none: <exe dir>\Config\Certification.xml.
    public static string DefaultPath => System.IO.Path.Combine(AppContext.BaseDirectory, "Config", FileName);

    public static CertificationConfig Load(string path)
    {
        string text;
        try
        {
            text = File.ReadAllText(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new ConfigException($"cannot read {path}: {e.Message}");
        }
        return Parse(text, path);
    }

    public static CertificationConfig Parse(string text, string path)
    {
        XDocument doc;
        try
        {
            doc = XDocument.Parse(text.TrimStart('﻿'));
        }
        catch (XmlException e)
        {
            throw new ConfigException("invalid XML: " + e.Message);
        }
        XElement root = doc.Root ?? throw new ConfigException("empty document");
        if (!Is(root, "CertificationConfig"))
            throw new ConfigException($"root element is <{root.Name.LocalName}>, expected <CertificationConfig>");

        CertificationConfig c = new() { Path = path };
        c.CertificationConnectionString = Text(root, "CertificationConnectionString") is { Length: > 0 } cs
            ? cs
            : throw new ConfigException("CertificationConnectionString is missing");
        c.CertificationOdbcDriver = NonEmpty(Text(root, "CertificationOdbcDriver"));

        if (Child(root, "Billing") is { } b)
        {
            string port = Attr(b, "Port") ?? "15778";
            c.Billing = new BillingConfig
            {
                IP = Attr(b, "IP") ?? "127.0.0.1",
                Port = ushort.TryParse(port, NumberStyles.Integer, CultureInfo.InvariantCulture, out ushort p)
                    ? p
                    : throw new ConfigException($"Billing Port '{port}' is invalid"),
                ConnectionString = Text(b, "ConnectionString") ?? "",
                OdbcDriver = NonEmpty(Text(b, "OdbcDriver")),
                WhitelistHosts = StringList(b, "WhitelistHosts"),
                WhitelistIPs = StringList(b, "WhitelistIPs"),
                SilkHashKeySource = NonEmpty(Text(b, "SilkHashKeySource")),
                SilkHashKey = NonEmpty(Text(b, "SilkHashKey")),
            };
        }

        if (Child(root, "Security") is { } s)
        {
            c.SecurityMode = Attr(s, "Mode")?.ToLowerInvariant() switch
            {
                null or "none" => CertSecurityMode.None,
                "basic" => CertSecurityMode.Basic,
                string other => throw new ConfigException($"unknown Security Mode '{other}'"),
            };
            c.SecurityConstantsSource = Attr(s, "ConstantsSource");
        }

        if (Child(root, "Listen") is { } l)
        {
            c.ListenIP = Attr(l, "IP");
            if (Attr(l, "Port") is { } lp)
            {
                c.ListenPort = ushort.TryParse(lp, NumberStyles.Integer, CultureInfo.InvariantCulture, out ushort v)
                    ? v
                    : throw new ConfigException($"Listen Port '{lp}' is invalid");
            }
        }

        c.CertificationModule = NonEmpty(Text(root, "CertificationModule")) ?? "Certification";
        c.CrashReportDsn = NonEmpty(Text(root, "CrashReportDsn"));
        return c;
    }

    // Writes the values into the file at Path. An existing file keeps its comments and the
    // elements this class does not know; empty optional values remove their element.
    public void Save()
    {
        XDocument doc;
        if (File.Exists(Path))
        {
            try
            {
                // Whitespace is not kept: the writer indents the whole file again, new elements too.
                doc = XDocument.Load(Path);
            }
            catch (XmlException)
            {
                doc = NewDocument();
            }
        }
        else
        {
            doc = NewDocument();
        }
        XElement root = doc.Root!;
        if (!Is(root, "CertificationConfig"))
        {
            doc = NewDocument();
            root = doc.Root!;
        }

        SetText(root, "CertificationConnectionString", CertificationConnectionString);
        SetText(root, "CertificationOdbcDriver", CertificationOdbcDriver);

        if (Billing is { } b)
        {
            XElement be = Child(root, "Billing") ?? Add(root, "Billing");
            be.SetAttributeValue("IP", b.IP);
            be.SetAttributeValue("Port", b.Port.ToString(CultureInfo.InvariantCulture));
            SetText(be, "ConnectionString", b.ConnectionString, keepEmpty: true);
            SetText(be, "OdbcDriver", b.OdbcDriver);
            SetList(be, "WhitelistHosts", b.WhitelistHosts);
            SetList(be, "WhitelistIPs", b.WhitelistIPs);
            SetText(be, "SilkHashKeySource", b.SilkHashKeySource);
            SetText(be, "SilkHashKey", b.SilkHashKey);
        }
        else
        {
            Child(root, "Billing")?.Remove();
        }

        SetText(root, "CertificationModule",
            CertificationModule.Equals("Certification", StringComparison.OrdinalIgnoreCase) ? null : CertificationModule);

        XElement? sec = Child(root, "Security");
        if (SecurityMode == CertSecurityMode.None && string.IsNullOrEmpty(SecurityConstantsSource))
        {
            sec?.Remove();
        }
        else
        {
            sec ??= Add(root, "Security");
            sec.SetAttributeValue("Mode", SecurityMode.ToString());
            sec.SetAttributeValue("ConstantsSource", NonEmpty(SecurityConstantsSource));
        }

        XElement? listen = Child(root, "Listen");
        if (string.IsNullOrEmpty(ListenIP) && ListenPort == null)
        {
            listen?.Remove();
        }
        else
        {
            listen ??= Add(root, "Listen");
            listen.SetAttributeValue("IP", NonEmpty(ListenIP));
            listen.SetAttributeValue("Port", ListenPort?.ToString(CultureInfo.InvariantCulture));
        }

        Directory.CreateDirectory(BaseDirectory);
        XmlWriterSettings settings = new() { Indent = true, Encoding = new System.Text.UTF8Encoding(false) };
        using XmlWriter w = XmlWriter.Create(Path, settings);
        doc.Save(w);
    }

    // A new configuration with the values of the example file.
    public static CertificationConfig CreateDefault(string path) => new()
    {
        Path = path,
        CertificationConnectionString = "Data Source=.\\SQLEXPRESS;Initial Catalog=SRO_CERTIFICATION;User ID=sa;Password=",
        Billing = new BillingConfig
        {
            ConnectionString = "Data Source=.\\SQLEXPRESS;Initial Catalog=SRO_VT_ACCOUNT;User ID=sa;Password=",
            WhitelistHosts = ["localhost"],
            WhitelistIPs = ["127.0.0.1"],
        },
    };

    private static XDocument NewDocument()
    {
        XNamespace xsi = "http://www.w3.org/2001/XMLSchema-instance";
        XNamespace xsd = "http://www.w3.org/2001/XMLSchema";
        return new XDocument(new XDeclaration("1.0", null, null),
            new XElement("CertificationConfig",
                new XAttribute(XNamespace.Xmlns + "xsi", xsi.NamespaceName),
                new XAttribute(XNamespace.Xmlns + "xsd", xsd.NamespaceName)));
    }

    private static bool Is(XElement e, string name) => e.Name.LocalName.Equals(name, StringComparison.OrdinalIgnoreCase);

    private static XElement? Child(XElement e, string name) => e.Elements().FirstOrDefault(c => Is(c, name));

    private static XElement Add(XElement parent, string name)
    {
        XElement e = new(parent.Name.Namespace + name);
        parent.Add(e);
        return e;
    }

    private static string? Text(XElement e, string name) => Child(e, name)?.Value.Trim();

    private static string? NonEmpty(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private static string? Attr(XElement e, string name) =>
        NonEmpty(e.Attributes().FirstOrDefault(a => a.Name.LocalName.Equals(name, StringComparison.OrdinalIgnoreCase))?.Value);

    private static List<string> StringList(XElement e, string name) =>
        Child(e, name)?.Elements().Select(c => c.Value.Trim()).Where(v => v.Length > 0).ToList() ?? [];

    private static void SetText(XElement parent, string name, string? value, bool keepEmpty = false)
    {
        XElement? e = Child(parent, name);
        if (string.IsNullOrWhiteSpace(value) && !keepEmpty)
        {
            e?.Remove();
            return;
        }
        (e ?? Add(parent, name)).Value = value?.Trim() ?? "";
    }

    private static void SetList(XElement parent, string name, List<string> values)
    {
        XElement e = Child(parent, name) ?? Add(parent, name);
        e.RemoveNodes();
        foreach (string v in values.Where(v => !string.IsNullOrWhiteSpace(v)))
            e.Add(new XElement(parent.Name.Namespace + "string", v.Trim()));
    }
}
