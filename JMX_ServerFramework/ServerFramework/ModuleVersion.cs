using OpenVSRO.BSNet;

namespace OpenVSRO.ServerFramework;

// Client module versions and patch files (rows of _ModuleVersion / _ModuleVersionFile), loaded
// from the database or received from the division manager in 0xA306.
public static class ModuleVersion
{
    public static List<ModuleVersionRecord>? Modules;
    public static List<ModuleVersionFile>? Files;
    public static readonly SortedDictionary<byte, ModuleVersionRecord> ModuleMap = [];
    public static readonly Dictionary<uint, ModuleVersionFile> FileMap = [];

    // Takes both lists and indexes them; a path "." becomes "".
    public static bool StoreAndIndexLists(List<ModuleVersionFile> files, List<ModuleVersionRecord> modules)
    {
        Files = files;
        Modules = modules;
        foreach (ModuleVersionRecord module in modules)
            ModuleMap.TryAdd(module.ModuleId, module);
        foreach (ModuleVersionFile file in files)
        {
            if (Ansi.EqualsNoCase(file.FilePath, "."))
                file.FilePath = string.Empty;
            FileMap.TryAdd(file.Id, file);
        }
        return true;
    }

    public static void FreeAllData()
    {
        Modules = null;
        Files = null;
        ModuleMap.Clear();
        FileMap.Clear();
    }

    public static ModuleVersionFile? FindFile(uint dwFileId) => FileMap.GetValueOrDefault(dwFileId);

    // Latest version of the module, 0 when unknown.
    public static uint GetLatest(byte byModuleId) =>
        ModuleMap.TryGetValue(byModuleId, out ModuleVersionRecord? module) ? module.Version : 0;

    // Writes (BYTE 1, file) for every valid file of the module newer than dwVersion, then
    // BYTE 0. File: DWORD ID, WORD length + name, WORD length + path, DWORD size, BYTE +532.
    public static void WritePatchFiles(MassiveMsg msg, byte byModuleId, uint dwVersion)
    {
        foreach (ModuleVersionFile file in Files ?? [])
        {
            if (file.ModuleId != byModuleId || file.Version <= dwVersion)
                continue;
            msg.WriteByte(1);
            msg.WriteUInt32(file.Id);
            msg.WriteString(file.Name);
            msg.WriteString(file.FilePath);
            msg.WriteUInt32(file.FileSize);
            msg.WriteByte(file.B532);
        }
        msg.WriteByte(0);
    }
}
