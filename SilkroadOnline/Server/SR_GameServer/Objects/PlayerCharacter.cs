using JmxVsro.BSLib.DB;
using System.Numerics;
using JmxVsro.GameServer.Commands;
using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Login;
using JmxVsro.GameServer.Net;
using JmxVsro.GameServer.Objects.Cos;
using JmxVsro.GameServer.Objects.Params;
using JmxVsro.GameServer.Objects.Player;
using JmxVsro.GameServer.Protocol;
using JmxVsro.GameServer.Skills;
using JmxVsro.GameServer.Timing;
using JmxVsro.GameServer.Util;
using JmxVsro.GameServer.World;
using JmxVsro.NavMesh;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;
using JmxVsro.ServerCommon.Shard;
using JmxVsro.ServerCommon.Util;

namespace JmxVsro.GameServer.Objects;

/// <summary>The values of a player's life state byte +0x11 (<see cref="PlayerCharacter.WorldState"/>).</summary>
public static class PlayerWorldState
{
    /// <summary>Not in the world yet.</summary>
    public const byte None = 0;
    /// <summary>In the world for its client (CGObjPC::OnTownGuardCreated).</summary>
    public const byte InWorld = 1;
    /// <summary>Logged out to move to another game server (reason 2).</summary>
    public const byte Moving = 2;
    /// <summary>Logged out to move to another game server, entering there directly (reason 3).</summary>
    public const byte MovingDirect = 3;
    /// <summary>The logout countdown runs (CGObjPC::Logout; part 3).</summary>
    public const byte LoggingOut = 4;
    /// <summary>Logged out.</summary>
    public const byte LoggedOut = 5;
}

/// <summary>The indexes of the state bytes of a player (PC_STATE_BLOCK, GObjPCState.h).</summary>
public static class PlayerStateByte
{
    /// <summary>The life state (CGObj::SetLifeState; 0 before the player spawns).</summary>
    public const int Life = 0x00;
    /// <summary>The motion state (CGObjChar::SetMotionState).</summary>
    public const int Motion = 0x02;
    /// <summary>The body mode (CGObjChar::GetBodyMode).</summary>
    public const int BodyMode = 0x03;
    /// <summary>PC_STATE_ASYNC_QUERY (slot 342): 1 while a database job holds the player.</summary>
    public const int AsyncQuery = 0x04;
    /// <summary>The stall state (4: the owner of a flea market stall).</summary>
    public const int Stall = 0x06;
    /// <summary>State byte 7 (the party state of the message filter, entry 3).</summary>
    public const int State07 = 0x07;
    /// <summary>The PK state (CGObjPC::SetPKState): 0, 1 or 2 with penalty points.</summary>
    public const int PK = 0x0C;
    /// <summary>The state 0x0D (state message kind 8).</summary>
    public const int State0D = 0x0D;
    /// <summary>The ride state (1: riding a COS).</summary>
    public const int Riding = 0x0E;
    /// <summary>The job state (4 after the constructor: no job suit).</summary>
    public const int Job = 0x0F;
    /// <summary>The teleport state.</summary>
    public const int Teleport = 0x10;
    /// <summary>The world state (<see cref="PlayerWorldState"/>).</summary>
    public const int World = 0x11;
    /// <summary>PC_STATE_12 (sub_4E0C20; the message filter, entry 13).</summary>
    public const int State12 = 0x12;
    /// <summary>PC_STATE_13 (sub_4E0C60: set by a job of type 14, cleared by a move or a skill).</summary>
    public const int State13 = 0x13;
    /// <summary>PC_STATE_14 (sub_4E0DB0; the message filter, entry 15).</summary>
    public const int State14 = 0x14;
    /// <summary>The size of the block.</summary>
    public const int Count = 0x15;
}

/// <summary>What the creation of a player reads besides its character data.</summary>
/// <param name="RefData">The reference data.</param>
/// <param name="SkillLevels">The skill level links.</param>
/// <param name="SpeedRatio">g_fPCSpeedRatio.</param>
/// <param name="LocalNow">The local time (the daily PK reset).</param>
/// <param name="GMLevels">The GM levels (IsGM), null for none.</param>
/// <param name="SkillTable">The skill system's data (the weapon skill of the stats), null for none.</param>
/// <param name="Game">The game (the timed job keepers), null for a load outside one.</param>
public sealed record PlayerLoadContext(ReferenceData RefData, SkillLevels SkillLevels, float SpeedRatio,
                                       DateTime LocalNow, GMLevelManager? GMLevels = null, SkillTable? SkillTable = null,
                                       Game? Game = null, Msg? MoveState = null);

/// <summary>
/// A player character (CGObjPC, GObjPC.cpp; made by CGObjFactory::CreateNPC with type
/// 0x00010001 from the loaded character data): its record and the data it took from the character
/// data loader, its command source and the login steps the lobby and the game run on it.
/// </summary>
/// <remarks>
/// Phase 2 part 2 grew this class step by step: the record, the command source, the enter-game
/// value, the enter-world data (0x3020), the data the character loader read (<see cref="Load"/>),
/// the character data packet (0x3013, <see cref="PrepareEnterWorld"/>), the spawn data
/// (<see cref="WriteSpawn"/>), the statements of the save (<see cref="CollectSaveQueries"/>) and
/// the move state of a server move (<see cref="WriteMoveState"/>); the commands are
/// <see cref="OnCmd"/>, the features live in the other partials.
/// </remarks>
public sealed partial class PlayerCharacter : PlayerObject
{
    /// <summary>The enter-world data to the client: DWORD game ID, WORD day, BYTE hour, BYTE minute.</summary>
    public const ushort MsgEnterWorldData = 0x3020;
    /// <summary>The layer of a world the player enters (the sub-ID of the world region, CGame::EnterWorld).</summary>
    public const ushort EnterLayer = 1;
    /// <summary>The first inventory slot after the equipment (13).</summary>
    public const int FirstBagSlot = 13;
    /// <summary>The slots of the avatar inventory.</summary>
    public const int AvatarSlots = 5;
    /// <summary>EMPTY_RECORD_HPMP_RATE: the share of the maximum an empty HP / MP gets.</summary>
    public const float EmptyRecordHpMpRate = 0.4f;
    // EMPTY_RECORD_HPMP_RATE is (double)0.4f in the original's arithmetic.
    private const double EmptyRecordHpMpRateD = EmptyRecordHpMpRate;
    /// <summary>The PK state with penalty points.</summary>
    public const byte PKStatePenalty = 2;
    /// <summary>The timed job category of the PK penalties (TIMED_JOB_PENALTY).</summary>
    public const byte TimedJobPenalty = 2;

    private readonly uint _jid;
    private GMLevelManager? _gmLevels;

    /// <summary>The character of the account <paramref name="dwJID"/> with its <c>_Char</c> record.</summary>
    public PlayerCharacter(uint dwJID, InstancePC record) : base(PlayerStateByte.Count)
    {
        _jid = dwJID;
        Record = record;
        _state[PlayerStateByte.Job] = 4;
        Quests = new PlayerQuestManager(this);
        InitSchedules();
    }

    /// <summary>+0x34 the character record (CInstancePC).</summary>
    public InstancePC Record { get; }
    /// <summary>The character ID of the record.</summary>
    public uint CharID => unchecked((uint)Record.CharID);
    /// <summary>The character name of the record.</summary>
    public string Name => Record.CharName16;
    /// <summary>The nickname of the record.</summary>
    public string NickName => Record.NickName16;
    /// <summary>The HP of the record.</summary>
    public uint HP => unchecked((uint)Record.HP);
    /// <inheritdoc/>
    public override int CurHP => Record.HP;
    /// <inheritdoc/>
    public override int CurMP => Record.MP;
    /// <inheritdoc/>
    public override uint JID => _jid;

    /// <summary>
    /// CGObjPC::IsGM (0x4E5950): the security level of the command source has a GM level
    /// (CCmdSrcNet::IsGMByLevel).
    /// </summary>
    public override bool IsGM => UserInfo is { } info && _gmLevels?.HasGMLevelForIP(info.SecLevel) == true;

    /// <summary>CGObjPC::IsClientKind3 (0x4E5930): the byte +0x16 of the client context is 3.</summary>
    public bool IsClientKind3 => UserInfo?.Byte16 == 3;

    /// <summary>CGObjChar +m_pCmdSource: the command source, null before the lobby attached one.</summary>
    public CommandSource? CommandSource { get; private set; }
    /// <summary>The login data of the command source.</summary>
    public GameUserInfo? UserInfo => CommandSource?.Info;

    /// <summary>The drop rate of the meter rate (m_fDropRate; <see cref="SetEnterGameValue"/>).</summary>
    public float DropRate { get; private set; } = 1f;
    /// <summary>+0x1CD0 the party matching entry of a server move (copied from the lobby entry).</summary>
    public uint PartyMatchingID { get; set; }

    /// <summary>The state bytes of the player (PC_STATE_BLOCK, CGObj +0x30), by <see cref="PlayerStateByte"/>.</summary>
    public ReadOnlySpan<byte> State => _state;

    /// <summary>
    /// A state byte set as it is (the plain cases of CGObjPC::SetCharacterState; tests use it to
    /// set up a state).
    /// </summary>
    internal void SetStateByte(int nIndex, byte byValue) => _state[nIndex] = byValue;

    /// <summary>
    /// The life state byte +0x11 (SetStateByte11, <see cref="PlayerWorldState"/>): 1 while the player
    /// is in the world for its client; the logout sets 2 / 3 (a move to another game server, which
    /// makes the lobby mode of the save 2 / 3) or 5.
    /// </summary>
    public byte WorldState
    {
        get => _state[PlayerStateByte.World];
        set => _state[PlayerStateByte.World] = value;
    }

    /// <summary>sub_4E5940 (IsStateByte11Set): the world state is 1.</summary>
    public override bool IsSpawnedForClient => WorldState == PlayerWorldState.InWorld;

    /// <summary>
    /// CGObjChar::SetLifeState (slot 124): a change between alive and dead goes to the region
    /// (state message kind 0); dead (2) or gone (3) first hands what the command source has queued
    /// to <see cref="OnCmd"/>; then the byte and its time.
    /// </summary>
    public override void SetLifeState(byte byState)
    {
        byte byCur = _state[PlayerStateByte.Life];
        if (byState == byCur)
            return;
        if ((byCur == 2 && byState == 1) || (byCur == 1 && byState == 2))
            SendStateChange(0, byState);
        if (byState is 2 or 3)
            CommandSource?.ProcessCmds();
        SetLifeStateTime(byState);
        _state[PlayerStateByte.Life] = byState;
        // CGObjMobile::SetLifeState: dead stops the move.
        if (byState == 2)
            StopMove(Movement.MoveAngle, false);
    }

    /// <summary>CGObj::SetSpawnLifeState (slot 226, from CGObj::EnterWorld): alive.</summary>
    protected override void OnSpawn() => SetLifeState(1);

    /// <summary>
    /// CGObjChar::SetAsyncQueryPending (slot 342): the byte; when it becomes 1, what the command
    /// source has queued goes to <see cref="OnCmd"/>.
    /// </summary>
    public void SetAsyncQueryPending(byte byValue)
    {
        _state[PlayerStateByte.AsyncQuery] = byValue;
        if (byValue == 1)
            CommandSource?.ProcessCmds();
    }

    /// <summary>The states the message filter reads (with the restricting abnormal states frozen, 14 and 6).</summary>
    public FilterState FilterState => new(
        _state[PlayerStateByte.Life], _state[PlayerStateByte.Motion], _state[PlayerStateByte.BodyMode],
        Frozen: IsFrozenState, Status14: IsStatus14State, Status6: IsStatus6State, IsPlayer: true,
        _state[PlayerStateByte.Stall], _state[PlayerStateByte.State07], _state[PlayerStateByte.Teleport],
        _state[PlayerStateByte.World], _state[PlayerStateByte.State12], _state[PlayerStateByte.State14]);

    /// <summary>The PK state byte.</summary>
    public byte PKState => _state[PlayerStateByte.PK];
    /// <summary>The job state byte (4: no job).</summary>
    public byte JobState => _state[PlayerStateByte.Job];
    /// <summary>The stall state byte (m_pLifeState[6]; 4: the owner of a stall).</summary>
    public byte StallState => _state[PlayerStateByte.Stall];
    /// <summary>PC_STATE_13 (m_pLifeState[0x13]).</summary>
    public byte State13 => _state[PlayerStateByte.State13];
    /// <summary>The state byte 0x0D (a hide skill is refused while it is set).</summary>
    public byte State0D => _state[PlayerStateByte.State0D];
    /// <summary>The ride state byte (0x0E; 1 while riding).</summary>
    public byte RideState => _state[PlayerStateByte.Riding];
    /// <summary>+m_byFreeBattleTeam: the free battle team (below 6).</summary>
    public byte FreeBattleTeam { get; private set; }

    // The character data the player took (CGObjPC::Initialize).

    /// <summary>+m_Inventory: the inventory (type 0, the size of the record).</summary>
    public ItemStorage Inventory { get; } = new(StorageType.Inventory);
    /// <summary>+m_AvatarInventory: the avatar inventory (type 5, 5 slots).</summary>
    public ItemStorage AvatarInventory { get; } = new(StorageType.AvatarInventory);
    /// <summary>+m_SkillBlock: the learned skills and masteries.</summary>
    public PlayerSkills Skills { get; } = new();
    /// <summary>+m_QuestManager (+0x1D98): the quests (CGObjPC_QuestManager).</summary>
    public PlayerQuestManager Quests { get; }
    /// <summary>+m_Block22C0: the collection book.</summary>
    public CollectionBook CollectionBook { get; } = new();
    /// <summary>+m_ClientConfig: the client settings kept on the server.</summary>
    public ClientConfig ClientConfig { get; } = new();
    /// <summary>+m_Trijob: the trijob record (a loaded player always has one).</summary>
    public InstanceCharTrijob? Trijob { get; private set; }
    /// <summary>The safe trade record of a trader (the trijob block).</summary>
    public InstanceCharTrijobSafeTrade? SafeTrade { get; private set; }
    /// <summary>+0x1DFC m_TimedJobMgr: the timed jobs of the player.</summary>
    public TimedJobs.TimedJobManagerForPC TimedJobMgr { get; } = new();
    /// <summary>+m_StaticAvatar: the static avatar rows.</summary>
    public List<InstanceStaticAvatar> StaticAvatars { get; } = [];
    /// <summary>+m_pRecord21D8: the chest information of the account.</summary>
    public InstanceChestInfo? ChestInfo { get; internal set; }
    /// <summary>+1CE8 m_COSManager: the COS of the player (its ride, loaded data, cart, COS and monsters).</summary>
    public CosManager CosMgr => _cosMgr ??= new CosManager(this);

    private CosManager? _cosMgr;

    /// <summary>
    /// CGObjChar::SetCmdSource (slot 308, 0x4A72B0): the command source, whose login data also gives
    /// the client address. A second source is refused (the original asserts).
    /// </summary>
    public bool AttachCommandSource(CommandSource source, IAgentLink? link)
    {
        if (CommandSource != null)
        {
            Diagnostics.AssertFail("CGObjChar::SetCmdSource: has a source");
            return false;
        }
        CommandSource = source;
        Client = new ClientAddress(source.Info.AgentSession, source.Info.ClientID);
        Link = link;
        return true;
    }

    /// <summary>The command source is gone (the player keeps no client address).</summary>
    public CommandSource? DetachCommandSource()
    {
        CommandSource? source = CommandSource;
        CommandSource = null;
        Client = null;
        return source;
    }

    /// <summary>
    /// CGObjPC::Initialize (slot 212, 0x4E0D90) after the base: the player takes its character data.
    /// In order: the inventory and avatar inventory (CGObjChar::Initialize), a negative ExpOffset
    /// set to 0 (logged), the skills and masteries, the collection book, the quests, timed jobs,
    /// static avatars and trijob (none fails), the client configuration, the instance world data,
    /// the COS of the COS manager, the speeds and a random direction (PostInitialize), the COS of the
    /// summoner items, the daily PK reset, the PK and job states, the chest information (none
    /// fails) and the storages of the magic cubes. The lists the player took are emptied.
    /// </summary>
    /// <remarks>
    /// A set or avatar set that fails its integrity check is logged, the player disconnected (4)
    /// and the load fails. Kept in other forms: the potion recovery starts empty, the Hwan level is
    /// the record's, the whisper names and the alchemy merit operations are
    /// <see cref="Social.Messenger.WhisperManager"/> and <see cref="Items.Alchemy.AlchemyMerit"/>.
    /// </remarks>
    public bool Load(CharacterData data, PlayerLoadContext context)
    {
        _gmLevels = context.GMLevels;
        _refData = context.RefData;
        StorageOwner owner = new(Name, CharID, true, TypeID);
        if (!CreateInventory(data, context.RefData, owner) || !CreateAvatarInventory(data, context.RefData, owner))
            return false;

        if (Record.ExpOffset < 0)
        {
            Diagnostics.Log(LogFlags.Warning,
                $"{Name}: PC::Create() ExpOffset is minus!!!!: ExpOffset: {Record.ExpOffset} [CurLvl: {Record.CurLevel}, MaxLvl: {Record.MaxLevel}]");
            Record.ExpOffset = 0;
        }

        byte byCountry = Ref?.Country ?? 0;
        if (!Skills.Load(data.Skills, data.Masteries, context.RefData, context.SkillLevels, byCountry, CharID))
            return false;
        Move = MoveInfo.Initial;
        if (context.MoveState is { UnreadSize: > 0 } moveState)
            ReadMoveState(moveState, context.RefData);

        if (!CollectionBook.Load(data.CollectionBook, context.RefData, Name))
        {
            Diagnostics.Log(LogFlags.Fatal, $"Create CollectionBook manager failed!! (CharID : {unchecked((int)CharID)})");
            return false;
        }
        if (!Quests.Load(context.Game, data.Quests, context.RefData))
            return false;
        if (!TimedJobMgr.Init(context.Game, this, data.TimedJobs))
            return false;
        StaticAvatars.AddRange(data.StaticAvatars);
        data.StaticAvatars.Clear();
        if (data.Trijob == null)
            return false;
        Trijob = data.Trijob;
        SafeTrade = data.SafeTrade;

        ClientConfig.Load(data.ClientConfigs, CharID);
        AddInstanceData(context.Game?.Worlds, data.GameWorldData);
        CosMgr.Initialize(this, data.Cos, context.RefData);

        // InitParams, then CGObjMobile::PostInitialize and the stats of the worn items.
        _speedRatio = context.SpeedRatio;
        _skillTable = context.SkillTable;
        InitParams();
        UpdateExpRates();
        UpdateLevelData(context.RefData);
        Movement.SetDirection((float)(Random.Shared.NextDouble() * 2.0 * Math.PI));
        Movement.SetSpeedMode(1);
        SyncLastVitals();

        // The binding option operators' Init (only CSetMagicOptionOP's counts the worn sets).
        UseGrantedSkillServices(context.Game?.SkillEngine, context.SkillLevels);
        InitSetOptions();

        // m_Inventory / m_AvatarInventory.RefreshEquipParamEntryForPC (0).
        RefreshEquipParamEntries(bAvatar: false, bRemoveFirst: false, context.LocalNow);
        RefreshEquipParamEntries(bAvatar: true, bRemoveFirst: false, context.LocalNow);
        RefreshEngagedCos(Inventory, FirstBagSlot, data.Cos, context.LocalNow);

        DBTimestamp lastLogout = Record.LastLogout;
        DateTime now = context.LocalNow;
        if (now.Year != lastLogout.Year || now.Month != lastLogout.Month || now.Day != lastLogout.Day)
            Record.DailyPK = 0;
        InitStates();
        if (!CheckEquipsetIntegrity(context.RefData, now))
        {
            Diagnostics.Log(LogFlags.FatalToFile, $"CheckEquipsetIntegrity() failed while Creating PC (CharID : {unchecked((int)CharID)})");
            context.Game?.DisconnectPlayer(this, 4);
            return false;
        }
        if (!CheckAvatarsetIntegrity(context.RefData, now))
        {
            Diagnostics.Log(LogFlags.FatalToFile, $"CheckAvatarsetIntegrity() failed while Creating PC (CharID : {unchecked((int)CharID)})");
            context.Game?.DisconnectPlayer(this, 4);
            return false;
        }

        if (data.ChestInfo == null)
            return false;
        ChestInfo = data.ChestInfo;
        data.ChestInfo = null;
        return Inventory.AttachLinkedStorages(data.LinkedStorages, FirstBagSlot, context.RefData, owner);
    }

    /// <summary>
    /// CGObjPC::CreateInventory (slot 349, 0x4E12E0): the inventory with the size of the record
    /// (asserted not below the loaded slots).
    /// </summary>
    private bool CreateInventory(CharacterData data, ReferenceData refData, StorageOwner owner)
    {
        int nSize = Record.InventorySize;
        if (data.InventorySlots.Count != 0 && nSize < data.InventorySlots.Count)
            Diagnostics.AssertFail("CGObjPC::CreateInventory: more slots than the size");
        return Inventory.Load(nSize, nSize, data.Items, data.InventorySlots, data.BindingOptions, data.RentItemInfos, refData, owner);
    }

    /// <summary>
    /// CGObjPC::CreateAvatarInventory (slot 352, 0x4E1340): 5 slots (more loaded slots assert); a
    /// failure is logged.
    /// </summary>
    private bool CreateAvatarInventory(CharacterData data, ReferenceData refData, StorageOwner owner)
    {
        if (data.AvatarSlots.Count > AvatarSlots)
            Diagnostics.AssertFail("CGObjPC::CreateAvatarInventory: more than 5 slots");
        if (AvatarInventory.Load(AvatarSlots, AvatarSlots, data.AvatarItems, data.AvatarSlots, data.BindingOptions, data.RentItemInfos, refData, owner))
            return true;
        Diagnostics.Log(LogFlags.Notify, "Can't Create Avatar Inventory!");
        return false;
    }

    /// <summary>
    /// CGStorageOP::RefreshEngagedCOSItem (0x4BA9A0) over a storage from <paramref name="nFirst"/> (the
    /// inventory from slot 13, the chest from 0), with
    /// CGItemCOSSummoner::RefreshEngagedCOS (0x493790): each summoner takes the COS of its ID (a
    /// missing one asserts). A called COS (bits 0 and 1) that is a transport of TypeID4 3 or a silk
    /// pet with rent time left is called again (<see cref="CosManager.AddPetData"/>); any other has bit 1 cleared
    /// and drops its items. A COS no item took is asserted, logged and dropped.
    /// </summary>
    private void RefreshEngagedCos(ItemStorage storage, int nFirst, List<CosData> cos, DateTime localNow)
    {
        foreach ((int nSlot, InventoryItem item) in storage.Items())
        {
            if (nSlot < nFirst || item is not CosSummonerItem summoner || summoner.CosID == 0)
                continue;
            int nIndex = cos.FindIndex(c => c.Record.ID == summoner.CosID);
            if (nIndex < 0)
            {
                Diagnostics.AssertFail("CGItemCOSSummoner::RefreshEngagedCOS: no COS data");
                continue;
            }
            CosData data = cos[nIndex];
            cos.RemoveAt(nIndex);
            summoner.Cos = data;
            data.Summoner = summoner;
            InstanceCOS record = data.Record;
            if ((record.State & 1) == 0 || (record.State & 2) == 0)
                continue;
            ushort wTypeID = record.RefObj?.TypeID ?? 0;
            if (InstanceRecordUtil.IsCOSTypeID4_3(wTypeID)
                || (CosSummonerItem.IsSilkPet(wTypeID) && CosSummonerItem.RemainingRentSeconds(record, localNow) > 0))
            {
                CosMgr.AddPetData(data);
                continue;
            }
            record.State = (byte)(record.State ^ 2);
            data.Items.Clear();
            data.InventorySlots.Clear();
        }
        foreach (CosData left in cos)
        {
            Diagnostics.AssertFail("CGStorageOP::RefreshEngagedCOSItem: COS not engaged");
            Diagnostics.Log(LogFlags.Fatal, $"Not Engaged COS Data is exists!! ID[{left.Record.ID}]");
        }
        cos.Clear();
    }

    /// <summary>
    /// The PK part of CGObjPC::InitStates (sub_4E1120): state 2 with penalty points, else 0 (the PK
    /// map of a server move is not kept yet); a PK count without a penalty timed job is logged and
    /// becomes one penalty point and state 2. Then the job state (<see cref="InitJobState"/>).
    /// </summary>
    private void InitStates()
    {
        if (Record.HP == 0)
            Record.HP = (int)(GetParam(ParamID.MaxHP) * EmptyRecordHpMpRateD);
        if (Record.MP == 0)
            Record.MP = (int)(GetParam(ParamID.MaxMP) * EmptyRecordHpMpRateD);
        if (Record.PKPenaltyPoint > 0)
        {
            _state[PlayerStateByte.PK] = PKStatePenalty;
        }
        else
        {
            _state[PlayerStateByte.PK] = 0;
            if (Record.TotalPK > 0 && !TimedJobMgr.HasJobOfCategory(TimedJobPenalty))
            {
                Diagnostics.Log(LogFlags.FatalToFile, $"kek! Penalty ( record empty ) -_-; [ID: {Name}]");
                Record.PKPenaltyPoint = 1;
                _state[PlayerStateByte.PK] = PKStatePenalty;
            }
        }
        InitJobState();
    }

    /// <summary>
    /// CGObjPC::SetEnterGameValue (sub_4E4F40; 0x7803): the seconds the account played today. Past
    /// the first meter rate hour the drop rate is 0.5, past the second 0.
    /// </summary>
    public void SetEnterGameValue(ushort wValue, MeterRateConfig meterRate)
    {
        if (wValue > 3600 * meterRate.FirstHour)
            DropRate = wValue > 3600 * meterRate.SecondHour ? 0f : 0.5f;
        else
            DropRate = 1f;
    }

    /// <summary>CGObjPC::SendEnterWorldData (0x3020): the game ID and the game time to the client.</summary>
    public void SendEnterWorldData(GameTime time)
    {
        Msg? msg = AllocClientMsg(MsgEnterWorldData);
        if (msg == null)
            return;
        msg.WriteUInt32(GameID);
        time.Write(msg);
        SendClientMsg(msg);
    }

    /// <summary>
    /// CGObjPC::PrepareEnterWorld (sub_4E3BB0): the character data into <paramref name="buffer"/>
    /// (g_PCDataBuffer): the packed local time, the player (<see cref="WriteData"/>, mode 1), the
    /// QWORD of the QEVENT_GUIDE quest, the JID, the flags (1 a GM, 2 a client of kind 3), the client
    /// configuration, the blocked whisperers, the world / layer and the package flags; sent as
    /// 0x34A5, the data in parts (0x3013), 0x34A6.
    /// </summary>
    /// <remarks>
    /// The QEVENT_GUIDE value is QuestData1 of the player's quest of that code name (0 without it;
    /// the original asserts when the quest manager does not know the code name). Without a game (a
    /// test stream) the automatic quests are not added and the value is 0.
    /// </remarks>
    public void PrepareEnterWorld(ByteStream buffer, DateTime localNow, PackageFlags packageFlags, Game? game = null)
    {
        buffer.ReadPos = 0;
        buffer.WritePos = 0;
        buffer.WriteDword(PackedDateTime.Pack(localNow));
        WriteData(buffer, 1, game);
        buffer.WriteInt64(game != null ? GetEventGuideData(game) : 0);
        buffer.WriteDword(JID);
        byte byFlags = IsGM ? (byte)1 : (byte)0;
        if (IsClientKind3)
            byFlags |= 2;
        buffer.WriteByte(byFlags);
        ClientConfig.Write(buffer);
        WriteBlockedWhisperers(buffer);
        buffer.WriteWord(WorldID).WriteWord(LayerID);
        packageFlags.Write(buffer);

        if (AllocClientMsg(GameOpcodes.CharDataStart) is { } start)
            SendClientMsg(start);
        SendSplit(buffer.Data, GameOpcodes.CharData);
        if (AllocClientMsg(GameOpcodes.CharDataEnd) is { } end)
            SendClientMsg(end);
    }

    /// <summary>
    /// CGObjPC::WriteToStream (slot 294, 0x4E5A20): the record, the free battle team (mode 2 adds
    /// the auto invest byte), the inventory and avatar inventory; mode 1 (the player's own data)
    /// then the skill list, the quests, the spots and the collection book, mode 2 (the spawn data)
    /// the transformation; then the state (<see cref="WriteState"/>). Other modes assert.
    /// </summary>
    /// <remarks>Mode 2 writes the transformation as {1, the look} while there is one, else {0}.</remarks>
    public void WriteData(ByteStream stream, int nMode, Game? game = null)
    {
        if (nMode != 1 && nMode != 2)
            Diagnostics.AssertFail("CGObjPC::WriteToStream: mode " + nMode);
        Record.Write(stream, nMode);
        stream.WriteByte(FreeBattleTeam);
        if (nMode == 2)
            stream.WriteByte(Record.AutoInvestExp);
        Inventory.Write(stream, nMode);
        AvatarInventory.Write(stream, nMode);
        if (nMode == 1)
        {
            Skills.WriteSkillList(stream);
            Quests.Write(game, stream);
            Spots.Write(stream);
            // PC_BLOCK_22C0::WriteToStream: a theme without slot data (logged, asserted) disconnects
            // the player (COLLECTION_BOOK_DISCONNECT_REASON 4); the rest is written as it is.
            if (!CollectionBook.Write(stream, Name))
                (game ?? Map?.Worlds.Game)?.DisconnectPlayer(this, 4);
        }
        else if (Transform.RefObj != null)
        {
            stream.WriteByte(1);
            Transform.Write(stream);
        }
        else
        {
            stream.WriteByte(0);
        }
        WriteState(stream, nMode);
    }

    /// <summary>
    /// The state chain of slot 293: CGObj, CGObjMobile and CGObjChar
    /// (<see cref="CharacterObject.WriteCharState"/>), then CGObjPC (0x4E5B00): the names (mode 2 one: the character name without a
    /// job, the nickname with one), the trijob, the PK / ride / 0x0D states; mode 2 then the
    /// teleport and stall states, the trade scale level, the guild name, without a job the guild
    /// block, the flea market of a stall owner and the value of the state 0x13; last the team of
    /// the battle arena or flag world.
    /// </summary>
    /// <remarks>
    /// A ride state 1 without its COS is logged and cleared, as in the original; a ride writes the
    /// game ID of its COS. The trade scale level needs the game (through the map's world manager):
    /// a player outside a map writes 0. The value of the state 0x13 is the timer of its state job
    /// (AJStateChanger +0x10, truncated), 0 without the state or the job.
    /// </remarks>
    public void WriteState(ByteStream stream, int nMode)
    {
        WriteCharState(stream, nMode);
        // CGObjPC::WriteStateToStream (0x4E5B00).
        if (nMode == 2)
            stream.WriteString(JobState == 4 ? Name : NickName);
        else
            stream.WriteString(Name).WriteString(NickName);
        WriteTrijob(stream, nMode);
        uint dwRideID = CosMgr.RideID;
        if (_state[PlayerStateByte.Riding] == 1 && dwRideID == 0)
        {
            Diagnostics.Log(LogFlags.FatalToFile, "On OBJ_RIDESTATE_RIDE state ride cos is null!!!");
            _state[PlayerStateByte.Riding] = 0;
        }
        stream.WriteByte(_state[PlayerStateByte.PK]).WriteByte(_state[PlayerStateByte.Riding]).WriteByte(_state[PlayerStateByte.State0D]);
        if (_state[PlayerStateByte.Riding] == 1)
            stream.WriteDword(dwRideID);
        if (nMode == 2)
        {
            stream.WriteByte(_state[PlayerStateByte.Teleport]).WriteByte(_state[PlayerStateByte.Stall]);
            stream.WriteByte(Map?.Worlds.Game is { } game ? GetTradeScaleLevel(game) : (byte)0);
            WriteGuildState(stream);
            if (IsFMarketOwner)
            {
                if (_state[PlayerStateByte.Stall] != 4)
                    Diagnostics.AssertFail("CGObjPC::WriteStateToStream: stall state");
                stream.WriteString(Stall!.Info.Title).WriteDword(GetAvatarNoticeParam());
            }
            stream.WriteByte(_state[PlayerStateByte.State13] != 0 ? State13JobValue() : (byte)0);
        }
        // CBattleArenaManager::WriteToStream, without an arena CFlagWorldManager::WriteToStream (a
        // player without a map writes the flag world's "none", 0xFF).
        if (Map?.Worlds is not { } worlds)
            stream.WriteByte(0xFF);
        else if (!worlds.BattleArenas.WriteToStream(this, stream))
            worlds.FlagWorlds.WriteToStream(stream, this);
    }

    /// <summary>
    /// PC_TRIJOB_BLOCK::WriteToStream (sub_60E370): the job type and level; mode 1 adds the
    /// experience, contribution and reward.
    /// </summary>
    private void WriteTrijob(ByteStream stream, int nMode)
    {
        if (Trijob == null)
        {
            Diagnostics.AssertFail("PC_TRIJOB_BLOCK::WriteToStream: no trijob");
            stream.WriteByte(0).WriteByte(0);
            if (nMode == 1)
                stream.WriteDword(0).WriteDword(0).WriteDword(0);
            return;
        }
        stream.WriteByte(Trijob.JobType).WriteByte(Trijob.Level);
        if (nMode == 1)
            stream.WriteDword(unchecked((uint)Trijob.Exp)).WriteDword(unchecked((uint)Trijob.Contribution))
                  .WriteDword(unchecked((uint)Trijob.Reward));
    }

    /// <summary>
    /// CWhisperManager::Write (sub_435EB0): the count of the names (empty ones included), then the
    /// names that are not empty. The names are kept in order and once each (the original's set).
    /// </summary>
    private void WriteBlockedWhisperers(ByteStream stream)
    {
        stream.WriteByte(unchecked((byte)BlockedWhisperers.Count));
        foreach (string name in BlockedWhisperers)
        {
            if (name.Length != 0)
                stream.WriteString(name);
        }
    }

    /// <summary>
    /// The names the player blocks from whispering (CWhisperManager +0x1FC0, m_setName): the loaded
    /// <c>_BlockedWhispererEntity</c> rows, in ordinal order, once each (AddLoadedName).
    /// </summary>
    public SortedSet<string> BlockedWhisperers { get; } = new(StringComparer.Ordinal);

    /// <summary>+0x2300: the DWORD of 0x6903, kept over a server move; 1 sends the level ups to the shard manager (0x6904).</summary>
    public uint BillingExtra { get; set; }

    /// <summary>
    /// The place of the record (LatestRegion, PosX/Y/Z), its cell resolved when the player enters
    /// the world.
    /// </summary>
    public NavPlace RecordPlace => new()
    {
        Region = new RegionId(unchecked((ushort)Record.LatestRegion)),
        Position = new Vector3(Record.PosX, Record.PosY, Record.PosZ),
    };

    /// <summary>The world of the record (WorldID).</summary>
    public ushort RecordWorldID => unchecked((ushort)Record.WorldID);

    /// <summary>
    /// CGObjPC::PrepareWorldEntry: the angle the player enters the world with (the direction of
    /// PostInitialize; the record keeps none).
    /// </summary>
    public float PrepareWorldEntry() => Angle;

    /// <summary>The answer opcodes and errors of <see cref="OnCmd"/>.</summary>
    private const ushort MsgStorageAck = 0xB034, MsgWorldSelectAck = 0xB045, MsgNpcTalkAck = 0xB046, MsgCosCommandAck = 0xB0C5;

    /// <summary>
    /// CGObjPC::OnCmd (slot 358, 0x4ECBC0): a packet refused by the message filter, or sent while a
    /// database job holds the player. 0x7034 / 0x7045 / 0x7046 are refused (0xB034 0x181D, 0xB045
    /// 0x6006, 0xB046 0x1C0B), 0x70C5 kinds 2 / 8 get 0xB0C5 {2, kind, 0x3009 / 0x4414, ID[, value]},
    /// 0x7158 is the client configuration. Other packets are ignored (the caller skips the rest).
    /// </summary>
    /// <remarks>
    /// 0x7074 is refused by the auto command actor (0xB074 {3, 0x4004}). 0x70EA (not in the original,
    /// the fix of the C++ for PR #32): the event guide request is handled while a database job holds
    /// the player (state byte 4 is 1; the client sends it right after the open market select, whose
    /// job holds the player), so a new character's welcome guide bit is stored; a request the filter
    /// refused is still ignored. Without a game (the queue of a closing source) it is ignored. 0x7155
    /// {1} ends the make-stuff state (its log needs the game).
    /// </remarks>
    public void OnCmd(Msg msg, Game? game = null)
    {
        switch (msg.Opcode)
        {
            case 0x7034:
                SendError(MsgStorageAck, 0x181D);
                break;
            case 0x7045:
                SendError(MsgWorldSelectAck, 0x6006);
                break;
            case 0x7046:
                SendError(MsgNpcTalkAck, 0x1C0B);
                break;
            case AutoCommandActor.MsgRequest:
                AutoCommands.Reject(msg);
                break;
            case 0x70C5:
            {
                uint dwID = msg.ReadUInt32();
                byte byKind = msg.ReadByte();
                if (byKind is not (8 or 2))
                    break;
                Msg? answer = AllocClientMsg(MsgCosCommandAck);
                if (answer == null)
                    break;
                answer.WriteByte(2).WriteByte(byKind);
                if (byKind == 2)
                {
                    msg.ReadUInt32();
                    answer.WriteUInt16(0x3009).WriteUInt32(dwID);
                }
                else
                {
                    uint dwValue = msg.ReadUInt32();
                    answer.WriteUInt16(0x4414).WriteUInt32(dwID).WriteUInt32(dwValue);
                }
                SendClientMsg(answer);
                break;
            }
            case Commands.MakeStuffCommands.MsgMakeStuffReq:
                // The end of the make-stuff state: logged (0x8B {steps, steps done}), reset, the
                // character state 15 back to 0 and {1, 1}; another byte 0x5814.
                if (msg.ReadByte() == 1)
                {
                    uint dwValue = ((uint)(ushort)MakeStuff.Steps << 16) | (ushort)MakeStuff.StepsDone;
                    game?.Services.Log.LogItem(this, null, 0x8B, 0xFF, 0xFF, dwValue, 0, null, null, 0);
                    MakeStuff.Reset();
                    SetMakeStuffState(0);
                    if (AllocClientMsg(Items.Alchemy.MakeStuff.MsgMakeStuffAck) is { } ended)
                    {
                        ended.WriteByte(1).WriteByte(1);
                        SendClientMsg(ended);
                    }
                }
                else
                {
                    SendError(Items.Alchemy.MakeStuff.MsgMakeStuffAck, 0x5814);
                }
                break;
            case 0x7158:
                ClientConfig.OnRequest(msg);
                break;
            case 0x70EA:
                if (game != null && AsyncQueryPending)
                    OnEventGuideRequest(game, msg.ReadUInt64());
                break;
        }
    }

    /// <summary>CGObjPC::SendError (sub_4E7250): the answer {2, error WORD}.</summary>
    public void SendError(ushort wOpcode, ushort wError)
    {
        Msg? msg = AllocClientMsg(wOpcode);
        if (msg == null)
            return;
        msg.WriteByte(2).WriteUInt16(wError);
        SendClientMsg(msg);
    }

    /// <summary>
    /// CGObjMobile +m_WorldContext.m_Context40: the world and place the player moves to on the
    /// next game server (set by the server move of part 3).
    /// </summary>
    public GameWorldContext NextWorld { get; } = new();

    /// <summary>
    /// +0x2030 (m_map2030): the values a server move takes to the next game server, a DWORD and a
    /// byte by key (read back by ReadMoveState; their users come with part 3).
    /// </summary>
    public SortedDictionary<uint, (uint Value, byte Flag)> MoveValues { get; } = [];

    /// <summary>
    /// CGObjPC::WriteMoveState (slot 292, 0x4E6040) after the 0x7005 mode the lobby wrote. The base
    /// chain (CGObjMobile::WriteMoveState): for the modes 2 / 3 the next world, the mode again and
    /// for mode 3 the move with its speed mode. Then the count of <see cref="MoveValues"/> and
    /// each value and flag, <see cref="BillingExtra"/> and the buy-back list.
    /// </summary>
    public void WriteMoveState(Msg msg, byte byMode)
    {
        if (byMode is 2 or 3)
            NextWorld.Write(msg);
        msg.WriteByte(byMode);
        if (byMode == 3)
            Move.Write(msg, true);
        msg.WriteByte(unchecked((byte)MoveValues.Count));
        foreach ((uint Value, byte Flag) entry in MoveValues.Values)
            msg.WriteUInt32(entry.Value).WriteByte(entry.Flag);
        msg.WriteUInt32(BillingExtra);
        BuyBackList.Write(msg);
    }

    /// <summary>
    /// CGObjPC::ReadMoveState (slot 291, 0x4E6130) on the 0x7802 packet after the login data: the
    /// mode (CGObjMobile::ReadMoveState: mode 3 takes the move of a mover type 0 / 1 and refreshes
    /// the mover; another type asserts and keeps the move), then for modes 2 / 3 the entries of
    /// <see cref="MoveValues"/> (an existing key is kept), <see cref="BillingExtra"/> and for modes
    /// 2 / 3 the buy-back list. The mode.
    /// </summary>
    /// <remarks>
    /// The shard manager writes {1, 0} for a login (CMainProcess::OnMsg_7001) and the rest of the
    /// 0x7005 of the previous game server for a server move (EnterGameWorld).
    /// </remarks>
    public byte ReadMoveState(Msg msg, ReferenceData refData)
    {
        byte byMode = msg.ReadByte();
        if (byMode == 3)
        {
            MoveInfo move = Move;
            move.Read(msg, true);
            if (move.Type >= 2)
            {
                Diagnostics.AssertFail("CGObjMobile::ReadMoveState: move type " + move.Type);
            }
            else
            {
                Move = move;
                Movement.Refresh();
            }
        }
        bool bMoved = byMode is 2 or 3;
        if (bMoved)
        {
            byte byCount = msg.ReadByte();
            for (byte i = 0; i < byCount; ++i)
            {
                uint dwKey = msg.ReadUInt32();
                byte byFlag = msg.ReadByte();
                MoveValues.TryAdd(dwKey, (dwKey, byFlag));
            }
        }
        BillingExtra = msg.ReadUInt32();
        if (bMoved)
            BuyBackList.Read(msg, refData);
        return byMode;
    }

    /// <summary>
    /// The spawn data of the player (CGObj slot 294 with mode 2, <see cref="WriteData"/>) into the
    /// writer of the message blocks.
    /// </summary>
    public override void WriteSpawn(SpawnWriter writer)
    {
        ByteStream stream = writer.BeginStream();
        WriteData(stream, 2);
        writer.EndStream();
    }

    // -- the save ---------------------------------------------------------------------------------

    /// <summary>The parts of the save mask of <see cref="CollectSaveQueries"/> (CGObjPC::BackupDB).</summary>
    public static class SaveParts
    {
        /// <summary>The chest (the storage of the account).</summary>
        public const int Chest = 0x01;
        /// <summary>The quests.</summary>
        public const int Quests = 0x10;
        /// <summary>The items of the inventory.</summary>
        public const int Inventory = 0x40;
        /// <summary>The character record.</summary>
        public const int Record = 0x80;
        /// <summary>The timed jobs.</summary>
        public const int TimedJobs = 0x100;
        /// <summary>The position in the active instance world.</summary>
        public const int InstanceWorld = 0x200;
        /// <summary>The trijob and safe trade records.</summary>
        public const int Trijob = 0x400;
        /// <summary>The client configuration.</summary>
        public const int ClientConfig = 0x800;
        /// <summary>Every part.</summary>
        public const int All = -1;
    }

    /// <summary>
    /// CGObjPC::BackupDB (slot 320, 0x4E63F0): the UPDATE statements of the parts of
    /// <paramref name="nMask"/> (<see cref="SaveParts"/>) that changed, in order: the record (all
    /// dirty groups), the inventory items, the COS, the quests, the chest, the timed jobs, the
    /// instance world position, the trijob (and the safe trade of a trader) and the client
    /// configuration. A record without CharID asserts.
    /// </summary>
    /// <remarks>
    /// The COS part is always collected, with the mask cut to a byte, of every COS or of the one of
    /// <paramref name="dwGameID"/> (CGObjPC_COSManager::BackupDB).
    /// </remarks>
    public void CollectSaveQueries(List<string> queries, int nMask, uint dwGameID = 0)
    {
        if (Record.CharID == 0)
            Diagnostics.AssertFail("CGObjPC::BackupDB: no CharID");
        if ((nMask & SaveParts.Record) != 0)
            CollectRecordUpdate(queries);
        if ((nMask & SaveParts.Inventory) != 0)
            Inventory.CollectUpdateQueries(queries);
        CosMgr.CollectSaveQueries(queries, (byte)nMask, dwGameID);
        if ((nMask & SaveParts.Quests) != 0)
            Quests.CollectUpdateQueries(queries);
        if ((nMask & SaveParts.Chest) != 0)
            Chest.CollectUpdateQueries(queries);
        if ((nMask & SaveParts.TimedJobs) != 0)
            TimedJobMgr.CollectUpdateQueries(queries);
        if ((nMask & SaveParts.InstanceWorld) != 0)
            CollectInstanceWorldUpdate(queries);
        if ((nMask & SaveParts.Trijob) != 0)
            CollectTrijobUpdates(queries);
        if ((nMask & SaveParts.ClientConfig) != 0)
            ClientConfig.CollectUpdates(queries);
    }

    /// <summary>CGObjChar::BackupDB (0x80): the UPDATE of every dirty group of the record (none without an ID).</summary>
    private void CollectRecordUpdate(List<string> queries)
    {
        if (Record.CharID == 0)
            return;
        if (Record.BuildUpdate(out string sql, -1) == 1 && sql.Length != 0)
            queries.Add(sql);
    }

    /// <summary>
    /// PC_TRIJOB_BLOCK::CollectUpdateQueries (sub_60E240): the trijob record, and for a trader
    /// (job type 1) the safe trade record; nothing without a trijob or for a trader without safe
    /// trade.
    /// </summary>
    private void CollectTrijobUpdates(List<string> queries)
    {
        if (Trijob == null || (Trijob.JobType == 1 && SafeTrade == null))
            return;
        Trijob.BuildUpdate(out string sql, -1);
        if (sql.Length != 0)
            queries.Add(sql);
        if (Trijob.JobType == 1)
        {
            SafeTrade!.BuildUpdate(out sql, -1);
            if (sql.Length != 0)
                queries.Add(sql);
        }
    }

    /// <summary>
    /// CGObjPC::BackupData (slot 157, 0x4E64D0) before the job: a negative ExpOffset is logged and
    /// set to 0. The host then makes the save job (<see cref="CharDataSaveJob.Create"/>).
    /// </summary>
    public void PrepareBackup()
    {
        if (Record.ExpOffset >= 0)
            return;
        Diagnostics.Log(LogFlags.Warning,
            $"{Name}: ExpOffset is minus while saving char data!: ExpOffset: {Record.ExpOffset} [CurLvl: {Record.CurLevel}, MaxLvl: {Record.MaxLevel}]");
        Record.ExpOffset = 0;
    }

    /// <summary>
    /// CGObjPC::OnAsyncQueryResult (vf373, 0x4E9440) of a character data save (AQ type 3): a success
    /// is QUERY_DONE, so the job's OnUnpost frees the player again (AQ_CharDataSaver::OnUnpost: the
    /// player of the job's JID); a failure has no case of its own in OnQueryFailed: "AQ Failed! Log
    /// out!!" and the player is disconnected (4).
    /// </summary>
    /// <remarks>The save job always succeeds (its Execute logs the statements that fail).</remarks>
    public void OnAsyncQueryResult(CharDataSaveJob job, bool bSucceeded)
    {
        if (bSucceeded)
        {
            if (job.JID == JID)
                SetAsyncQueryPending(0);
            return;
        }
        Diagnostics.Log(LogFlags.Warning, "AQ Failed! Log out!! [AQType: 3]");
        Map?.Worlds.Game?.DisconnectPlayer(this, 4);
    }

    // -- entering and leaving ---------------------------------------------------------------------

    /// <summary>The message of the safe trade state of a trader (MSG_TRIJOB_STATE).</summary>
    public const ushort MsgTrijobState = 0x34D5;
    /// <summary>The message of the association icon (MSG_AP_ICON_STATUS).</summary>
    public const ushort MsgApIconStatus = 0x34E1;
    /// <summary>ASSOCIATION_MIN_LEVEL: the maximum level from which the association icon is sent.</summary>
    public const byte AssociationMinLevel = 105;

    // s_apszTempleWorld (GObjPC_MsgHandler.cpp) after INS_TEMPLE_SELK: the temple worlds.
    private static readonly string[] s_templeWorlds =
    [
        "INS_TEMPLE_SELK", "INS_TEMPLE_NEIT", "INS_TEMPLE_ANUB", "INS_TEMPLE_ISIS", "INS_TEMPLE_HARO",
        "INS_TEMPLE_SETH", "INS_TEMPLE_DEFAULT",
    ];

    /// <summary>
    /// PC_TRIJOB_BLOCK::GetSafeTradeStatus (TrijobMgr.cpp): the status of the safe trade
    /// record of a trader; otherwise logged, 0.
    /// </summary>
    private byte GetSafeTradeStatus()
    {
        if (Trijob == null)
            Diagnostics.AssertFail("PC_TRIJOB_BLOCK::GetSafeTradeStatus: no trijob");
        if (SafeTrade != null && Trijob?.JobType == 1)
            return unchecked((byte)SafeTrade.Status);
        Diagnostics.Log(LogFlags.Fatal, $"I'm Not Trader, My JID is {unchecked((int)JID)} !!!");
        return 0;
    }

    /// <summary>PC_TRIJOB_BLOCK::SetSafeTradeStatus: the status of the safe trade record of a trader; otherwise logged.</summary>
    private void SetSafeTradeStatus(byte byStatus)
    {
        if (Trijob == null)
            Diagnostics.AssertFail("PC_TRIJOB_BLOCK::SetSafeTradeStatus: no trijob");
        if (SafeTrade != null && Trijob?.JobType == 1)
        {
            SafeTrade.Status = byStatus;
            return;
        }
        Diagnostics.Log(LogFlags.Fatal, $"I'm Not Trader, My JID is {unchecked((int)JID)} !!!");
    }

    /// <summary>PC_TRIJOB_BLOCK::GetSafeTradeAbleCount (sub_60E3D0): the able count of a trader's safe trade (asserted without one), 0 for the other jobs.</summary>
    private int GetSafeTradeAbleCount()
    {
        if (Trijob == null)
            Diagnostics.AssertFail("PC_TRIJOB_BLOCK::GetSafeTradeAbleCount: no trijob");
        if (Trijob?.JobType != 1)
            return 0;
        if (SafeTrade == null)
        {
            Diagnostics.AssertFail("PC_TRIJOB_BLOCK::GetSafeTradeAbleCount: no safe trade");
            return 0;
        }
        return SafeTrade.AbleCount;
    }

    /// <summary>
    /// CGObjPC::SendTrijobState (sub_51A960), only for a trader (job type 1): 0x34D5 {status, mask}.
    /// 0x40 / 0x41 end the safe trade; 0x50 starts it and adds the able count and TRADE_SAFETY_NUM;
    /// 0x51 tells it (with the two values while it runs, else the mask 0x40); another mask ends it
    /// with 0x40 and asserts.
    /// </summary>
    public void SendTrijobState(byte byMask, ReferenceData refData)
    {
        if (Trijob is not { JobType: 1 })
            return;
        byte bySafetyNum = 0;
        if (refData.TryGetConfigInt("TRADE_SAFETY_NUM", out int nSafetyNum))
            bySafetyNum = unchecked((byte)nSafetyNum);
        else
            Diagnostics.AssertFail("CGObjPC::SendTrijobState: TRADE_SAFETY_NUM");
        Msg? msg = AllocClientMsg(MsgTrijobState);
        if (msg == null)
            return;
        const byte byEnd = 0x40;
        switch (byMask)
        {
            case 0x40:
            case 0x41:
                SetSafeTradeStatus(0);
                msg.WriteByte(GetSafeTradeStatus()).WriteByte(byMask);
                break;
            case 0x50:
            {
                SetSafeTradeStatus(1);
                byte byValue = unchecked((byte)GetSafeTradeAbleCount());
                msg.WriteByte(GetSafeTradeStatus()).WriteByte(byMask).WriteByte(byValue).WriteByte(bySafetyNum);
                break;
            }
            case 0x51:
                if (GetSafeTradeStatus() != 0)
                {
                    byte byValue = unchecked((byte)GetSafeTradeAbleCount());
                    msg.WriteByte(GetSafeTradeStatus()).WriteByte(byMask).WriteByte(byValue).WriteByte(bySafetyNum);
                }
                else
                {
                    msg.WriteByte(GetSafeTradeStatus()).WriteByte(byEnd);
                }
                break;
            default:
                SetSafeTradeStatus(0);
                msg.WriteByte(GetSafeTradeStatus()).WriteByte(byEnd);
                Diagnostics.AssertFail("CGObjPC::SendTrijobState: mask " + byMask);
                break;
        }
        SendClientMsg(msg);
    }

    /// <summary>
    /// CGObjPC::NotifyClientAPIconStatus (slot 203, 0x51ABB0): not on a teenage shard and only from
    /// MaxLevel 105: 0x34E1 {1} in a temple world (INS_TEMPLE_*, case ignored), else {0}. A world
    /// without reference asserts and sends nothing.
    /// </summary>
    /// <remarks>A quest that keeps the player's job (sub_572340 of the quest manager) sets the status too; without the quests (a test) it is not asked.</remarks>
    public void NotifyApIconStatus(bool bTeenage, ReferenceData refData, JmxVsro.GameServer.Quests.Engine.QuestManager? quests = null)
    {
        if (bTeenage || Record.MaxLevel < AssociationMinLevel)
            return;
        if (!refData.GameWorlds.TryGetValue(WorldID, out RefGameWorld? world))
        {
            Diagnostics.AssertFail("CGObjPC::NotifyClientAPIconStatus: no world reference");
            return;
        }
        byte byStatus = 0;
        foreach (string temple in s_templeWorlds)
        {
            if (string.Equals(world.WorldCodeName128, temple, StringComparison.OrdinalIgnoreCase))
            {
                byStatus = 1;
                break;
            }
        }
        if (quests != null && Quests.QuestKeepsJob(quests) == 1)
            byStatus = 1;
        if (AllocClientMsg(MsgApIconStatus) is not { } msg)
            return;
        msg.WriteByte(byStatus);
        SendClientMsg(msg);
    }

    /// <summary>
    /// The place to log in again of CGObjPC::Disconnect for reason 4 (a logout or a lost
    /// connection) of a living player: in a saved world the current region, position and world go
    /// into the record.
    /// </summary>
    /// <remarks>A dead player (life state 2) gets its return point instead (<see cref="StoreLogoutPlace(Game, byte)"/>).</remarks>
    public void StoreLogoutPlace()
    {
        if (LifeState == 2 || !IsInSavedWorld)
            return;
        StorePosition();
    }

    /// <summary>
    /// The place part of CGObjPC::Disconnect (GObjPC.cpp:2562): in a saved world (one the player can
    /// return to, layer 1) a dead player's record gets its return point (GetReturnPoint), a living
    /// player's the current place for reason 4.
    /// </summary>
    public void StoreLogoutPlace(Game game, byte byReason)
    {
        if (LifeState == 2)
        {
            if (!IsInSavedWorld)
                return;
            GetReturnPoint(game, out ushort wRegion, out Vector3 pos, out ushort wWorld);
            Record.WorldID = unchecked((short)wWorld);
            Record.LatestRegion = unchecked((short)wRegion);
            Record.PosX = pos.X;
            Record.PosY = pos.Y;
            Record.PosZ = pos.Z;
        }
        else if (byReason == 4)
        {
            StoreLogoutPlace();
        }
    }

    /// <summary>
    /// CGObjPC::SetPosition (sub_4E0410) before the player enters the world: the world context (the
    /// world, layer 1, the region and position) and the record's WorldID, LatestRegion and position.
    /// The caller backs the record up (BackupData 0x80).
    /// </summary>
    public void SetLoginPosition(Vector3 pos, ushort wRegion, ushort wWorld)
    {
        SetWorldContext(wWorld, EnterLayer, new NavPlace { Region = new RegionId(wRegion), Position = pos });
        Record.WorldID = unchecked((short)wWorld);
        Record.LatestRegion = unchecked((short)wRegion);
        Record.PosX = pos.X;
        Record.PosY = pos.Y;
        Record.PosZ = pos.Z;
    }

    /// <summary>The end of CGObjPC::Disconnect: life state 3, and a clean record gets the dirty bit 6 (its save then writes HP / MP).</summary>
    public void MarkLeaving()
    {
        SetLifeState(3);
        if (Record.Dirty == 0)
            Record.MarkDirty(6);
    }

    /// <summary>
    /// CGObjPC::Release (slot 214, 0x4DEC10) and CGObjChar::Release: the records of the player go
    /// back to their tables (<see cref="ReleaseRecords"/>), then the object is released.
    /// </summary>
    public override void Release(GameObjectIds ids, bool bClosing = false)
    {
        ReleaseRecords();
        OpenMarket.Clear();
        base.Release(ids, bClosing);
    }

    /// <summary>
    /// The records the member blocks let go in CGObjPC::Release / CGObjChar::Release, each back to
    /// its table: the items of the inventories (with their rent infos and binding options, and the
    /// items of their storages), the skills and masteries, the quests, timed jobs, static avatars,
    /// the trijob and safe trade, the instance world data, the COS, the client configuration, the
    /// chest information and the character record. Records without table are skipped.
    /// </summary>
    public void ReleaseRecords()
    {
        ReleaseItems(Inventory);
        ReleaseItems(AvatarInventory);
        ReleaseItems(Chest);
        foreach (PlayerSkills.LearnedSkill skill in Skills.Skills.Values)
            Free(skill.Record);
        foreach (PlayerSkills.Mastery mastery in Skills.Masteries.Values)
            Free(mastery.Record);
        Quests.Clear();
        Spots.Clear();
        TimedJobMgr.Clear();
        FreeAll(StaticAvatars);
        ReleaseInstanceData();
        Free(Trijob);
        Free(SafeTrade);
        // CGObjPC_COSManager::Release: the loaded data is released; the pet data belongs to the items.
        CosMgr.Release();
        ClientConfig.ReleaseRecords();
        if (ChestInfo is { } chest)
        {
            if (chest.Owner == null)
                Diagnostics.Log(LogFlags.Fatal, "Can't find ChestInfo's OwnerTable to delete(PermanentData is not NULL)!");
            Free(chest);
            ChestInfo = null;
        }
        Free(Record);
    }

    private static void Free(DBRecord? record) => record?.Owner?.FreeRecord(record);

    private static void FreeAll<T>(List<T> records) where T : DBRecord
    {
        foreach (T record in records)
            Free(record);
        records.Clear();
    }

    private static void ReleaseItems(ItemStorage storage)
    {
        foreach ((int _, InventoryItem item) in storage.Items())
        {
            if (item is StorageItem { Storage: { } inner })
                ReleaseItems(inner);
            else if (item is CosSummonerItem { Cos: { } cos })
                FreeCosData(cos);
            InstanceItem record = item.Record;
            if (record.Owner == null)
                continue;
            record.ReleaseRentInfo();
            record.ReleaseBindingOptions();
            Free(record);
        }
    }

    /// <summary>CharData::Release of a COS: its items, timed jobs and record go back to their tables.</summary>
    internal static void FreeCosData(CosData cos)
    {
        foreach (InstanceItem item in cos.Items)
            Free(item);
        FreeAll(cos.TimedJobs);
        Free(cos.Record);
    }

    /// <summary>
    /// IsSavedWorld (GObjPC.cpp): the world is one the player may return to and the layer is 1;
    /// there the record follows the position.
    /// </summary>
    public bool IsInSavedWorld => Map is { } map && map.Worlds.CanReturnTo(WorldID) && LayerID == EnterLayer;

    /// <summary>
    /// CGObjPC::SetRegionLink (slot 299, 0x4E6F60): when the player leaves a block (moves to
    /// another, or leaves the world) in a saved world, the region, position and world go into the
    /// record (LatestRegion, PosX/Y/Z, WorldID).
    /// </summary>
    /// <remarks>
    /// <see cref="SetRegion"/> stores them too when the region changes.
    /// </remarks>
    protected override void OnBlockLinkChanging(MessageBlock? to)
    {
        if (Block == null || !IsInSavedWorld)
            return;
        StorePosition();
    }

    /// <summary>
    /// CGObjPC::SetRegion (slot 235, 0x4E6FE0): the region; in a saved world the region, position
    /// and world go into the record. A player that had a region is saved (0x80); then 0x3809 with
    /// the new region's climate time.
    /// </summary>
    protected override void SetRegion(JmxVsro.GameServer.World.Region region)
    {
        JmxVsro.GameServer.World.Region? old = Region;
        base.SetRegion(region);
        if (IsInSavedWorld)
            StorePosition();
        if (old != null)
            Map?.Worlds.Game?.BackupPlayer(this, SaveParts.Record);
        if (AllocClientMsg(JmxVsro.GameServer.World.Region.MsgRegionTime) is { } msg)
        {
            msg.WriteUInt16(region.Time);
            SendClientMsg(msg);
        }
    }

    /// <summary>
    /// The inactive region branch of CGObj::UpdatePlace (sub_4858E0): the player walked into a
    /// region of another game server and moves there in its own world and layer
    /// (<see cref="Game.MovePlayer"/>, mode 3: a direct move; the server of the region must run).
    /// </summary>
    protected override void MoveToOtherServer(ushort wRegionID, Vector3 position) =>
        Map?.Worlds.Game?.MovePlayer(this, WorldID, LayerID, wRegionID, position, 3);

    /// <summary>sub_4F9920 / sub_4F9850 / sub_4F9950: the region, position and world into the record.</summary>
    private void StorePosition()
    {
        Record.LatestRegion = unchecked((short)Place.Region.Value);
        Record.PosX = Place.Position.X;
        Record.PosY = Place.Position.Y;
        Record.PosZ = Place.Position.Z;
        Record.WorldID = unchecked((short)WorldID);
    }
}
