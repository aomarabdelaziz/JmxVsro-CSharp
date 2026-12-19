using System.Text.Json;
using System.Text.Json.Serialization;

using JmxVsro.SroUi.Wpf;
using JmxVsro.SroUi.Wpf.Controls;

namespace JmxVsro.Certification.Portal.Shell;

// How a server body is started from the portal.
public sealed class LaunchEntry
{
    public string ExePath { get; set; } = "";
    public string Arguments { get; set; } = "";
}

// Portal preferences: %AppData%\JmxVsro\CertificationPortal\settings.json (taken over once from
// %AppData%\OpenVSRO\CertificationPortal, the folder before the rename).
public sealed class PortalSettings
{
    public double Width { get; set; } = 1360;
    public double Height { get; set; } = 860;
    public bool Maximized { get; set; }
    // Starts the server when the portal opens and a configuration is found.
    public bool AutoStartServer { get; set; } = true;
    // Seconds between two modules of "Start all".
    public double StartAllDelay { get; set; } = 2;
    public string? LastConfig { get; set; }
    // Launch settings per server body ID.
    public Dictionary<string, LaunchEntry> Launch { get; set; } = [];
    // The SMC (ServiceManager console) started with "Start SMC".
    public LaunchEntry? Smc { get; set; }

    // --demo: nothing is written.
    [JsonIgnore]
    public bool ReadOnly { get; set; }

    [JsonIgnore]
    public static string Folder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "JmxVsro", "CertificationPortal");

    // The settings file of the builds before the rename to JmxVsro.
    private static string OldFilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "OpenVSRO", "CertificationPortal", "settings.json");

    [JsonIgnore]
    public static string FilePath => Path.Combine(Folder, "settings.json");

    private static readonly JsonSerializerOptions s_json = new() { WriteIndented = true };

    public static PortalSettings Load()
    {
        try
        {
            string path = File.Exists(FilePath) ? FilePath : OldFilePath;
            if (File.Exists(path))
                return JsonSerializer.Deserialize<PortalSettings>(File.ReadAllText(path), s_json) ?? new PortalSettings();
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
        }
        return new PortalSettings();
    }

    public void Save()
    {
        if (ReadOnly)
            return;
        try
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, s_json));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }

    public LaunchEntry? LaunchFor(ushort bodyId) =>
        Launch.TryGetValue(bodyId.ToString(System.Globalization.CultureInfo.InvariantCulture), out LaunchEntry? e)
        && e.ExePath.Length > 0 ? e : null;

    public void SetLaunch(ushort bodyId, LaunchEntry? entry)
    {
        string key = bodyId.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (entry == null || entry.ExePath.Length == 0)
            Launch.Remove(key);
        else
            Launch[key] = entry;
        Save();
    }
}
