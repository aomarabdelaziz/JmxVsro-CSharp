using System.Windows.Media;

using OpenVSRO.SroUi.Wpf;
using OpenVSRO.SroUi.Wpf.Controls;

namespace OpenVSRO.Certification.Portal;

// Body and cord states in the words and colours of the portal (the protocol names are Blue, Gray, ...).
internal static class StateText
{
    public static string Body(uint s) => s switch
    {
        BodyState.Blue => "Running",
        BodyState.Gray => "Standby",
        BodyState.Wait => "Waiting",
        BodyState.Busy => "Busy",
        BodyState.Cert => "Certifying",
        BodyState.Red => "Error",
        BodyState.Exit => "Exited",
        BodyState.Hide => "Hidden",
        _ => "Offline",
    };

    // With the protocol name, for the tables: "Running · Blue".
    public static string BodyLong(uint s) => $"{Body(s)} · {BodyState.Name(s)}";

    public static string Tip(uint s) => s switch
    {
        BodyState.Blue => "Running: the module is up and its service is started (state Blue)",
        BodyState.Gray => "Standby: the module is up, its service is not started (state Gray)",
        BodyState.Red => "Error (state Red)",
        _ => $"State {BodyState.Name(s)}",
    };

    public static Brush BodyBrush(uint s) => s switch
    {
        BodyState.Blue => Palette.Brush("#8fb4ff"),
        BodyState.Gray => Palette.Brush("#6a8cc0"),
        BodyState.Wait or BodyState.Busy or BodyState.Cert => Palette.Brush("#e0b04f"),
        BodyState.Red => Palette.Brush("#e06464"),
        _ => Palette.Brush("#77705f"),
    };

    public static Brush CordBrush(uint s) => s == BodyState.CordEstablished ? Palette.Brush("#e8c97a") : Palette.Brush("#77705f");
}
