using System.Buffers.Binary;
using System.Text;
using OpenVSRO.BSNet;
using OpenVSRO.DownloadServer;
using OpenVSRO.DownloadServer.Clients;
using OpenVSRO.DownloadServer.Patches;
using OpenVSRO.ServerFramework;

namespace OpenVSRO.Tests;

internal static class DownloadServerTests
{
    private static void Check(bool condition, string what)
    {
        if (!condition)
            throw new Exception("check failed: " + what);
    }

    public static void Options()
    {
        static DownloadServerOptions Parse(string? value) =>
            DownloadServerOptions.Parse(key => key == DownloadServerOptions.UserLimitKey ? value : null);

        DownloadServerOptions none = Parse(null);
        Check(none.ConfiguredUserLimit is null && none.UserLimit is null, "no USER_LIMIT: unlimited");

        DownloadServerOptions limited = Parse("3000");
        Check(limited.ConfiguredUserLimit == 3000 && limited.UserLimit == 3000u, "USER_LIMIT 3000");

        DownloadServerOptions minusOne = Parse("-1");
        Check(minusOne.ConfiguredUserLimit == -1 && minusOne.UserLimit is null, "-1 means unlimited");

        Check(Parse(" 12abc").UserLimit == 12u, "atol: leading blanks, trailing text ignored");
        Check(Parse("abc").UserLimit == 0u, "atol: no digits is 0");
    }

    public static void SessionLimiter()
    {
        ClientSessionLimiter limiter = new(limit: 2);
        Check(limiter.TryAdmit(1) && limiter.TryAdmit(2), "two sessions admitted");
        Check(!limiter.TryAdmit(3), "third refused");
        Check(limiter.TryAdmit(1), "a counted session is admitted again");
        Check(limiter.Count == 2, "count 2");

        limiter.Release(1);
        Check(limiter.Count == 1 && limiter.TryAdmit(3), "a released slot is reused");
        limiter.Release(99);
        Check(limiter.Count == 2, "releasing an unknown session changes nothing");

        ClientSessionLimiter unlimited = new(limit: null);
        for (uint id = 1; id <= 10_000; id++)
            Check(unlimited.TryAdmit(id), "unlimited admits");
        Check(unlimited.Count == 10_000, "unlimited still counts");
    }

    public static void PatchRelayMessages()
    {
        // 0x6305 {WORD count, count × record}
        MassiveMsg relay = new(MassiveMode.Write) { Opcode = PatchOpcodes.PatchRelayReq };
        relay.WriteUInt16(2);
        relay.Write(PatchFile(id: 7, version: 3, moduleId: 9, b9: 1, "a.pk2", ".").Raw);
        relay.Write(PatchFile(id: 8, version: 3, moduleId: 9, b9: 2, "b.dll", "Media").Raw);
        relay.BeginRead();

        PatchFileList list = PatchMessages.ReadPatchRelayRequest(relay);
        Check(list.Files.Count == 2, "two files");
        Check(list.Files[0].Id == 7 && list.Files[0].Name == "a.pk2", "first file");
        Check(list.Files[1].FilePath == "Media" && list.Files[1].FileSize == 1234, "second file");
        Check(list.FolderName == "9_2", "folder from the last file");
        Check(relay.UnreadSize == 0, "fully read");
        Check(new PatchFileList([]).FolderName == string.Empty, "no folder without files");

        // 0xA306 {BYTE result, modules list, files list}
        MassiveMsg versions = new(MassiveMode.Write) { Opcode = PatchOpcodes.ModuleVersionAck };
        versions.WriteByte(1);
        versions.WriteByte(1).Write(new ModuleVersionRecord().Raw);
        versions.WriteByte(0);
        versions.WriteByte(1).Write(PatchFile(1, 1, 9, 1, "x", ".").Raw);
        versions.WriteByte(1).Write(PatchFile(2, 1, 9, 1, "y", ".").Raw);
        versions.WriteByte(0);
        versions.BeginRead();

        ModuleVersionData? data = PatchMessages.ReadModuleVersionAck(versions);
        Check(data is { Modules.Count: 1, Files.Count: 2 }, "one module, two files");
        Check(versions.UnreadSize == 0, "fully read");

        MassiveMsg failed = new(MassiveMode.Write) { Opcode = PatchOpcodes.ModuleVersionAck };
        failed.WriteByte(2);
        failed.BeginRead();
        Check(PatchMessages.ReadModuleVersionAck(failed) is null, "result 2: no data");

        // Answers
        Msg ack = PatchMessages.CreatePatchRelayAck();
        Check(ack.Opcode == 0xA305 && ack.ReadByte() == 1, "0xA305 {1}");
        Msg done = PatchMessages.CreatePatchDoneAck();
        Check(done.Opcode == 0xA309 && done.ReadByte() == 1, "0xA309 {1}");
        Check(PatchMessages.CreatePatchReset().Opcode == 0x6306, "0x6306");
    }

    private static ModuleVersionFile PatchFile(uint id, uint version, byte moduleId, byte b9, string name, string path)
    {
        ModuleVersionFile file = new();
        Span<byte> raw = file.Raw;
        BinaryPrimitives.WriteUInt32LittleEndian(raw[0..], id);
        BinaryPrimitives.WriteUInt32LittleEndian(raw[4..], version);
        raw[9] = b9;
        raw[10] = moduleId;
        Encoding.ASCII.GetBytes(name).CopyTo(raw[11..]);
        BinaryPrimitives.WriteUInt32LittleEndian(raw[523..], 1234);
        raw[549] = 1;
        file.FilePath = path;
        return file;
    }
}
