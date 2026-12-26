using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Commands;

/// <summary>The quotation request of the trade goods (CGObjPC::OnItemQuotationReq, GObjPC_MsgHandler.cpp:6487).</summary>
public static class QuotationCommands
{
    /// <summary>The request {NPC ID}.</summary>
    public const ushort QuotationReq = 0x74D4;

    /// <summary>Registers the handler of this file in the player's table.</summary>
    public static void Register(PlayerCommandTable table) => table.RegisterPlayer(QuotationReq, OnItemQuotationRequest);

    /// <summary>
    /// CGObjPC::OnItemQuotationReq (0x51A8C0; 0x74D4 {NPC ID}): an AQ_ItemQuotation of the NPC for the
    /// player, posted to the first overlap task (GameDBJob_Post (job, 0)); the answer comes from the
    /// job. A job that is not posted is logged.
    /// </summary>
    /// <remarks>
    /// The original posts the job even after a failed Init gave it back to its pool; Init never
    /// fails, and the port posts it only when it succeeded.
    /// </remarks>
    public static void OnItemQuotationRequest(Game game, PlayerCharacter player, Msg msg)
    {
        uint dwNpcID = msg.ReadUInt32();
        ItemQuotationJob job = new(game);
        if (!job.Init(dwNpcID, player.JID))
        {
            Diagnostics.Log(LogFlags.Notify, "Failed to initialize ItemQuotation Data");
            job.ReturnToPool();
            return;
        }
        if (!game.PostQuotationJob(job))
            Diagnostics.Log(LogFlags.Notify, "Failed to initialize ItemQuotation Data");
    }
}
