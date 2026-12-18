using System.Security.Cryptography;
using OpenVSRO.BSNet;
using OpenVSRO.SMC.Core;
using OpenVSRO.SMC.Plugins;
using OpenVSRO.SMC.UI;

namespace OpenVSRO.SMC;

internal static class Program
{
    // The settings (ServiceManager.cfg of the current directory), the login dialog, then the
    // main window with the connection to the division manager. The original refused to start
    // without the argument "1" (SMCUpdater.exe passes it); the port starts without it.
    [STAThread]
    private static int Main()
    {
        ApplicationConfiguration.Initialize();
        SmcSetting setting = SmcSetting.Instance;
        setting.CurrentDir = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (!setting.Load("ServiceManager.cfg"))
            setting.Load(Path.Combine(setting.CurrentDir, "ServiceManager.cfg"));
        setting.LoggedIn = false;
        PluginRegistry.RegisterAll();

        using LoginForm login = new();
        if (login.ShowDialog() != DialogResult.OK)
            return 0;
        setting.UserId = login.UserId;
        setting.PasswordMD5 = Md5Hex(login.Password);
        setting.SSNumber2MD5 = Md5Hex(login.SSNumber2);

        SmcNet net = SmcNet.Instance;
        SmcArchitecture arch = new(setting);
        net.Architecture = arch;
        SmcContext context = new(net, arch, setting);
        using FrameForm frame = new(context);
        SmcLog.Receiver = frame.PostLog;
        frame.Shown += (_, _) =>
        {
            if (!frame.StartNet())
                frame.Close();
        };
        Application.Run(frame);
        SmcLog.Receiver = null;
        arch.Clear();
        net.Shutdown();
        return 0;
    }

    // CMD5::GetHexDigest: lower-case hex of the text's bytes.
    public static string Md5Hex(string text) => Convert.ToHexStringLower(MD5.HashData(Ansi.Encoding.GetBytes(text)));
}
