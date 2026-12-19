using OpenVSRO.ShardManager.Protocol;

namespace OpenVSRO.ShardManager.Maintenance;

/// <summary>
/// The deleted characters and their permanent deletion (CShardMaintainer, ShardMaintainer.cpp;
/// task 0x0100000C, g_pShardMaintainer). The main process pushes 0x380E {WORD type, ...} into its
/// queue (type 4: a deleted character, the _DeletedChar record in <see cref="Msg.Attachment"/>;
/// type 2: a restore {JID, CharID, DWORD}); it answers the main process with 0x380E (types 1, 3).
/// Placeholder of wave 2: the message loop of <see cref="ServerProcessBase"/> with an empty
/// 0x380E handler.
/// </summary>
public sealed class ShardMaintainer(ShardServices services) : ServerProcessBase
{
    /// <summary>The time a deleted character is kept (7 days).</summary>
    public static readonly TimeSpan KeepTime = TimeSpan.FromDays(7);

    /// <summary>The services of the shard.</summary>
    public ShardServices Services => services;

    protected override string RuntimeClassName => "CShardMaintainer";

    protected override void InitMsgHandlers()
    {
        base.InitMsgHandlers();
        HandlePacket(ShardOpcodes.DeletedChar, OnDeletedCharRequest);
    }

    /// <summary>CShardMaintainer 0x380E handler: a deletion (type 4) or a restore (type 2) of the main process.</summary>
    private void OnDeletedCharRequest(Msg msg)
    {
        // TODO(wave 3: ShardMaintainer.cpp::CShardMaintainer::OnMsg_380E)
        msg.SkipRemaining();
    }

    /// <summary>CShardMaintainer::LoadDeletedChars (OnLocalDataInitialized).</summary>
    public void LoadDeletedChars()
    {
        // TODO(wave 3: ShardMaintainer.cpp::CShardMaintainer::LoadDeletedChars)
    }

    /// <summary>
    /// CShardMaintainer::GetRemainUntilPermanentDelete (0x430b00): the time left until 7 days
    /// after the deletion, 0 once that is past.
    /// </summary>
    public static TimeSpan GetRemainUntilPermanentDelete(DateTime now, DateTime deleted)
    {
        DateTime due = deleted + KeepTime;
        return now > due ? TimeSpan.Zero : due - now;
    }
}
