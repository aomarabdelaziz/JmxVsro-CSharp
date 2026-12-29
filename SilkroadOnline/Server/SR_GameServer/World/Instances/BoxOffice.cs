using System.Globalization;
using System.Numerics;
using JmxVsro.BSLib.DB;
using JmxVsro.GameServer.Net;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Social.Guilds;
using JmxVsro.GameServer.Social.Parties;
using JmxVsro.GameServer.Trade;
using JmxVsro.GameServer.Util;
using JmxVsro.NavMesh;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;
using JmxVsro.ServerCommon.Shard;

namespace JmxVsro.GameServer.World.Instances;

/// <summary>
/// CWicket (BoxOffice.cpp): the entrance of one open layer (its world key): the create parameters
/// the shard manager sent, the dungeon key (the layer's instance) and the JIDs let in. On its
/// creation it collects the members of its kind (m_Param.m_b4) and lets them in by its entry
/// state (m_Param.m_b12).
/// </summary>
/// <remarks>
/// Kind 3 only looks the guild up (nothing more to port).
/// </remarks>
public sealed class Wicket
{
    private readonly List<uint> _jids = [];

    /// <summary>+04 m_Key: the world (low WORD) and the layer (high WORD).</summary>
    public uint Key { get; private set; }
    /// <summary>The world of the key.</summary>
    public ushort WorldID => unchecked((ushort)Key);
    /// <summary>The layer of the key.</summary>
    public ushort LayerID => (ushort)(Key >> 16);
    /// <summary>+0C m_dw0C: the dungeon key (the layer's instance).</summary>
    public uint DungeonKey { get; private set; }
    /// <summary>+10 m_Param: the create parameters (a copy).</summary>
    public GameWorldCreateParam Param { get; } = new();
    /// <summary>+30 m_listJID: the players let in.</summary>
    public IReadOnlyList<uint> JIDs => _jids;

    /// <summary>CWicket::vf02 (Init): the key, the dungeon key, the parameters; then the members are collected and let in.</summary>
    public void Init(Game game, uint dwKey, uint dwDungeonKey, GameWorldCreateParam param)
    {
        Key = dwKey;
        DungeonKey = dwDungeonKey;
        param.CopyTo(Param);
        CollectMembers(game);
        EnterMembers(game);
    }

    /// <summary>
    /// CWicket::vf10 (CollectMembers): the JIDs of the kind: 1 none (m_dw0 and a layer other than 1
    /// assert), 2 the player m_dw0, 3 none (the guild m_dw8 is looked up only), 4 the members of the
    /// party m_dw8, 5 / 7 none, 6 the JIDs of the parameter list, 8 none (the siege fortress
    /// manager's OnDungeonCreated with the fortress m_dw8 and the key), 9 none (the item gate structure is spawned, <see cref="SpawnItemStruct"/>;
    /// 0 when it fails). The count is returned.
    /// </summary>
    public int CollectMembers(Game game)
    {
        switch (Param.B4)
        {
            case 1:
                if (Param.Dw0 != 0)
                    Diagnostics.AssertFail("CWicket::CollectMembers: kind 1 with a player");
                if (LayerID != 1)
                    Diagnostics.AssertFail("CWicket::CollectMembers: kind 1 in layer " + LayerID);
                break;
            case 2:
                _jids.Add(Param.Dw0);
                break;
            case 3:
                break;
            case 4:
                if (game.Parties.FindParty(Param.Dw8) is { } party)
                {
                    foreach (PartyMember member in party.Members)
                        _jids.Add(member.Info.ID);
                }
                break;
            case 5:
            case 7:
                break;
            case 6:
                _jids.AddRange(Param.Params);
                break;
            case 8:
                game.Siege.OnDungeonCreated(Param.Dw8, Key);
                break;
            case 9:
                return SpawnItemStruct(game) ? _jids.Count : 0;
            default:
                Diagnostics.AssertFail("CWicket::CollectMembers: kind " + Param.B4);
                break;
        }
        return _jids.Count;
    }

    /// <summary>
    /// CWicket::SpawnItemStruct (CWicket::vf10 case 9, inline in the binary): the reference item
    /// (m_Param.m_dw8, TypeID 3-3-12-7) names the structure (Params[7].Desc) and gives its two
    /// bytes (Params[5] the condition kind of the gate, Params[6] the structure's first value). The
    /// gate is 50 units in front of the player m_dw0 (the player's place when the navigation move
    /// is not clean); its one point (kind 2) is a random start position of the wicket's world. The
    /// structure joins the objects of the layer.
    /// </summary>
    private bool SpawnItemStruct(Game game)
    {
        if (game.FindPlayerByJID(Param.Dw0) is not { } pc)
            return false;
        RefObjCommon? item = game.RefData.FindRefObj(unchecked((int)Param.Dw8));
        GameWorld? world = game.Worlds.FindWorld(WorldID);
        if (item is not RefObjItem refItem || world == null || world.GetLayer(LayerID) == null ||
            !RefTypeID.Is(refItem.TypeID, 0, 3, 3, 12, 7))
        {
            Diagnostics.AssertFail("CWicket::SpawnItemStruct");
            return false;
        }
        byte byCondKind = unchecked((byte)refItem.Params[5].Param);
        byte byValue = unchecked((byte)refItem.Params[6].Param);
        var gate = new GameGate();
        GamePoint point = default;
        point.InitTarget();
        gate.Info.Condition.Kind = byCondKind;
        if (!gate.Info.Condition.SetValueFrom(pc))
        {
            Diagnostics.AssertFail("CWicket::SpawnItemStruct: SetValueFrom");
            return false;
        }
        gate.WorldKey = GameWorldManager.MakeKey(pc.WorldID, pc.LayerID);
        NavPlace place = pc.Place;
        NavPlace target = place;
        Vector3 vDir = pc.Direction;
        target.Position = new Vector3(vDir.X * 50.0f + target.Position.X, target.Position.Y + vDir.Y * 50.0f,
                                      target.Position.Z + 50.0f * vDir.Z);
        if (game.Map.Navigation.ResolveMove(0, 1, ref place, ref target) != 0)
            target = place;
        gate.RegionID = target.Region.Value;
        gate.Position = target.Position;

        IReadOnlyList<RefInstanceWorldStartPos> starts = world.StartPositions;
        if (starts.Count == 0)
        {
            Diagnostics.AssertFail("CWicket::SpawnItemStruct: no start position");
            return false;
        }
        int nIndex = Random.Shared.Next(starts.Count);
        RefInstanceWorldStartPos start = starts[nIndex];
        point.WorldKey = Key;
        point.RegionID = unchecked((ushort)start.RegionID);
        point.Position = new Vector3(start.PosX, start.PosY, start.PosZ);
        point.Kind = GamePoint.KindPlace;
        gate.Info.Points.Add(point);
        StructObject? structure = game.SpawnGateStruct(refItem.Params[7].Desc, gate, byValue, unchecked((uint)refItem.ID), pc);
        if (structure == null)
        {
            Diagnostics.AssertFail("CWicket::SpawnItemStruct: SpawnGateStruct");
            return false;
        }
        (world as DataDrivenGameWorld)?.AddLayerObject(LayerID, structure);
        return true;
    }

    /// <summary>
    /// CWicket::vf11 (EnterMembers): state 1 / 4 lets every collected player in (activated in state
    /// 1); state 2 / 3 lets the player m_dw0 in (activated) and asks the others (wait response
    /// type 7 with the parameters, the subject the key); state 5 nothing; another asserts.
    /// </summary>
    public void EnterMembers(Game game)
    {
        switch (Param.B12)
        {
            case 1:
            case 4:
            {
                GameWorld? world = game.Worlds.FindWorld(WorldID);
                if (world == null)
                    Diagnostics.AssertFail("CWicket::EnterMembers: world");
                if (world?.GetLayer(LayerID) == null)
                    Diagnostics.AssertFail("CWicket::EnterMembers: layer");
                bool bActivated = Param.B12 == 1;
                foreach (uint dwJID in _jids.ToArray())
                {
                    if (game.FindPlayerByJID(dwJID) is { } pc)
                        EnterInstance(game, pc, bActivated);
                }
                return;
            }
            case 2:
            case 3:
            {
                if (game.FindPlayerByJID(Param.Dw0) is not { } target)
                    return;
                EnterInstance(game, target, true);
                foreach (uint dwJID in _jids.ToArray())
                {
                    if (game.FindPlayerByJID(dwJID) is { } pc && pc != target)
                        WaitResponse.Post(game, GameWorldWaitQuery.QueryType, 0, pc, target.GameID, Key);
                }
                return;
            }
            case 5:
                return;
            default:
                Diagnostics.AssertFail("CWicket::EnterMembers: state " + Param.B12);
                return;
        }
    }

    /// <summary>
    /// CWicket::vf09 (EnterInstance): a random start position of the world (abs(rand()) % count; none
    /// is logged "There are no start position (WorldID : %d)" and asserted) makes the record of the
    /// player (CharID, dungeon key, world, layer, his entry count or 1, now, the start place, the
    /// activation, the layer's open time) for the database (AQ_GameWorld kind 0); his own record
    /// clears its dirty bits. True when the job is posted.
    /// </summary>
    public bool EnterInstance(Game game, PlayerCharacter pc, bool bActivated)
    {
        GameWorld? world = game.Worlds.FindWorld(WorldID);
        if (world?.GetLayer(LayerID) is not { } layer)
        {
            Diagnostics.AssertFail("CWicket::EnterInstance: layer");
            return false;
        }
        int nCount = world.StartPositions.Count;
        if (nCount == 0)
        {
            Diagnostics.AssertFail("CWicket::EnterInstance: start position");
            Diagnostics.Log(LogFlags.Fatal, $"There are no start position (WorldID : {WorldID})");
            return false;
        }
        RefInstanceWorldStartPos start = world.StartPositions[Ai.Tactics.AiRandom.Abs() % nCount];
        CharInstanceGameWorldData record = new()
        {
            CharID = unchecked((int)pc.CharID),
            DungeonKeyID = unchecked((int)DungeonKey),
            WorldID = WorldID,
            LayerID = LayerID,
        };
        CharInstanceGameWorldData? data = pc.FindInstanceData(WorldID);
        record.EnterCount = data?.EnterCount ?? 1;
        DateTime now = game.LocalNow();
        record.LastEnterTime = new DBTimestamp((short)now.Year, (ushort)now.Month, (ushort)now.Day, (ushort)now.Hour, (ushort)now.Minute, (ushort)now.Second, 0);
        record.RegionID = start.RegionID;
        record.PosX = start.PosX;
        record.PosY = start.PosY;
        record.PosZ = start.PosZ;
        record.IsActivated = bActivated ? (byte)1 : (byte)0;
        record.OpenedTime = GuildRecords.PackedToTimestamp(layer.OpenTime);
        data?.ClearAllDirty();
        GameWorldQueryJob job = new(game);
        if (!job.Init(GameWorldQueryJob.KindUpdate, pc, record))
            return false;
        return game.PostTimedJob(job);
    }

    /// <summary>
    /// CWicket::vf07 (InsertInstanceWorld): outside a returnable world's layer 1 the dungeon key
    /// must be the wicket's (else logged "Trying to insert instance world with invalid key id!!
    /// CharID[%d]") and the player one of its JIDs; then the record is marked the last world
    /// (AQ_GameWorld kind 1). True when the job is posted; false without a key.
    /// </summary>
    public bool InsertInstanceWorld(Game game, PlayerCharacter pc, uint dwKeyID)
    {
        if (dwKeyID == 0)
            return false;
        if (!game.Worlds.CanReturnTo(WorldID) || LayerID != 1)
        {
            if (DungeonKey != dwKeyID)
            {
                Diagnostics.Log(LogFlags.Fatal, $"Trying to insert instance world with invalid key id!! CharID[{pc.CharID}]");
                return false;
            }
            if (!_jids.Contains(pc.JID))
                return false;
        }
        CharInstanceGameWorldData record = new()
        {
            CharID = unchecked((int)pc.CharID),
            WorldID = WorldID,
            LayerID = LayerID,
        };
        GameWorldQueryJob job = new(game);
        if (!job.Init(GameWorldQueryJob.KindMarkLast, pc, record))
            return false;
        return game.PostTimedJob(job);
    }

    /// <summary>
    /// CWicket::vf08 (DeleteInstanceWorld): outside a returnable world's layer 1, with m_b13 1, the
    /// player's record of the world goes and "delete _CharInstanceWorldData where CharID = %d and
    /// WorldID = %d" is posted (AQ_BrutalQuery).
    /// </summary>
    public void DeleteInstanceWorld(Game game, PlayerCharacter pc)
    {
        if (game.Worlds.CanReturnTo(WorldID) && LayerID == 1)
            return;
        if (Param.B13 != 1)
            return;
        if (!pc.RemoveInstanceData(WorldID))
            return;
        game.PostTimedJobBrutalQuery(string.Create(CultureInfo.InvariantCulture,
            $"delete _CharInstanceWorldData where CharID = {pc.CharID} and WorldID = {WorldID}"));
    }

    /// <summary>
    /// CWicket::vf04 (OnTicketCreated): the database wrote the record; an activated one moves the
    /// player to its place in the wicket's layer (MoveTo mode 2). A missing player is logged "Dump
    /// in CWicket::OnTicketCreated WorldID = %d , LayerID = %d, Line %d" (297 in state 4, 316
    /// otherwise) and asserted.
    /// </summary>
    public void OnTicketCreated(Game game, uint dwJID, CharInstanceGameWorldData ticket)
    {
        if (Param.B12 == 4 && game.FindPlayerByJID(dwJID) == null)
        {
            Diagnostics.Log(LogFlags.FatalToFile, $"Dump in CWicket::OnTicketCreated WorldID = {ticket.WorldID} , LayerID = {ticket.LayerID}, Line {297}");
            Diagnostics.AssertFail("CWicket::OnTicketCreated: player");
            return;
        }
        if (ticket.IsActivated != 1)
            return;
        if (game.FindPlayerByJID(dwJID) is not { } pc)
        {
            Diagnostics.Log(LogFlags.FatalToFile, $"Dump in CWicket::OnTicketCreated WorldID = {ticket.WorldID} , LayerID = {ticket.LayerID}, Line {316}");
            Diagnostics.AssertFail("CWicket::OnTicketCreated: player");
            return;
        }
        game.MovePlayer(pc, WorldID, LayerID, unchecked((ushort)ticket.RegionID), new Vector3(ticket.PosX, ticket.PosY, ticket.PosZ), 2);
    }

    /// <summary>
    /// CWicket::vf05 (MoveToInstance): the player goes to the saved place in a returnable world's
    /// layer 1, else to the place of his record of the world (none asserts); MoveTo mode 2.
    /// </summary>
    public bool MoveToInstance(Game game, uint dwJID)
    {
        if (game.FindPlayerByJID(dwJID) is not { } pc)
            return false;
        ushort wRegion;
        Vector3 pos;
        if (game.Worlds.CanReturnTo(WorldID) && LayerID == 1)
        {
            pc.GetSavedPlace(out wRegion, out pos, out _);
        }
        else
        {
            if (pc.FindInstanceData(WorldID) is not { } data)
            {
                Diagnostics.AssertFail("CWicket::MoveToInstance: no record");
                return false;
            }
            wRegion = unchecked((ushort)data.RegionID);
            pos = new Vector3(data.PosX, data.PosY, data.PosZ);
        }
        return game.MovePlayer(pc, WorldID, LayerID, wRegion, pos, 2);
    }

    /// <summary>
    /// CWicket::vf06 (OnAnswer): the answer of an asked player (states 2 / 3): a refusal ends it in
    /// state 3; in state 2 the player goes in either way, activated with a yes. A player that is
    /// gone asserts; one not alive is left out. Event 24 of kind 1 {object, key} goes to his event
    /// handlers first (unless blocked); an answer of 3 keeps him out.
    /// </summary>
    public void OnAnswer(Game game, uint dwObjID, byte byAnswer)
    {
        if (Param.B12 is not 3 and not 2)
            Diagnostics.AssertFail("CWicket::OnAnswer: state " + Param.B12);
        if (byAnswer != 1)
        {
            if (Param.B12 != 2)
                return;
            if (byAnswer != 0)
                Diagnostics.AssertFail("CWicket::OnAnswer: answer " + byAnswer);
        }
        if (game.FindObject(dwObjID) is not CharacterObject obj)
        {
            Diagnostics.AssertFail("CWicket::OnAnswer: object");
            return;
        }
        if (obj.LifeState != 1)
            return;
        // Event 24 of kind 1 {object, key} unless blocked; a handler answering 3 keeps him out.
        if (!obj.IsEventBlocked(1, 24))
        {
            Events.GameEventArg arg = new();
            arg.WriteObject(obj);
            arg.WriteUInt32(Key);
            if (obj.FireEvent(1, 24, arg) == 3)
                return;
        }
        if (obj is PlayerCharacter pc)
            EnterInstance(game, pc, byAnswer == 1);
    }

    /// <summary>CWicket::vf12 (Clear).</summary>
    public void Clear()
    {
        _jids.Clear();
        Key = 0;
        DungeonKey = 0;
        Param.Dw0 = 0;
        Param.Dw8 = 0;
        Param.B12 = 0;
        Param.B13 = 0;
        Param.Duration = 0;
        Param.EmptyRemainTime = 0;
        Param.B24 = 0;
        Param.B4 = 1;
        Param.Params.Clear();
    }
}

/// <summary>
/// CBoxOffice (BoxOffice.cpp, CGameWorldMgr +0x30): the wickets by world key.
/// </summary>
public sealed class BoxOffice
{
    private readonly SortedDictionary<uint, Wicket> _wickets = [];

    /// <summary>The wickets by key.</summary>
    public IReadOnlyDictionary<uint, Wicket> Wickets => _wickets;

    /// <summary>CBoxOffice::vf03 (Clear): every wicket goes.</summary>
    public void Clear()
    {
        foreach (Wicket wicket in _wickets.Values)
            wicket.Clear();
        _wickets.Clear();
    }

    /// <summary>CBoxOffice::vf04 (CreateWicket): a key that has one asserts (false); the new wicket is initialised (its members let in).</summary>
    public bool CreateWicket(Game game, uint dwKey, uint dwDungeonKey, GameWorldCreateParam param)
    {
        if (_wickets.ContainsKey(dwKey))
        {
            Diagnostics.AssertFail("CBoxOffice::CreateWicket: key " + dwKey);
            return false;
        }
        Wicket wicket = new();
        wicket.Init(game, dwKey, dwDungeonKey, param);
        _wickets.Add(dwKey, wicket);
        return true;
    }

    /// <summary>CBoxOffice::vf05 (DeleteWicket): the wicket is taken out and cleared (a missing one asserts).</summary>
    public void DeleteWicket(uint dwKey)
    {
        if (FindWicket(dwKey, true) is not { } wicket)
        {
            Diagnostics.AssertFail("CBoxOffice::DeleteWicket");
            return;
        }
        wicket.Clear();
    }

    /// <summary>CBoxOffice::vf06 (FindWicket): the wicket of the key (taken out with <paramref name="bErase"/>); a missing one asserts.</summary>
    public Wicket? FindWicket(uint dwKey, bool bErase)
    {
        if (!_wickets.TryGetValue(dwKey, out Wicket? wicket))
        {
            Diagnostics.AssertFail("CBoxOffice::FindWicket " + dwKey);
            return null;
        }
        if (bErase)
            _wickets.Remove(dwKey);
        return wicket;
    }

    /// <summary>
    /// CBoxOffice::vf07 (EnterWicket): the player's current world key must have a wicket, then the
    /// target key's wicket inserts the player (<see cref="Wicket.InsertInstanceWorld"/>).
    /// </summary>
    public bool EnterWicket(Game game, PlayerCharacter pc, uint dwKey, int nKeyID)
    {
        if (FindWicket(Social.Parties.PlayerParty.WorldKey(pc), false) == null)
            return false;
        if (FindWicket(dwKey, false) is not { } wicket)
            return false;
        return wicket.InsertInstanceWorld(game, pc, unchecked((uint)nKeyID));
    }

    /// <summary>CBoxOffice::vf08: the ticket goes to the wicket of its world / layer (a missing one asserts).</summary>
    public void OnTicketCreated(Game game, uint dwJID, CharInstanceGameWorldData ticket)
    {
        ushort wWorldID = unchecked((ushort)ticket.WorldID);
        if (wWorldID == 0xFFFF)
            Diagnostics.AssertFail("CBoxOffice::OnTicketCreated: world 0xFFFF");
        uint dwKey = wWorldID | (uint)unchecked((ushort)ticket.LayerID) << 16;
        FindWicket(dwKey, false)?.OnTicketCreated(game, dwJID, ticket);
    }

    /// <summary>CBoxOffice::vf09: the wicket of the key moves the player (<see cref="Wicket.MoveToInstance"/>).</summary>
    public bool MoveToInstance(Game game, uint dwJID, uint dwKey) => FindWicket(dwKey, false)?.MoveToInstance(game, dwJID) ?? false;

    /// <summary>CBoxOffice::vf10: the answer goes to the wicket of the key.</summary>
    public void OnAnswer(Game game, uint dwObjID, uint dwKey, byte byAnswer) => FindWicket(dwKey, false)?.OnAnswer(game, dwObjID, byAnswer);
}

/// <summary>
/// AQ_GameWorld (AsyncQuery.cpp): the instance record of a player for the shard database: kind 0
/// "{?=CALL _CharInstanceWorldDataUpdate(%d,%d,%d,%d, '%s',%d,%d,%d,%d,%d,%d,'%s')}", kind 1
/// "{?=CALL _CharInstanceWorldDataMarkUpLastWorld(%d,%d,%d,%d)}"; the answer goes to the manager
/// (CGameWorldMgr::OnQueryDone).
/// </summary>
public sealed class GameWorldQueryJob(Game game) : OverlapJobLocal
{
    /// <summary>Kind 0: the record is written (the ticket).</summary>
    public const int KindUpdate = 0;
    /// <summary>Kind 1: the record is marked the last world.</summary>
    public const int KindMarkLast = 1;

    /// <summary>m_nKind.</summary>
    public int Kind { get; private set; }
    /// <summary>m_dwJID: the player.</summary>
    public uint JID { get; private set; }
    /// <summary>m_Record.</summary>
    public CharInstanceGameWorldData Record { get; private set; } = new();
    /// <summary>m_strQuery.</summary>
    public string Query { get; private set; } = string.Empty;
    /// <summary>m_nResult: the procedure's return value.</summary>
    public int Result { get; private set; }

    /// <summary>
    /// AQ_GameWorld::Init: the statement of the kind (kind 0 asserts the world 0xFFFF, 0 and 1);
    /// another kind is refused.
    /// </summary>
    public bool Init(int nKind, PlayerCharacter pc, CharInstanceGameWorldData record)
    {
        Init(game.Services.HasMain ? game.Services.Main.MainTask : null);
        AcquireId();
        Kind = nKind;
        Record = record;
        if (nKind == KindUpdate)
        {
            ushort wWorldID = unchecked((ushort)record.WorldID);
            ushort wLayerID = unchecked((ushort)record.LayerID);
            if (wWorldID >= 0xFFFF)
                Diagnostics.AssertFail("AQ_GameWorld::Init: world 0xFFFF");
            if (wWorldID is 0 or 1)
                Diagnostics.AssertFail("AQ_GameWorld::Init: world " + wWorldID);
            Query = string.Create(CultureInfo.InvariantCulture,
                $"{{?=CALL _CharInstanceWorldDataUpdate({unchecked((int)pc.CharID)},{record.DungeonKeyID},{wWorldID},{wLayerID}, '{Format(record.OpenedTime)}',{record.RegionID},{record.PosX},{record.PosY},{record.PosZ},{record.IsActivated},{record.EnterCount},'{Format(record.LastEnterTime)}')}}");
        }
        else if (nKind == KindMarkLast)
        {
            Query = string.Create(CultureInfo.InvariantCulture,
                $"{{?=CALL _CharInstanceWorldDataMarkUpLastWorld({unchecked((int)pc.CharID)},{record.WorldID},{record.LayerID},{1})}}");
        }
        else
        {
            return false;
        }
        JID = pc.JID;
        return true;
    }

    // GS_FormatTimestamp: "%d-%02d-%02d %02d:%02d:%02d".
    private static string Format(in DBTimestamp t) =>
        string.Create(CultureInfo.InvariantCulture, $"{t.Year}-{t.Month:D2}-{t.Day:D2} {t.Hour:D2}:{t.Minute:D2}:{t.Second:D2}");

    /// <inheritdoc/>
    public override bool Prepare() => true;

    /// <summary>AQ_GameWorld::Execute: the statement with its return value; an error is logged "AQ_GameWorld::DB Query Error(%d): %s".</summary>
    public override bool Execute()
    {
        if (Query.Length == 0)
            return false;
        if (unchecked((uint)Kind) > 1)
        {
            Diagnostics.AssertFail("AQ_GameWorld::Execute: kind " + Kind);
            return false;
        }
        game.CountQuery();
        int nResult = game.Services.Queries.ExecuteWithReturnValue(Query, out int nValue);
        Result = nValue;
        if ((nResult & ~1) == 0)
            return true;
        Diagnostics.Log(LogFlags.Fatal, $"AQ_GameWorld::DB Query Error({nResult}): {Query}");
        return false;
    }

    /// <summary>AQ_GameWorld::OnComplete: CGameWorldMgr::OnQueryDone (succeeded).</summary>
    public override bool OnComplete()
    {
        game.Worlds.OnQueryDone(game, this, true);
        return true;
    }

    /// <summary>AQ_GameWorld::OnFail: CGameWorldMgr::OnQueryDone (failed).</summary>
    public override bool OnFail()
    {
        game.Worlds.OnQueryDone(game, this, false);
        return true;
    }
}

/// <summary>
/// Query type 7 of trs_wait_response: the question to a party member whether he goes into the
/// instance (CWicket::EnterMembers state 2 / 3). The question carries the wicket's create
/// parameters; the answer goes to the box office (CGameWorldMgr::OnWaitResponse); a timeout and a
/// failure do nothing; a gone target asserts (CGameWorldMgr::OnTrsFailed).
/// </summary>
/// <remarks>
/// Deviation: the original keeps the address of the wicket's parameters in m_dwParam1; the port
/// looks the wicket up by the subject (its key) when it writes the question.
/// </remarks>
public sealed class GameWorldWaitQuery : IWaitResponseQuery
{
    /// <summary>The query type.</summary>
    public const byte QueryType = 7;

    /// <inheritdoc/>
    public ushort TimeoutError => 0;

    /// <inheritdoc/>
    public bool WriteQuestion(Game game, WaitResponse job, PlayerCharacter target, Msg msg)
    {
        if (game.Worlds.BoxOffice.Wickets.TryGetValue(job.SubjectID, out Wicket? wicket))
            wicket.Param.WriteToMsg(msg);
        else
            new GameWorldCreateParam().WriteToMsg(msg);
        return true;
    }

    /// <inheritdoc/>
    public void OnAnswer(Game game, WaitResponse job, CharacterObject target, byte byAnswer) =>
        game.Worlds.BoxOffice.OnAnswer(game, job.Target, job.SubjectID, byAnswer);

    /// <inheritdoc/>
    public void OnTargetGone(Game game, WaitResponse job) =>
        Diagnostics.AssertFail("CGameWorldMgr::OnTrsFailed: query type 7");

    /// <inheritdoc/>
    public void OnFailed(Game game, WaitResponse job, ushort wError)
    {
    }
}

/// <summary>
/// trs_sm_gameworldjob (Transaction.cpp:3085): the request of a new layer to the shard manager
/// (query type 1): 0x7C14 {type, owner, DWORD requester JID, WORD world, the create parameters};
/// the answer 0xBC14 goes to CGameWorldMgr::OnCreateWorldResult. The requester waits (async query
/// pending) meanwhile. A timeout or failure only checks the opcode (CGameWorldMgr::OnTrsFailed).
/// </summary>
public sealed class GameWorldJob : WaitResponse
{
    /// <summary>The query type of the layer request.</summary>
    public const byte QueryCreateWorld = 1;
    /// <summary>The answer opcode.</summary>
    public const ushort AnswerOpcode = 0xBC14;
    /// <summary>The request opcode.</summary>
    public const ushort RequestOpcode = 0x7C14;

    /// <summary>trs_sm_gameworldjob::ctor: owned by the player's game ID.</summary>
    public GameWorldJob(Game game, uint dwOwnerID) : base(game, dwOwnerID, AnswerOpcode)
    {
    }

    /// <summary>m_Param: the create parameters (copied when the request is sent).</summary>
    public GameWorldCreateParam Param { get; } = new();

    /// <summary>The world (m_dwParam1).</summary>
    public ushort WorldID { get; init; }

    /// <inheritdoc/>
    public override int Request()
    {
        Msg msg = NewShardRequest(RequestOpcode);
        if (QueryType == QueryCreateWorld)
        {
            msg.WriteUInt32(Requester).WriteUInt16(WorldID);
            Param.WriteToMsg(msg);
        }
        else
        {
            Diagnostics.AssertFail("trs_sm_gameworldjob::Request: query type " + QueryType);
        }
        Game.ShardManagerSender(msg);
        return 1;
    }

    /// <inheritdoc/>
    public override void Lock()
    {
        if (QueryType != QueryCreateWorld)
        {
            Diagnostics.AssertFail("trs_sm_gameworldjob::Lock");
            return;
        }
        if (Game.FindPlayerByJID(Requester) is not { } pc)
        {
            Diagnostics.AssertFail("trs_sm_gameworldjob::Lock: requester");
            return;
        }
        pc.SetAsyncQueryPending(1);
    }

    /// <inheritdoc/>
    public override void Unlock()
    {
        if (QueryType != QueryCreateWorld)
        {
            Diagnostics.AssertFail("trs_sm_gameworldjob::Unlock");
            return;
        }
        Game.FindPlayerByJID(Requester)?.SetAsyncQueryPending(0);
    }

    /// <inheritdoc/>
    public override void OnTimeout() => GameWorldManager.OnTrsFailed(this);

    /// <inheritdoc/>
    public override void OnFailure(ushort wError) => GameWorldManager.OnTrsFailed(this);

    /// <inheritdoc/>
    public override void OnSuccess(Msg msg) => Game.Worlds.OnJobResult(Game, this, msg);

    /// <inheritdoc/>
    public override bool AcceptsAnswer(ushort wOpcode) => wOpcode == AnswerOpcode;
}
