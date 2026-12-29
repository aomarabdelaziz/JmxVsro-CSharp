using System.Buffers.Binary;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using JmxVsro.BSNet;
using JmxVsro.ServerFramework;
using JmxVsro.SMC.Core;
using JmxVsro.SMC.UI;

namespace JmxVsro.SMC.Plugins;

// The file groups of VerData.dll (32-bit, stdcall): VDDLL_GetFileExtList enumerates the patch
// file extensions, VDDLL_GetPakName the pack directories. Two groups are added: ".cfg" (SMC
// config file) and ".html" (SMC mail template).
public sealed class VersionCheck : IDisposable
{
    public sealed record FileGroup(uint Id, string Extension, string Description, int Version);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int GetFileExtList(int nIndex, byte[] ext, int cbExt, byte[] desc, int cbDesc, out int nVersion);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int GetPakName(int nIndex, byte[] name, int cbName);

    private nint _module;
    private GetPakName? _getPakName;
    private readonly List<FileGroup> _groups = [];

    public IReadOnlyList<FileGroup> Groups => _groups;

    public bool Load()
    {
        if (!NativeLibrary.TryLoad("VerData.dll", out _module) &&
            !NativeLibrary.TryLoad(Path.Combine(AppContext.BaseDirectory, "VerData.dll"), out _module))
        {
            return false;
        }
        if (!NativeLibrary.TryGetExport(_module, "VDDLL_GetFileExtList", out nint pfnEnumerate))
        {
            Dispose();
            return false;
        }
        GetFileExtList enumerate = Marshal.GetDelegateForFunctionPointer<GetFileExtList>(pfnEnumerate);
        if (NativeLibrary.TryGetExport(_module, "VDDLL_GetPakName", out nint pfnPak))
            _getPakName = Marshal.GetDelegateForFunctionPointer<GetPakName>(pfnPak);
        for (int i = 0; ; ++i)
        {
            byte[] ext = new byte[260];
            byte[] desc = new byte[260];
            if (enumerate(i, ext, ext.Length, desc, desc.Length, out int nVersion) != 0)
                break;
            _groups.Add(new FileGroup((uint)_groups.Count + 1, "." + Ansi.ToLowerAscii(Ansi.GetFixedString(ext)),
                                      Ansi.GetFixedString(desc), nVersion));
        }
        AddFixedGroups();
        return true;
    }

    public void AddFixedGroups()
    {
        _groups.Add(new FileGroup((uint)_groups.Count + 1, ".cfg", "SMC config file", 1));
        _groups.Add(new FileGroup((uint)_groups.Count + 1, ".html", "SMC mail template", 1));
    }

    public FileGroup? FindGroup(string fileName)
    {
        string ext = Path.GetExtension(fileName);
        return _groups.FirstOrDefault(g => string.Equals(g.Extension, ext, StringComparison.OrdinalIgnoreCase));
    }

    // The directory starts with a pack name of VerData.dll.
    public bool IsPackPath(string directory)
    {
        if (_getPakName == null)
            return false;
        for (int i = 0; ; ++i)
        {
            byte[] name = new byte[512];
            _getPakName(i, name, name.Length);
            string pak = Ansi.ToLowerAscii(Ansi.GetFixedString(name));
            if (pak.Length == 0)
                return false;
            if (directory.StartsWith(pak, StringComparison.Ordinal))
                return true;
        }
    }

    public void Dispose()
    {
        _groups.Clear();
        _getPakName = null;
        if (_module != 0)
        {
            NativeLibrary.Free(_module);
            _module = 0;
        }
    }
}

// The fields of a _ModuleVersionFile record (550 bytes) the plugin uses.
public static class PatchFile
{
    public static uint Id(byte[] r) => BinaryPrimitives.ReadUInt32LittleEndian(r);
    public static void SetId(byte[] r, uint dw) => BinaryPrimitives.WriteUInt32LittleEndian(r, dw);
    public static void SetVersion(byte[] r, uint dw) => BinaryPrimitives.WriteUInt32LittleEndian(r.AsSpan(4), dw);
    public static string Name(byte[] r) => Ansi.GetFixedString(r.AsSpan(11, 256));
    public static void SetName(byte[] r, string s) => Ansi.SetFixedString(r.AsSpan(11, 256), s);
    public static string Path(byte[] r) => Ansi.GetFixedString(r.AsSpan(267, 256));
    public static void SetPath(byte[] r, string s) => Ansi.SetFixedString(r.AsSpan(267, 256), s);
    public static uint Size(byte[] r) => BinaryPrimitives.ReadUInt32LittleEndian(r.AsSpan(523));
    public static void SetSize(byte[] r, uint dw) => BinaryPrimitives.WriteUInt32LittleEndian(r.AsSpan(523), dw);
    public static byte Group(byte[] r) => r[527];
    public static bool Pack(byte[] r) => r[532] != 0;

    // "%04d/%02d/%02d - %02d:%02d:%02d" of the 6 WORDs at 533.
    public static string Time(byte[] r)
    {
        ushort W(int i) => BinaryPrimitives.ReadUInt16LittleEndian(r.AsSpan(533 + 2 * i));
        return $"{(short)W(0):D4}/{W(1):D2}/{W(2):D2} - {W(3):D2}:{W(4):D2}:{W(5):D2}";
    }

    // The path of the file relative to the patch folder.
    public static string RelativePath(byte[] r)
    {
        string path = Path(r);
        string name = Name(r);
        if (path.Length == 0 || path == ".")
            return name;
        if (path[0] == '\\')
            path = path.Length > 1 && path[1] == '\\' ? path[2..] : path[1..];
        return path.Length != 0 ? path + "\\" + name : name;
    }
}

// ModulePatch (SMPlugins\ModulePatch.dll): makes a new version of a module from the files of
// SrcPath (ServiceManager.cfg block "ModulePatch"), packs them with zlib into
// DestPath\patch_upload_temp and uploads them through the division manager to the download
// servers. 0x7003 asks for the module versions (0xB003), 0x7104 {module, content} prepares a
// patch (0xB104: the versions and files of the module), 0x7100 sends the new version and its
// files (0xB100), the server asks for each file (0x6004 {id, offset}; 0xA004 {result}) and
// reports 0x3101 (progress) and 0x3102 (result).
public sealed class ModulePatch : PluginPage
{
    public const ushort MsgRequestVersions = 0x7003;
    public const ushort MsgRequestPrepare = 0x7104;
    public const ushort MsgUploadManifest = 0x7100;
    public const ushort MsgReceivedVersions = 0xB003;
    public const ushort MsgReceivedPrepare = 0xB104;
    public const ushort MsgReceivedUpload = 0xB100;
    public const ushort MsgProgress = 0x3101;
    public const ushort MsgResult = 0x3102;
    public const ushort MsgRequestFile = 0x6004;
    public const ushort MsgFileResponse = 0xA004;

    private static readonly string[] s_singleContentModules =
        ["Certification", "GlobalManager", "GatewayServer", "DownloadServer", "FarmManager", "AgentServer", "MachineManager", "SMC"];

    private readonly VersionCheck _checker = new();
    private readonly TreeView _modules = new();
    private readonly ListView _files;
    private readonly ListView _groups;
    private readonly TreeView _directories = new();
    private readonly Label[] _values = new Label[5];
    private readonly TextBox _description;
    private readonly Button[] _buttons = new Button[4];
    private readonly string _source;
    private readonly string _destination;
    private readonly List<ModuleVersionRecord> _versions = [];
    private readonly List<byte[]> _originalFiles = [];
    private List<byte[]> _localFiles = [];
    private Dictionary<uint, string> _transfers = [];
    // The records of the running upload (ID = index), for the log of a file request.
    private List<byte[]> _uploadFiles = [];
    private readonly Dictionary<string, TreeNode> _paths = new(StringComparer.Ordinal);
    private readonly Dictionary<byte, TreeNode> _roots = [];
    private byte _moduleId;
    private byte _contentId;
    private bool _pack = true;
    private uint _activeFileSession;

    public override string Name => "ModulePatch";

    public ModulePatch(SmcContext context) : base(context)
    {
        if (!_checker.Load())
        {
            Fatal("cannot load ^4verdata.dll");
            Fatal("cannot initialize version checker");
            throw new InvalidOperationException("cannot initialize version checker");
        }
        _source = Setting.GetValue("ModulePatch", "SrcPath") ?? "D:\\Work\\NetFramework\\Bin\\patchupload_silkroad";
        _destination = Setting.GetValue("ModulePatch", "DestPath") ?? "D:\\Work\\NetFramework\\Bin";
        BackColor = SystemColors.Control;
        Font font = new("Arial", 9f);

        _modules.BorderStyle = BorderStyle.FixedSingle;
        _modules.MouseUp += (_, e) =>
        {
            if (e.Button == MouseButtons.Right)
                OnModuleMenu(e.Location);
        };
        _files = Lists.NewReport(bMultiSelect: true);
        _files.GridLines = false;
        foreach ((string text, int nWidth) in new[] { ("Name", 150), ("Path", 250), ("Size", 100), ("Time", 150), ("Pack", 60) })
            _files.Columns.Add(text, nWidth);
        _groups = Lists.NewReport();
        _groups.GridLines = false;
        _groups.Columns.Add("Group Name", 150);
        _groups.DoubleClick += (_, _) =>
        {
            if (_groups.SelectedItems.Count == 1 && _groups.SelectedItems[0].Tag is uint dwGroup)
                PopulateFiles((int)dwGroup, null);
        };
        _directories.BorderStyle = BorderStyle.FixedSingle;
        _directories.NodeMouseClick += (_, e) =>
        {
            _directories.SelectedNode = e.Node;
            if (e.Node?.Tag is string path)
                PopulateFiles(255, path);
        };
        Controls.AddRange([_modules, _files, _groups, _directories]);

        string[] fields = ["ModuleName", "ContentID", "Latest Version", "Patch Version"];
        Rectangle[] labels = [new(205, 7, 80, 20), new(205, 27, 80, 20), new(400, 7, 100, 20), new(400, 27, 100, 20)];
        Rectangle[] values = [new(290, 5, 100, 20), new(290, 25, 100, 20), new(505, 5, 60, 20), new(505, 25, 60, 20)];
        for (int i = 0; i < fields.Length; ++i)
        {
            Controls.Add(new Label { Text = fields[i], Bounds = labels[i], Font = font });
            _values[i] = new Label { Bounds = values[i], Font = font, BorderStyle = BorderStyle.Fixed3D };
            Controls.Add(_values[i]);
        }
        _values[4] = new Label { Bounds = new Rectangle(568, 5, 100, 20), Font = font, BorderStyle = BorderStyle.Fixed3D };
        Controls.Add(_values[4]);
        _description = new TextBox { Bounds = new Rectangle(568, 25, 100, 20), Font = font };
        Controls.Add(_description);
        string[] actions = ["Read Patch Data", "Clear UnknownGroup", "Analyze Patch Data", "Start Upload"];
        EventHandler[] clicks = [(_, _) => OnReadPatchData(), (_, _) => OnClearUnknown(), (_, _) => OnAnalyze(), (_, _) => OnStartUpload()];
        for (int i = 0; i < actions.Length; ++i)
        {
            _buttons[i] = new Button { Text = actions[i], Bounds = new Rectangle(205 + i * 180, 50, 130, 20), Font = font };
            _buttons[i].Click += clicks[i];
            Controls.Add(_buttons[i]);
        }
        for (int i = 0; i < 3; ++i)
            Controls.Add(new Label { Text = "======>", Bounds = new Rectangle(336 + i * 180, 52, 49, 20), Font = font });
        Resize += (_, _) => LayoutPanes();
        SetButtons(false, false, false, false);
        ResetGroups();
        RefreshModules();
        LayoutPanes();
        Notify($"SrcPath : ^2{_source}");
        Notify($"DestPath : ^2{_destination}");
    }

    private void LayoutPanes()
    {
        Size client = ClientSize;
        _modules.Bounds = new Rectangle(0, 0, 200, client.Height);
        _groups.Bounds = new Rectangle(205, 80, 298, 150);
        _directories.Bounds = new Rectangle(205, 235, 298, Math.Max(0, client.Height - 235));
        _files.Bounds = new Rectangle(505, 80, Math.Max(0, client.Width - 505), Math.Max(0, client.Height - 80));
    }

    private void SetButtons(bool bRead, bool bClear, bool bAnalyze, bool bUpload)
    {
        _buttons[0].Enabled = bRead;
        _buttons[1].Enabled = bClear;
        _buttons[2].Enabled = bAnalyze;
        _buttons[3].Enabled = bUpload;
    }

    private void ResetGroups()
    {
        _groups.Items.Clear();
        AddGroup(255, "All(*.*)");
        AddGroup(0, "Unknown");
    }

    private void AddGroup(uint dwId, string name)
    {
        if (_groups.Items.Cast<ListViewItem>().Any(i => i.Tag is uint dw && dw == dwId))
            return;
        Lists.AddRow(_groups, dwId, name);
    }

    // The modules (without ServiceManager) and 0x7003 for their versions.
    private void RefreshModules()
    {
        _modules.Nodes.Clear();
        _roots.Clear();
        foreach (CertModule module in Arch.Modules)
        {
            if (string.Equals(module.Name, "ServiceManager", StringComparison.OrdinalIgnoreCase))
                continue;
            TreeNode node = _modules.Nodes.Add(module.Name);
            node.Tag = module.Id;
            _roots[module.Id] = node;
        }
        Net.SendMsg(new Msg(MsgRequestVersions));
    }

    private static byte VersionContent(ModuleVersionRecord version) => version.Raw[5];

    private void ReadVersions(MassiveMsg msg)
    {
        if (msg.ReadByte() == 2)
        {
            Fatal("cannot retrieve module version data");
            return;
        }
        while (msg.ReadByte() != 0)
        {
            ModuleVersionRecord version = new();
            msg.Read(version.Raw);
            if (Arch.FindModuleById(version.ModuleId) == null)
            {
                Warning($"invalid module version : ^3{version.ModuleId}, ^4{version.VersionText}");
                continue;
            }
            _versions.Add(version);
            if (_roots.TryGetValue(version.ModuleId, out TreeNode? root))
                root.Nodes.Add($"{version.VersionText} [{version.Version}]").Tag = version.ModuleId;
        }
    }

    private ModuleVersionRecord? LatestVersion(byte byModule, byte byContent) =>
        _versions.Where(v => v.ModuleId == byModule && (byContent == 0 || VersionContent(v) == byContent))
                 .OrderByDescending(v => v.Version).FirstOrDefault();

    // The module menu: "Patch" for the single content modules, "Patch : <module> <content>"
    // per farm content for the others.
    private void OnModuleMenu(Point location)
    {
        TreeNode? node = _modules.GetNodeAt(location);
        _modules.SelectedNode = node;
        if (node == null || node.Parent != null || node.Tag is not byte byModule)
            return;
        CertModule? module = Arch.FindModuleById(byModule);
        if (module == null)
            return;
        bool bSingle = s_singleContentModules.Any(n => string.Equals(n, module.Name, StringComparison.OrdinalIgnoreCase));
        ContextMenuStrip menu = new();
        if (bSingle)
        {
            ModuleVersionRecord? version = LatestVersion(byModule, 0);
            byte byContent = version != null ? VersionContent(version) : (byte)0;
            menu.Items.Add("Patch", null, (_, _) => Prepare(byModule, byContent, false));
        }
        else
        {
            foreach (CertFarmContent link in Arch.FarmContents)
            {
                byte byContent = link.ContentId;
                menu.Items.Add($"Patch : {module.Name} {byContent}", null, (_, _) => Prepare(byModule, byContent, true));
            }
        }
        menu.Show(_modules, location);
    }

    // 0x7104 {module, content}; refused while a download server is offline (state 0 or 8).
    private void Prepare(byte byModule, byte byContent, bool bPack)
    {
        if (byContent == 0)
            return;
        CertModule? download = Arch.FindModuleByName("DownloadServer");
        foreach (ServerBody body in Arch.ServerBodies)
        {
            if (download != null && body.Module == download && (body.State == 0 || body.State == 8))
            {
                Fatal($"cannot prepare patch : ^3{body.Id}:^4{download.Name} is offline");
                return;
            }
        }
        _moduleId = byModule;
        _contentId = byContent;
        _pack = bPack;
        Notify($"start prepare patch : name : ^4{Arch.FindModuleById(byModule)?.Name} ^0content id : ^4{byContent}");
        Msg msg = new(MsgRequestPrepare);
        msg.WriteByte(byModule);
        msg.WriteByte(byContent);
        Net.SendMsg(msg);
        SetButtons(false, false, false, false);
    }

    private static readonly string[] s_prepareErrors = ["", "another user patch in progress", "front server prepare patch fail", "DB error"];

    private void ReadPreparedPatch(MassiveMsg msg)
    {
        if (msg.ReadByte() == 2)
        {
            byte byError = msg.ReadByte();
            if (byError > 0 && byError < s_prepareErrors.Length)
                Fatal($"cannot prepare patch : ^4{s_prepareErrors[byError]}");
            return;
        }
        _versions.RemoveAll(v => v.ModuleId == _moduleId);
        while (msg.ReadByte() != 0)
        {
            ModuleVersionRecord version = new();
            msg.Read(version.Raw);
            _versions.Add(version);
        }
        _originalFiles.Clear();
        while (msg.ReadByte() != 0)
            _originalFiles.Add(msg.ReadBytes(ModuleVersionFile.Size));
        Notify($"prepare patch completed : module version file count: {_originalFiles.Count}");
        _transfers.Clear();
        CertModule? module = Arch.FindModuleById(_moduleId);
        if (module != null)
            _values[0].Text = module.Name;
        _values[1].Text = _contentId.ToString();
        ModuleVersionRecord? latest = LatestVersion(_moduleId, _contentId);
        _values[2].Text = (latest?.Version ?? 0).ToString();
        _values[3].Text = (latest != null ? latest.Version + 1 : 1).ToString();
        _values[4].Text = latest?.VersionText ?? string.Empty;
        _description.Text = string.Empty;
        _localFiles.Clear();
        _files.Items.Clear();
        ClearDirectories();
        ResetGroups();
        SetButtons(true, false, false, false);
    }

    private void ClearDirectories()
    {
        _directories.Nodes.Clear();
        _paths.Clear();
    }

    // The directory node of the path and its parents.
    private void AddPath(string path)
    {
        if (path.Length == 0 || path == "." || _paths.ContainsKey(path))
            return;
        int nSplit = path.LastIndexOf('\\');
        TreeNodeCollection parent = _directories.Nodes;
        TreeNode? parentNode = null;
        if (nSplit > 1)
        {
            string prefix = path[..nSplit];
            AddPath(prefix);
            if (_paths.TryGetValue(prefix, out parentNode))
                parent = parentNode.Nodes;
        }
        string label = nSplit < 0 ? path : path[(nSplit + 1)..];
        if (label.Length == 0)
            label = path;
        TreeNode node = parent.Add(label);
        node.Tag = path;
        _paths[path] = node;
        parentNode?.Expand();
    }

    private void PopulateFiles(int nGroup, string? directory)
    {
        _files.BeginUpdate();
        _files.Items.Clear();
        foreach (byte[] file in _localFiles)
        {
            if ((nGroup == 255 || nGroup == PatchFile.Group(file)) &&
                (directory == null || string.Equals(directory, PatchFile.Path(file), StringComparison.OrdinalIgnoreCase)))
            {
                Lists.AddRow(_files, file, PatchFile.Name(file), PatchFile.Path(file), (int)PatchFile.Size(file),
                             PatchFile.Time(file), PatchFile.Pack(file) ? "TRUE" : "FALSE");
            }
        }
        _files.EndUpdate();
    }

    private void RefreshFiles()
    {
        ClearDirectories();
        foreach (byte[] file in _localFiles)
            AddPath(PatchFile.Path(file));
        PopulateFiles(255, null);
    }

    // Every file under SrcPath (breadth first): path "\" or "\\<dir>", size, group of its
    // extension (id at 527, version at 528), write time (6 WORDs at 533), pack flag (532).
    private void ScanPatchFiles(ref uint nDirectories)
    {
        Queue<string> paths = new();
        paths.Enqueue(string.Empty);
        while (paths.Count != 0)
        {
            string relative = paths.Dequeue();
            string path = relative.Length == 0 ? _source : _source + "\\" + relative;
            IEnumerable<FileSystemInfo> entries;
            try
            {
                entries = new DirectoryInfo(path).EnumerateFileSystemInfos().ToList();
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                continue;
            }
            foreach (FileSystemInfo entry in entries)
            {
                if (entry is DirectoryInfo directory)
                {
                    // A linked directory is read too, as in the original. A path of 256 bytes or more ends
                    // the descent (its files do not fit a record), so a link to a parent ends as well.
                    string child = relative.Length == 0 ? directory.Name : relative + "\\" + directory.Name;
                    if (Ansi.Encoding.GetByteCount(child) < 256)
                    {
                        paths.Enqueue(child);
                        ++nDirectories;
                    }
                    continue;
                }
                if (entry is not FileInfo info)
                    continue;
                if (Ansi.Encoding.GetByteCount(relative) >= 256 || Ansi.Encoding.GetByteCount(info.Name) >= 256 ||
                    relative.Length + 2 >= 256 || info.Length > uint.MaxValue)
                {
                    continue;
                }
                byte[] file = new byte[ModuleVersionFile.Size];
                PatchFile.SetName(file, info.Name);
                PatchFile.SetPath(file, relative.Length == 0 ? "\\" : "\\\\" + relative);
                PatchFile.SetSize(file, (uint)info.Length);
                VersionCheck.FileGroup? group = _checker.FindGroup(info.Name);
                if (group != null)
                {
                    file[527] = (byte)group.Id;
                    BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(528), group.Version);
                    AddGroup(group.Id, group.Description);
                }
                DateTime t = info.LastWriteTimeUtc;
                ushort[] times = [(ushort)t.Year, (ushort)t.Month, (ushort)t.Day, (ushort)t.Hour, (ushort)t.Minute, (ushort)t.Second];
                for (int i = 0; i < times.Length; ++i)
                    BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(533 + 2 * i), times[i]);
                file[532] = (byte)(_pack && relative.Length != 0 && _checker.IsPackPath(PatchFile.Path(file)) ? 1 : 0);
                _localFiles.Add(file);
            }
        }
    }

    private void OnReadPatchData()
    {
        _localFiles.Clear();
        ClearDirectories();
        ResetGroups();
        uint nDirectories = 0;
        ScanPatchFiles(ref nDirectories);
        bool bUnknown = _localFiles.Any(f => PatchFile.Group(f) == 0);
        RefreshFiles();
        SetButtons(true, bUnknown, !bUnknown, false);
        Notify($"all patch data is listed from local disk: directory : ^4{nDirectories}^0, file : ^4{_localFiles.Count}");
    }

    private void OnClearUnknown()
    {
        int nOriginal = _localFiles.Count;
        _localFiles.RemoveAll(f => PatchFile.Group(f) == 0);
        RefreshFiles();
        SetButtons(true, false, true, false);
        Notify($"unknown group files are removed : ^4{nOriginal - _localFiles.Count}");
    }

    // Drops the files whose group changed against the previous version.
    private void OnAnalyze()
    {
        Dictionary<string, byte> previous = new(StringComparer.Ordinal);
        foreach (byte[] file in _originalFiles)
            previous.TryAdd(PatchFile.RelativePath(file), PatchFile.Group(file));
        int nOriginal = _localFiles.Count;
        _localFiles = _localFiles.Where(file =>
        {
            if (previous.TryGetValue(PatchFile.RelativePath(file), out byte byGroup) && byGroup != PatchFile.Group(file))
            {
                Warning($"removed(-1) : ^4{PatchFile.Path(file)}^2{PatchFile.Name(file)}");
                return false;
            }
            return true;
        }).ToList();
        RefreshFiles();
        SetButtons(true, false, false, _localFiles.Count != 0);
        Notify($"^4{nOriginal - _localFiles.Count} ^0files removed, ^4{_localFiles.Count} ^0files ready to upload");
        if (_localFiles.Count == 0)
            Warning("there is no file to upload : ^2patch cancled");
    }

    // A DWORD of the original size and the zlib stream of the file.
    public static bool CompressPatchFile(string source, string target, out uint dwPackedSize)
    {
        dwPackedSize = 0;
        byte[] clear;
        try
        {
            clear = File.ReadAllBytes(source);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // The low WORD of the HRESULT is the Win32 error.
            Fatal($"^2Failed To Open File(len: {Ansi.Encoding.GetByteCount(source)}, GetLastError: {e.HResult & 0xFFFF}): {source}");
            return false;
        }
        using MemoryStream packed = new();
        packed.Write(BitConverter.GetBytes((uint)clear.Length));
        using (ZLibStream zlib = new(packed, CompressionLevel.Optimal, leaveOpen: true))
            zlib.Write(clear);
        try
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(target)!);
            File.WriteAllBytes(target, packed.ToArray());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
        dwPackedSize = (uint)packed.Length;
        return true;
    }

    /// <summary>A file name as the log shows it: the name and the extension in two colours, "name^0.^2ext".</summary>
    public static string LogName(string name)
    {
        string extension = System.IO.Path.GetExtension(name);
        return $"{name[..^extension.Length]}^0.^2{(extension.Length > 1 ? extension[1..] : string.Empty)}";
    }

    // Packs every file into DestPath\patch_upload_temp, then 0x7100 {version + 1 with the
    // description as its text, WORD count, files}.
    private void OnStartUpload()
    {
        ModuleVersionRecord? latest = LatestVersion(_moduleId, _contentId);
        if (latest == null)
        {
            Fatal("cannot process patch : ^2there is no initial version");
            return;
        }
        string description = _description.Text;
        if (description.Length == 0)
        {
            Fatal("cannot process patch : ^2need patch description");
            return;
        }
        if (_localFiles.Count == 0 || _localFiles.Count > ushort.MaxValue)
            return;
        byte[] version = (byte[])latest.Raw.Clone();
        uint dwVersion = latest.Version + 1;
        BinaryPrimitives.WriteUInt32LittleEndian(version.AsSpan(7), dwVersion);
        Ansi.SetFixedString(version.AsSpan(11, 64), description);
        version[75] = 0;
        SetButtons(false, false, false, false);
        List<byte[]> upload = _localFiles.Select(f => (byte[])f.Clone()).ToList();
        Dictionary<uint, string> staged = [];
        string targetRoot = _destination + "\\patch_upload_temp\\";
        for (int i = 0; i < upload.Count; ++i)
        {
            byte[] file = upload[i];
            string relative = PatchFile.RelativePath(file);
            string target = targetRoot + relative;
            string logName = LogName(PatchFile.Name(file));
            Notify($"compress : ^3{PatchFile.Path(file)}\\^4{logName}");
            if (!CompressPatchFile(_source + "\\" + relative, target, out uint dwPacked))
            {
                Fatal($"^2compress failed ^0: ^3{PatchFile.Path(file)}\\^4{logName}");
                // Not in the original: it leaves every button disabled, so the window must be reopened.
                SetButtons(true, false, false, true);
                return;
            }
            PatchFile.SetSize(file, dwPacked);
            file[8] = version[4];
            file[9] = version[5];
            file[10] = version[6];
            PatchFile.SetVersion(file, dwVersion);
            PatchFile.SetId(file, (uint)i);
            file[549] = 1;
            string path = PatchFile.Path(file);
            PatchFile.SetPath(file, path.Length > 2 ? path[2..] : ".");
            staged[(uint)i] = target;
        }
        _transfers = staged;
        _uploadFiles = upload;
        MassiveMsg msg = new(MassiveMode.Write) { Opcode = MsgUploadManifest };
        msg.Write(version);
        msg.WriteUInt16((ushort)upload.Count);
        foreach (byte[] file in upload)
            msg.Write(file);
        Net.SendMassive(msg);
    }

    private void ReceiveProgress(Msg msg)
    {
        byte byFlags = msg.ReadByte();
        if ((byFlags & 1) != 0)
        {
            byte byStage = msg.ReadByte();
            if (byStage == 1)
                Notify("^4start relay patch data to DownloadServer");
            else if (byStage == 2)
                Notify($"relay patch data status : ^3{msg.ReadUInt16()} - ^4{msg.ReadUInt16()}");
        }
        if ((byFlags & 2) != 0)
        {
            byte byStage = msg.ReadByte();
            if (byStage == 1)
                Notify("^4start recording patch data to db");
            else if (byStage == 2)
                Notify($"recording patch data status : ^4{msg.ReadByte()}^0%%");
        }
    }

    private static readonly string[] s_resultErrors =
        ["", "relay server offline", "fail to tranfer patch data to relay server", "service operating", "recording db failed"];

    private void ReceiveResult(Msg msg)
    {
        if (msg.ReadByte() == 1)
        {
            Notify("patch upload is successfully completed");
            _versions.Clear();
            _transfers.Clear();
            RefreshModules();
            return;
        }
        byte byReason = msg.ReadByte();
        if (byReason > 0 && byReason < s_resultErrors.Length)
            Fatal($"^2patch failed ^0: ^4{s_resultErrors[byReason]}");
    }

    // 0x6004 {DWORD id, DWORD offset}: the packed file of the id, or 0xA004 {0}.
    private void SendRequestedFile(Msg msg)
    {
        if (msg.UnreadSize < 8)
        {
            msg.SkipRemaining();
            return;
        }
        uint dwId = msg.ReadUInt32();
        uint dwOffset = msg.ReadUInt32();
        if (_transfers.TryGetValue(dwId, out string? path) && _activeFileSession == 0 && msg.SessionId == Net.SessionId)
        {
            byte[]? record = dwId < (uint)_uploadFiles.Count ? _uploadFiles[(int)dwId] : null;
            Notify(record == null
                ? "start transfer file : ^4\\^2"
                : $"start transfer file : ^4{PatchFile.Path(record)}\\^2{PatchFile.Name(record)}");
            if (Net.Engine?.SendFile(msg.SessionId, path, dwOffset) == true)
            {
                _activeFileSession = msg.SessionId;
                return;
            }
        }
        Fatal($"server requested to transfer abnormal file : {dwId}");
        Msg reply = new(MsgFileResponse);
        reply.WriteByte(0);
        Net.SendMsg(reply);
    }

    public override bool OnMsg(Msg? msg, MassiveMsg? massive)
    {
        if (massive != null)
        {
            switch (massive.Opcode)
            {
                case MsgReceivedVersions:
                    ReadVersions(massive);
                    return true;
                case MsgReceivedPrepare:
                    ReadPreparedPatch(massive);
                    return true;
                default:
                    return false;
            }
        }
        if (msg == null)
            return true;
        switch (msg.Opcode)
        {
            case MsgReceivedUpload:
                if (msg.ReadByte() == 1)
                    Notify("^4start upload patch data");
                return true;
            case MsgProgress:
                ReceiveProgress(msg);
                return true;
            case MsgResult:
                ReceiveResult(msg);
                return true;
            case MsgRequestFile:
                SendRequestedFile(msg);
                return true;
            case SessionEvent.FileProgress:
            case SessionEvent.FileDone:
            case SessionEvent.FileFailed:
            {
                if (msg.UnreadSize < 8)
                {
                    msg.SkipRemaining();
                    return true;
                }
                uint dwTransfer = msg.ReadUInt32();
                uint dwContext = msg.ReadUInt32();
                if (msg.Opcode == SessionEvent.FileDone)
                    Net.Engine?.CloseSessionTransferFile(0, dwContext);
                if (_activeFileSession == 0 || dwTransfer != _activeFileSession || dwTransfer != msg.SessionId)
                    return true;
                if (msg.Opcode == SessionEvent.FileDone && dwContext != 0)
                {
                    _activeFileSession = 0;
                    Msg reply = new(MsgFileResponse);
                    reply.WriteByte(1);
                    Net.SendMsg(reply);
                }
                else if (msg.Opcode == SessionEvent.FileFailed)
                {
                    _activeFileSession = 0;
                    _transfers.Clear();
                }
                return true;
            }
            default:
                return false;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _checker.Dispose();
        base.Dispose(disposing);
    }
}
