using JmxVsro.GameServer;
using JmxVsro.ServerFramework;

namespace JmxVsro.Tests;

internal static partial class GameServerTests
{
    // A module with a frame command, to count the console's calls.
    private sealed class ConsoleTestApp : ServerApp
    {
        public int Dumps;
        public int FrameCommands;
        public override string ModuleName => "ConsoleTest";
        protected override string? FrameCommandName => "reloadquests";
        public override void CustomDump() => ++Dumps;
        public override void OnFrameCommand() => ++FrameCommands;
    }

    public static void ConsoleCommands()
    {
        ConsoleTestApp app = new();
        app.ExecuteConsoleCommand("  dump ");
        app.ExecuteConsoleCommand("ReloadQuests");
        app.ExecuteConsoleCommand("");
        app.ExecuteConsoleCommand("help");
        Check(app.Dumps == 1 && app.FrameCommands == 1, $"dump {app.Dumps}, frame command {app.FrameCommands}");

        using DiagScope diag = new();
        Game game = CharDataServices(CharDataRefData()).Game;
        game.DumpObjects();                                       // an empty world
        Check(diag.Logs.Take(6).SequenceEqual([
            "=============== GObj Related =================",
            "Item >> GObj Count:0, Record Usage: 0 / 0",
            "NPC(NPC + MOB + COS) >> GObj Count:0, Record Usage: 0 / 0",
            "PC >> GObj Count:0, Record Usage: 0 / 0",
            "Struct >> GObj Count:0, Record Usage: 0 / 0",
            "SkillObj >> GObj Count:0, Record Usage: 0 / 0",
        ]), "the kinds: " + string.Join(" | ", diag.Logs));
        Check(diag.Logs.Contains("=============== Raw Records =================") && diag.Logs.LastOrDefault() == "=============================================", "the record part and the end line");
    }
}
