using OpenVSRO.BSNet;
using OpenVSRO.ServerCommon.Db;
using OpenVSRO.ServerCommon.Reference;
using OpenVSRO.ServerFramework;
using OpenVSRO.ShardManager;

namespace OpenVSRO.Tests;

/// <summary>The ShardManager's own message loop (CMainProcess::Run).</summary>
internal static class ShardManagerLoopTests
{
    private static void Check(bool condition, string what)
    {
        if (!condition)
            throw new Exception("check failed: " + what);
    }

    /// <summary>
    /// A massive message (0x600D header and parts) through the main loop reaches its handler
    /// whole. The loop must not discard the parts the massive message keeps: that made the
    /// certification answer 0xA003 look empty ("Server certification failed").
    /// </summary>
    public static void MassivePartsSurviveTheLoop()
    {
        const ushort TestOpcode = 0x7FF1;
        const uint SessionId = 5;
        byte[] payload = new byte[6000];        // two parts and more
        new Random(7).NextBytes(payload);

        ShardDb db = new(bDescribeFromDeclaration: true) { Mode = ShardDb.ConnectMode };
        ShardServices services = new(db, new ReferenceData());
        ShardMainProcess main = new(services);
        byte[]? received = null;
        using ManualResetEventSlim done = new();
        main.AddHandler(TestOpcode, (_, _, _, massive) =>
        {
            if (massive != null)
                received = massive.ReadBytes(massive.UnreadSize);
            done.Set();
        });

        // The overlap task lookup of Initialize needs an engine (none is started).
        _ = NetEngine.Current ?? new NetEngine();
        ProcessTask task = new(ServerApp.TaskMain, main);
        Check(main.Initialize(task, null), "initialize the main process");

        MassiveMsg writer = new(MassiveMode.Write) { Opcode = TestOpcode };
        writer.Write(payload);
        Msg header = new Msg(MassiveMsg.Opcode600D).WriteByte(1).WriteUInt16((ushort)writer.Parts.Count).WriteUInt16(TestOpcode);
        header.SessionId = SessionId;
        task.Queue.Push(header);
        foreach (Msg part in writer.Parts)
        {
            part.SessionId = SessionId;
            part.ReadPos = Msg.HeaderSize;
            task.Queue.Push(part);
        }

        Thread loop = new(() => main.Run(task, 1)) { IsBackground = true };
        loop.Start();
        bool bDone = done.Wait(5000);
        task.Stop(2000);
        Check(writer.Parts.Count >= 2, "the message is split into several parts");
        Check(bDone, "the massive message reached its handler");
        Check(received != null && received.AsSpan().SequenceEqual(payload), "the handler got every byte of every part");
    }
}
