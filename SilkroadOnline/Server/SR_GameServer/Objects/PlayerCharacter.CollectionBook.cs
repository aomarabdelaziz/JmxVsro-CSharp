using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Objects;

// The results of the collection book jobs (CGObjPC::OnAsyncQueryResult, type 31, GObjPC.cpp:1617 /
// 6437).
public sealed partial class PlayerCharacter
{
    /// <summary>
    /// CGObjPC::OnAsyncQueryResult for AQ_CollectionBook: success raises event 61 with the item
    /// name (OnCollectionBookSaved); failure logs "AQ_CollectionBook Failed!!" and "AQ Failed! Log
    /// out!! [AQType: 31]" and disconnects the player (4).
    /// </summary>
    internal void OnCollectionBookJobResult(Game game, CollectionBookJob job, bool bSucceeded)
    {
        if (bSucceeded)
        {
            RaiseEvent2(61, 0, job.ItemName);
            return;
        }
        Diagnostics.Log(LogFlags.FatalToFile, "AQ_CollectionBook Failed!!");
        Diagnostics.Log(LogFlags.Warning, $"AQ Failed! Log out!! [AQType: {CollectionBookJob.QueryType}]");
        game.DisconnectPlayer(this, 4);
    }
}
