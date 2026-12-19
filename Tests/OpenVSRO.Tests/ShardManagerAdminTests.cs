using OpenVSRO.BSNet;
using OpenVSRO.ServerCommon.Db;
using OpenVSRO.ServerCommon.Reference;
using OpenVSRO.ServerCommon.Util;
using OpenVSRO.ServerFramework;
using OpenVSRO.ShardManager;
using OpenVSRO.ShardManager.Admin;

namespace OpenVSRO.Tests;

/// <summary>
/// The SMC admin queries, the char data editor, the shard maintainer and the one-by-one processor
/// of SR_ShardManager (wave 3e). Partial: the char data selector, the char data editor, the log
/// selector / statement jobs and the maintenance tasks each have their own file
/// (ShardManagerAdminTests.&lt;topic&gt;.cs).
/// </summary>
internal static partial class ShardManagerAdminTests
{
    private static void Check(bool condition, string what)
    {
        if (!condition)
            throw new Exception("check failed: " + what);
    }

    /// <summary>The bytes after the header of a message, as hex.</summary>
    private static string AdmHex(Msg msg) => Convert.ToHexString(msg.Data.AsSpan(Msg.HeaderSize, msg.WritePos - Msg.HeaderSize));

    /// <summary>A DWORD as its 4 little-endian bytes in hex.</summary>
    private static string AdmLe32(uint dw) => Convert.ToHexString(BitConverter.GetBytes(dw));

    /// <summary>A WORD as its 2 little-endian bytes in hex.</summary>
    private static string AdmLe16(ushort w) => Convert.ToHexString(BitConverter.GetBytes(w));

    /// <summary>A string as {WORD length, ANSI characters} in hex.</summary>
    private static string AdmStr(string text) =>
        Convert.ToHexString(BitConverter.GetBytes((ushort)text.Length)) + Convert.ToHexString(System.Text.Encoding.ASCII.GetBytes(text));

    /// <summary>A request of the SMC after its opcode: {DWORD request ID, string operator}; the job's fields follow.</summary>
    private static Msg AdmRequest(ushort wOpcode, uint dwRequestID = 7, string op = "gm", uint dwSession = 0x55) =>
        new Msg(wOpcode) { SessionId = dwSession }.WriteUInt32(dwRequestID).WriteString(op);

    /// <summary>The response of a job, ready to be read from its start.</summary>
    private static MassiveMsg AdmRead(MassiveMsg response)
    {
        response.BeginRead();
        return response;
    }

    /// <summary>A {WORD length, characters} text of a response.</summary>
    private static string AdmText(MassiveMsg msg)
    {
        int nLen = msg.ReadUInt16();
        return Ansi.Encoding.GetString(msg.ReadBytes(nLen));
    }

    /// <summary>
    /// The shard objects with the instance tables registered from their declarations (no DB
    /// connection) and a main process; the asserts are collected.
    /// </summary>
    private sealed class AdmScope : IDisposable
    {
        private readonly Action<string>? _oldAssert = ServerCommonDiagnostics.AssertHandler;
        private readonly Action<string>? _oldBox = ServerCommonDiagnostics.MessageBoxHandler;

        public readonly List<string> Asserts = [];
        public readonly ShardServices Services;
        public readonly ShardMainProcess Main;

        public AdmScope()
        {
            ServerCommonDiagnostics.AssertHandler = Asserts.Add;
            ServerCommonDiagnostics.MessageBoxHandler = _ => { };
            ShardDb db = new(bDescribeFromDeclaration: true) { Mode = ShardDb.ConnectMode };
            Check(db.RegisterInstanceTables(), "register the instance tables");
            Services = new ShardServices(db, new ReferenceData());
            Main = new ShardMainProcess(Services);
        }

        /// <summary>A job of the class whose response goes to <paramref name="sink"/> (AdminQueryJob.ResponseSink).</summary>
        public T Job<T>(List<MassiveMsg> sink) where T : AdminQueryJob, new()
        {
            T job = AdminQueryJob.Create<T>(Services);
            job.ResponseSink = sink.Add;
            return job;
        }

        public void Dispose()
        {
            ServerCommonDiagnostics.AssertHandler = _oldAssert;
            ServerCommonDiagnostics.MessageBoxHandler = _oldBox;
        }
    }
}
