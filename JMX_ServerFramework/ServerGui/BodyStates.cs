using System.Windows.Media;
using OpenVSRO.SroUi.Wpf;

namespace OpenVSRO.ServerGui;

// Server body states (ServerBody.State) in the words and colours of the windows; the vSRO names
// (the SMC's figure colours) are Blue, Gray, Red ...
public static class BodyStates
{
    public static string Name(int s) => s switch
    {
        0 => "None",
        1 => "Wait",
        2 => "Busy",
        3 => "Cert",
        4 => "Gray",
        5 => "Blue",
        6 => "Red",
        7 => "Exit",
        8 => "Hide",
        _ => "?",
    };

    public static string Word(int s) => s switch
    {
        1 => "Waiting",
        2 => "Initializing",
        3 => "Certifying",
        4 => "Standby",
        5 => "Running",
        6 => "Error",
        7 => "Exited",
        8 => "Stopped",
        _ => "Offline",
    };

    // "Running · Blue"
    public static string Long(int s) => $"{Word(s)} · {Name(s)}";

    public static Brush Brush(int s) => s switch
    {
        5 => Palette.Brush("#8fb4ff"),
        4 => Palette.Brush("#6a8cc0"),
        1 or 2 or 3 => Palette.Brush("#e0b04f"),
        6 => Palette.Brush("#e06464"),
        _ => Palette.Brush("#77705f"),
    };

    public static string Cord(uint s) => s == 2 ? "Established" : s == 0 ? "Blind" : $"{s}";

    public static Brush CordBrush(uint s) => s == 2 ? Palette.Brush("#e8c97a") : Palette.Brush("#77705f");
}
