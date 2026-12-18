using OpenVSRO.BSNet;
using OpenVSRO.ServerFramework;

namespace OpenVSRO.SMC.Core;

// What a plugin gets (sPluginCreateInfo): the connection, the architecture, the settings and
// the log.
public sealed class SmcContext(SmcNet net, SmcArchitecture arch, SmcSetting setting)
{
    public SmcNet Net { get; } = net;
    public SmcArchitecture Arch { get; } = arch;
    public SmcSetting Setting { get; } = setting;

    public void Log(uint dwFlags, string text) => SmcLog.Write(dwFlags, text);
}

// A tool of the console (ISMPlugin). The original loaded each from SMPlugins\<name>.dll; here
// they are built in and listed in SmcPlugins.
public interface ISmcPlugin
{
    // The tab name.
    string Name { get; }
    // The plugin's page.
    Control View { get; }
    // A message of the division manager the console does not handle itself: msg, or massive
    // for a massive message. True when the plugin used it; the console then stops (except for
    // 0xB203, which every plugin gets).
    bool OnMsg(Msg? msg, MassiveMsg? massive);
}

// The built-in plugins by their original file name (SMPlugins\<FileName>.dll). The console
// shows a plugin when the user's security group has "SMC_Plugin_<FileName>".
public static class SmcPlugins
{
    public sealed record Entry(string FileName, Func<SmcContext, ISmcPlugin> Create);

    private static readonly List<Entry> s_entries = [];

    public static IReadOnlyList<Entry> Entries => s_entries;

    public static void Register(string fileName, Func<SmcContext, ISmcPlugin> create) =>
        s_entries.Add(new Entry(fileName, create));
}
