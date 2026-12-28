namespace JmxVsro.GameServer.Commands.Gm;

// The moderation commands of OnGMCommandReq: 13 BanPlayer, 14 Invisible / 15 Invincible
// (GMSetBodyMode, sub_520DE0).
public static partial class GmCommands
{
    /// <summary>The body modes of the GM commands 14 (Invisible) and 15 (Invincible).</summary>
    public const byte BodyModeInvisible = 4, BodyModeInvincible = 3;

    /// <summary>The disconnect reason of command 13.</summary>
    public const byte BanReason = 4;

    /// <summary>
    /// Command 13, BanPlayer {name}: the player of the name is disconnected (reason 4), {1, 13};
    /// no player of the name here {2, 0x1404}.
    /// </summary>
    private static void OnBanPlayer(GmCommandContext ctx)
    {
        string name = ctx.Request.ReadString();
        if (ctx.Game.FindPlayerByName(name) is { } target)
        {
            ctx.Game.DisconnectPlayer(target, BanReason);
            ctx.WriteResult(1, ctx.Command);
            ctx.Log = Fit("BanPlayer: " + name);
        }
        else
        {
            ctx.WriteResult(2, ErrorNoPlayer);
        }
    }

    /// <summary>
    /// GMSetBodyMode (sub_520DE0): 14 Invisible (body mode 4), 15 Invincible (3) for the GM and
    /// the GM's COS (<see cref="Objects.Cos.CosManager.SetBodyModeAll"/>). The mode again goes back
    /// to normal (0, "X: To Normal"); in the modes 1, 2, 5 and 6 {2, 0x1405}; else the new mode
    /// ("FROM: To X", the log naming the previous mode); {1, command}.
    /// </summary>
    /// <remarks>The log follows the C++ source; its note says the binary names the new mode twice ("Invisible: To Invisible").</remarks>
    private static void OnSetBodyMode(GmCommandContext ctx)
    {
        Objects.PlayerCharacter pc = ctx.Player;
        byte byCurrent = pc.BodyMode;
        bool bInvisible = ctx.Command == 14;
        byte byMode = bInvisible ? BodyModeInvisible : BodyModeInvincible;
        string mode = bInvisible ? "Invisible" : "Invincible";
        if (byCurrent == byMode)
        {
            pc.SetBodyMode(0, 0xFF, 0.0f, 0);
            pc.CosMgr.SetBodyModeAll(0);
            ctx.WriteResult(1, ctx.Command);
            ctx.Log = Fit($"{mode}: To Normal");
        }
        else if (byCurrent == 1 || byCurrent == 2 || byCurrent == 5 || byCurrent == 6)
        {
            ctx.WriteResult(2, ErrorBodyMode);
        }
        else
        {
            pc.SetBodyMode(byMode, 0xFF, 0.0f, 0);
            pc.CosMgr.SetBodyModeAll(byMode);
            ctx.WriteResult(1, ctx.Command);
            string from = byCurrent == BodyModeInvincible ? "Invincible" : byCurrent == BodyModeInvisible ? "Invisible" : "Normal";
            ctx.Log = Fit($"{from}: To {mode}");
        }
    }
}
