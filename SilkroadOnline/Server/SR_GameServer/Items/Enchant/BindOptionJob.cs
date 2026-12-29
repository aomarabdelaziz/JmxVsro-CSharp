using System.Globalization;
using JmxVsro.BSLib.DB;
using JmxVsro.GameServer.Login;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Records;

namespace JmxVsro.GameServer.Items.Enchant;

/// <summary>
/// AQ_BindOptionWithItem (AQ type 29, AsyncQuery_BindOptionWithItem.cpp): one binding option of
/// an item through _Bind_Option_Manager. Kind 0 adds an option (a new socket, the upper
/// reinforcement) and takes over the slot the procedure returns; kind 1 changes one (a socket
/// stone inserted or erased).
/// </summary>
/// <remarks>
/// Only the single-option work (DoWork_THIS, kinds 0 .. 2) is ported: every job of the server
/// (Enchant_Reinforce, Enchant_SocketMaker) is of kind 0 or 1, and nothing posts the list work of
/// BIND_OPTION_KIND_ALL (DoWork_All). The job's OnPost (the player's async-query
/// flag) runs before the post (<see cref="EnchantServices.PostBindOption"/>) and is undone when
/// the post fails, as for the storage jobs.
/// </remarks>
public sealed class BindOptionJob : OverlapJobLocal
{
    /// <summary>AQ_TYPE_BIND_OPTION_WITH_ITEM.</summary>
    public const int QueryType = 29;
    /// <summary>BIND_OPTION_KIND_0: a new option (the slot comes back from the procedure).</summary>
    public const int KindAdd = 0;
    /// <summary>BIND_OPTION_KIND_1: a changed option.</summary>
    public const int KindUpdate = 1;
    /// <summary>BIND_OPTION_KIND_2.</summary>
    public const int Kind2 = 2;

    private readonly IShardQueries _db;
    private readonly Game _game;
    private readonly Action? _countQuery;
    private InstanceBindingOptionWithItem? _option;

    private BindOptionJob(IShardQueries db, Game game, Action? countQuery)
    {
        _db = db;
        _game = game;
        _countQuery = countQuery;
    }

    /// <summary>m_dwOwnerID: the game ID of the player (its +08).</summary>
    public uint OwnerID { get; private set; }
    /// <summary>m_dwJID: the JID of the player.</summary>
    public uint JID { get; private set; }
    /// <summary>m_nKind.</summary>
    public int Kind { get; private set; }
    /// <summary>The statement (m_listQuery, one entry).</summary>
    public string Query { get; private set; } = string.Empty;
    /// <summary>The option (m_listOption, one entry).</summary>
    public InstanceBindingOptionWithItem? Option => _option;

    /// <summary>
    /// AQ_BindOptionWithItem::Alloc + Init: the call
    /// <c>{?=CALL _Bind_Option_Manager (kind, item, type, ?, id, level, value, param1, param2)}</c>
    /// of the option, for the player.
    /// </summary>
    public static BindOptionJob Create(ProcessTask? owner, IShardQueries db, Game game, Action? countQuery,
                                       PlayerCharacter player, int nKind, InstanceBindingOptionWithItem option)
    {
        BindOptionJob job = new(db, game, countQuery)
        {
            OwnerID = player.GameID,
            JID = player.JID,
            Kind = nKind,
            _option = option,
        };
        job.Query = string.Create(CultureInfo.InvariantCulture,
            $"{{?=CALL _Bind_Option_Manager ({nKind}, {option.nItemDBID}, {option.bOptType}, ?, {option.nOptID}, {option.nOptLvl}, {option.nOptValue}, {option.nParam1}, {option.nParam2})}}");
        job.AcquireId();
        job.Init(owner);
        return job;
    }

    /// <inheritdoc/>
    public override bool Prepare() => true;

    /// <summary>AQ_BindOptionWithItem::Execute: DoWork_THIS for the kinds 0 .. 2; any other kind asserts (false).</summary>
    public override bool Execute()
    {
        if (Kind >= 0 && Kind <= Kind2)
            return DoWorkThis();
        Diagnostics.AssertFail("AQ_BindOptionWithItem::Execute: kind " + Kind);
        return false;
    }

    /// <summary>
    /// AQ_BindOptionWithItem::DoWorkThis: the statement with the return value (int output) and the
    /// option's slot (tinyint in / out); an ODBC error or a negative return value is logged and
    /// fails the job; kind 0 takes the slot back.
    /// </summary>
    private bool DoWorkThis()
    {
        _countQuery?.Invoke();
        InstanceBindingOptionWithItem option = _option!;
        DBParam[] parameters =
        [
            new() { Type = DBParamType.Integer, IOType = DBParamIO.Output },
            new() { Type = DBParamType.TinyInt, IOType = DBParamIO.InputOutput, Value = option.nSlot },
        ];
        int nResult = _db.ExecuteWithParams(Query, parameters);
        if ((nResult & ~1) != 0)
        {
            Diagnostics.Log(LogFlags.Fatal, $"DB Query Error({nResult}): {Query}");
            return false;
        }
        int nValue = Convert.ToInt32(parameters[0].Value, CultureInfo.InvariantCulture);
        if (nValue < 0)
        {
            Diagnostics.Log(LogFlags.Warning,
                $"## Stored procedure Error({nValue}): {Query} ## D:\\WORK2005\\Source\\SilkroadOnline\\Server\\SR_GameServer\\AsyncQuery_BindOptionWithItem.cpp AQ_BindOptionWithItem::DoWork_THIS 156");
            return false;
        }
        if (Kind == KindAdd)
            option.nSlot = Convert.ToByte(parameters[1].Value, CultureInfo.InvariantCulture);
        return true;
    }

    /// <summary>
    /// AQ_BindOptionWithItem::OnComplete: CGObjPC::OnAsyncQueryResult of the owner: type 29 is
    /// QUERY_DONE, so OnUnpost clears the async-query flag of the player of the JID.
    /// </summary>
    public override bool OnComplete()
    {
        if (_game.FindObject(OwnerID) is PlayerCharacter)
            OnUnpost();
        return true;
    }

    /// <summary>
    /// AQ_BindOptionWithItem::OnFail: CGObjPC::OnQueryFailed of the owner: "AQ Failed! Log out!!"
    /// and the player is disconnected (the flag stays set).
    /// </summary>
    public override bool OnFail()
    {
        if (_game.FindObject(OwnerID) is PlayerCharacter owner)
        {
            Diagnostics.Log(LogFlags.Warning, $"AQ Failed! Log out!! [AQType: {QueryType}]");
            _game.DisconnectPlayer(owner, 4);
        }
        return true;
    }

    /// <summary>AQ_BindOptionWithItem::OnPost: the async-query flag of the player of the JID (asserted without a JID).</summary>
    internal void OnPost()
    {
        if (JID == 0)
            Diagnostics.AssertFail("AQ_BindOptionWithItem::OnPost: no JID");
        _game.FindPlayerByJID(JID)?.SetAsyncQueryPending(1);
    }

    /// <summary>AQ_BindOptionWithItem::OnUnpost: the flag back to 0 for the player of the JID.</summary>
    internal void OnUnpost()
    {
        if (_game.FindPlayerByJID(JID) is { } player && player.JID == JID)
            player.SetAsyncQueryPending(0);
    }

    /// <summary>AQ_BindOptionWithItem::ReleaseId: the owner, the JID, the option and the statement are cleared.</summary>
    public override void ReturnToPool()
    {
        base.ReturnToPool();
        OwnerID = 0;
        JID = 0;
        _option = null;
        Query = string.Empty;
    }
}
