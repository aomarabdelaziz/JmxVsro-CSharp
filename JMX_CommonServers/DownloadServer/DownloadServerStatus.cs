using OpenVSRO.BSNet;
using OpenVSRO.ServerFramework;

namespace OpenVSRO.DownloadServer;

/// <summary>
/// A read-only snapshot of the DownloadServer for the module window. The window only reads
/// these values; it never touches the engine or the framework directly.
/// </summary>
public sealed record DownloadServerStatus(
    uint? UserLimit,
    int ClientCount,
    uint SessionCount,
    PatchRelayInfo? LastRelay,
    int FetchWaiting,
    int FetchPending,
    string DownloadFolder,
    uint OpenFiles,
    uint ReceivingFiles,
    ulong FileCacheUsed,
    ulong FileCacheLimit,
    IReadOnlyList<ModuleVersionFile> PatchFiles)
{
    internal static DownloadServerStatus Capture(DownloadServerApp app)
    {
        NetEngineStatistics engine = NetEngine.Current?.GetStatistics() ?? default;
        DownloadServerMainProcess? main = app.MainProcess;
        string folder = FileTransMgr.TransferDir.Length > 0 ? FileTransMgr.TransferDir : app.FileTransDir;

        return new DownloadServerStatus(
            UserLimit: app.Options.UserLimit,
            ClientCount: main?.Clients.Count ?? 0,
            SessionCount: engine.SessionUsed,
            LastRelay: main?.LastRelay,
            FetchWaiting: FileTransMgr.RecvQueue.Count,
            FetchPending: FileTransMgr.PendingList.Count,
            DownloadFolder: folder,
            OpenFiles: engine.OpenFiles,
            ReceivingFiles: engine.FileUsers,
            FileCacheUsed: engine.FileCacheUsed,
            FileCacheLimit: engine.FileCacheLimit,
            // The list is replaced, never changed, when new patch data arrives.
            PatchFiles: (IReadOnlyList<ModuleVersionFile>?)ModuleVersion.Files ?? Array.Empty<ModuleVersionFile>());
    }
}
