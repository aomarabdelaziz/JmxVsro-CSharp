using OpenVSRO.SMC.Core;

namespace OpenVSRO.SMC.Plugins;

// The built-in plugins, by the file name of the original DLL (SMPlugins\<name>.dll).
public static class PluginRegistry
{
    public static void RegisterAll()
    {
        if (SmcPlugins.Entries.Count != 0)
            return;
        SmcPlugins.Register("CAS", c => new CAS(c));
        SmcPlugins.Register("ConcurrentUserLog", c => new ConcurrentUserLog(c));
        SmcPlugins.Register("IPBlock", c => new IPBlock(c));
        SmcPlugins.Register("ModulePatch", c => new ModulePatch(c));
        SmcPlugins.Register("Notice", c => new Notice(c));
        SmcPlugins.Register("Security", c => new Security(c));
        SmcPlugins.Register("ServerControl", c => new ServerControl(c));
        SmcPlugins.Register("SR_Notice", c => new SRNotice(c));
        SmcPlugins.Register("SR_Scheduler", c => new SRScheduler(c));
        SmcPlugins.Register("SR_Statistics", c => new SRStatistics(c));
        SmcPlugins.Register("SR_UserData", c => new SRUserData(c));
        SmcPlugins.Register("SR_UserEdit", c => new SRUserEdit(c));
        SmcPlugins.Register("SR_UserLog", c => new SRUserLog(c));
        SmcPlugins.Register("SR_UserPunishment", c => new SRUserPunishment(c));
        SmcPlugins.Register("UserControl", c => new UserControl(c));
        SmcPlugins.Register("UserStatistics", c => new UserStatistics(c));
    }
}
