using OpenVSRO.BSNet;
using OpenVSRO.ServerFramework;

namespace OpenVSRO.DownloadServer.Patches;

/// <summary>Opcodes of the patch traffic between the DownloadServer and the managers.</summary>
public static class PatchOpcodes
{
    /// <summary>Massive, from the DivisionManager: the module versions and the patch files.</summary>
    public const ushort ModuleVersionAck = 0xA306;

    /// <summary>Massive, from the GlobalManager: WORD count, count × ModuleVersionFile.</summary>
    public const ushort PatchRelayReq = 0x6305;

    /// <summary>Answer to <see cref="PatchRelayReq"/>: BYTE 1.</summary>
    public const ushort PatchRelayAck = 0xA305;

    /// <summary>To the GlobalManager when its cord is up: asks it for the patch files again.</summary>
    public const ushort PatchReset = 0x6306;

    /// <summary>Relayed: the patch is prepared.</summary>
    public const ushort PatchDoneReq = 0x6308;

    /// <summary>Answer to <see cref="PatchDoneReq"/>: BYTE 1.</summary>
    public const ushort PatchDoneAck = 0xA309;
}

/// <summary>The patch files the GlobalManager hands over with 0x6305.</summary>
public sealed record PatchFileList(List<ModuleVersionFile> Files)
{
    /// <summary>
    /// The folder below download_files the files are fetched into: "&lt;module ID&gt;_&lt;byte 9&gt;"
    /// of the last file, as in the original (all files of one relay belong to one module).
    /// </summary>
    public string FolderName => Files.Count == 0 ? string.Empty : $"{Files[^1].ModuleId}_{Files[^1].B9}";
}

/// <summary>The module versions and patch files of the DivisionManager (0xA306).</summary>
public sealed record ModuleVersionData(List<ModuleVersionRecord> Modules, List<ModuleVersionFile> Files);

/// <summary>Reads and builds the patch messages. No state: the main process does the I/O.</summary>
public static class PatchMessages
{
    private const byte ResultFailed = 2;
    private const byte Ok = 1;

    /// <summary>0x6305 {WORD count, count × ModuleVersionFile}.</summary>
    public static PatchFileList ReadPatchRelayRequest(MassiveMsg msg)
    {
        ushort count = msg.ReadUInt16();
        List<ModuleVersionFile> files = new(count);
        for (int i = 0; i < count; i++)
            files.Add(ReadRecord<ModuleVersionFile>(msg));
        return new PatchFileList(files);
    }

    /// <summary>
    /// 0xA306 {BYTE result, list of modules, list of files}; each list is BYTE more, then
    /// (record, BYTE more)... until more is 0. Null when the result is 2 (the DivisionManager
    /// could not read its data).
    /// </summary>
    public static ModuleVersionData? ReadModuleVersionAck(MassiveMsg msg)
    {
        if (msg.ReadByte() == ResultFailed)
            return null;
        List<ModuleVersionRecord> modules = ReadList<ModuleVersionRecord>(msg);
        List<ModuleVersionFile> files = ReadList<ModuleVersionFile>(msg);
        return new ModuleVersionData(modules, files);
    }

    public static Msg CreatePatchRelayAck() => new Msg(PatchOpcodes.PatchRelayAck).WriteByte(Ok);

    public static Msg CreatePatchDoneAck() => new Msg(PatchOpcodes.PatchDoneAck).WriteByte(Ok);

    public static Msg CreatePatchReset() => new(PatchOpcodes.PatchReset);

    private static List<T> ReadList<T>(MassiveMsg msg) where T : PackedRecord, new()
    {
        List<T> list = [];
        while (msg.ReadByte() != 0)
            list.Add(ReadRecord<T>(msg));
        return list;
    }

    private static T ReadRecord<T>(MassiveMsg msg) where T : PackedRecord, new()
    {
        T record = new();
        msg.Read(record.Raw);
        return record;
    }
}
