using JmxVsro.GameServer.Login;
using JmxVsro.GameServer.Objects.TimedJobs;
using JmxVsro.GameServer.Util;
using JmxVsro.GameServer.World;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;
using JmxVsro.ServerCommon.Util;

namespace JmxVsro.GameServer.Objects.Cos;

/// <summary>
/// The base of the pets (CGObjCOS_Pet, GObjCOS_Pet.cpp; vftable 0xAF1A4C, 0x1E08 bytes): the
/// growth pet (<see cref="GoldPetObject"/>, TypeID 1-2-3-3) and the pick-up pet of the item mall
/// (<see cref="SilkPetObject"/>, 1-2-3-4). A pet has the name of its record, its own timed jobs
/// (<see cref="TimedJobMgr"/>), picks items up (PetObject.PickUp.cs) and uses the potions of its
/// owner's inventory (PetObject.UseItem.cs).
/// </summary>
/// <remarks>
/// The original has no pool of this class: the factory makes the gold and silk pets
/// (<see cref="Create"/>). Slot 227 (the interactions), slot 311 (OnDeath) and slot 402
/// (SendOwnerState) are empty here; the gold pet has its own 311 and 402.
/// </remarks>
public abstract partial class PetObject : CosObject
{
    /// <summary>The source file of the CLAMP lines of the pets (s_szGObjCOSPetFile).</summary>
    protected const string GObjCosPetFile = "D:\\WORK2005\\Source\\SilkroadOnline\\Server\\SR_GameServer\\GObjCOS_Pet.cpp";

    /// <summary>The log operation of a dead pet released from its owner (CGObjCOS_Pet::DieDefault).</summary>
    public const byte LogOpPetDied = 215;
    /// <summary>The release kind of a dead pet (ReleaseCOS flag 8).</summary>
    public const byte ReleaseKindDied = 8;

    /// <summary>CGObjCOS_Pet::ctor (0x4D48E0): the COS of the record; the timed job manager.</summary>
    protected PetObject(InstanceCOS record) : base(record)
    {
        TimedJobMgr = new TimedJobManagerForPet();
    }

    /// <summary>
    /// CGObjFactory::NewObject for the pets: a gold pet (TypeID 1-2-3-3, GObjPool_New1_2_3_3
    /// sub_4D5B80) or a silk pet (1-2-3-4, GObjPool_New1_2_3_4 sub_4D6DD0); null for another TypeID.
    /// </summary>
    public static PetObject? Create(ushort wTypeID, InstanceCOS record)
    {
        if (RefTypeID.Is(wTypeID, 1, 1, 2, 3, 3))
            return new GoldPetObject(record);
        if (RefTypeID.Is(wTypeID, 1, 1, 2, 3, 4))
            return new SilkPetObject(record);
        return null;
    }

    /// <summary>+1CE4 m_TimedJobMgr: the timed jobs of the pet (slot 374).</summary>
    public TimedJobManagerForPet TimedJobMgr { get; }

    /// <summary>
    /// CGObjCOS_Pet slot 227 (WriteAvailableInteractions, nullsub_2): a selected pet writes nothing
    /// after its game ID in 0xB045 (the client reads no more for a summoned COS of TypeID4 3 / 4).
    /// </summary>
    public override void WriteAvailableInteractions(Game game, PlayerCharacter player, Msg msg)
    {
    }

    /// <summary>+1CE0 m_pLevelData: the level row of the gold pet's level (null for the other pets).</summary>
    public RefLevel? LevelData { get; protected set; }

    /// <summary>CGObjCOS_Pet::GetCharName (slot 59, 0x4D4820): the name of the record.</summary>
    public string CharName => Record.CharName;

    /// <summary>CGObjCOS_Pet::GetJID (slot 2, 0x4D4A50): the JID of the owner (asserted without one; 0 then).</summary>
    public uint OwnerJID
    {
        get
        {
            if (Owner == null)
                Diagnostics.AssertFail("CGObjCOS_Pet::GetJID: no owner");
            return Owner?.JID ?? 0;
        }
    }

    /// <summary>
    /// CGObjCOS_Pet::Initialize (slot 212, 0x4D4B10): the COS's initialisation; the data's owner ID
    /// is asserted (false without one); a pet whose record is not alive (State bit 0) is dead (life
    /// state 2).
    /// </summary>
    public override bool Initialize(Game game, GameMap map, uint dwGameID, ushort wWorldID, ushort wLayerID, CosData data)
    {
        if (!base.Initialize(game, map, dwGameID, wWorldID, wLayerID, data))
            return false;
        if (data.OwnerGameID == 0)
        {
            Diagnostics.AssertFail("CGObjCOS_Pet::Initialize: no owner ID");
            return false;
        }
        if ((Record.State & 1) == 0)
            SetLifeState(2);
        return true;
    }

    /// <summary>
    /// CGObjCOS_Pet::Release (slot 214, 0x4D4A00): the COS's release, then the timed jobs are
    /// cleared.
    /// </summary>
    public override void Release(GameObjectIds ids, bool bClosing = false)
    {
        base.Release(ids, bClosing);
        TimedJobMgr.Clear();
    }

    /// <summary>
    /// CGObjCOS_Pet::WriteToStream (slot 294, 0x4D4B90). Mode 1 (the owner's 0x30C8): the game ID,
    /// the record (mode 1), the name and the inventory (mode 1). Otherwise the NPC's stream, the
    /// name only while the owner is a thief (job state 4, else empty), then for a gold pet the owner's
    /// name, job state and murder state ("Unknown", 4, 0 without an owner), for a silk pet the
    /// owner's name and job state. The owner's game ID ends it (0 without one).
    /// </summary>
    public override void WriteData(ByteStream stream, int nMode)
    {
        if (nMode == 1)
        {
            stream.WriteDword(GameID);
            Record.Write(stream, 1);
            stream.WriteString(Record.CharName);
            Inventory.Write(stream, 1);
        }
        else
        {
            // CGObjNPC::WriteToStream: the COS part of the base adds nothing for a pet.
            base.WriteData(stream, nMode);
            stream.WriteString(Owner is { JobState: 4 } ? Record.CharName : string.Empty);
            if (IsGoldPet)
            {
                string owner = "Unknown";
                byte byJobState = 4;
                byte byMurderState = 0;
                if (Owner != null)
                {
                    owner = GetOwnerName();
                    byJobState = Owner.JobState;
                    byMurderState = Owner.PKState;
                }
                stream.WriteString(owner);
                stream.WriteByte(byJobState).WriteByte(byMurderState);
            }
            else if (IsSilkPet)
            {
                string owner = "Unknown";
                byte byJobState = 4;
                if (Owner != null)
                {
                    owner = GetOwnerName();
                    byJobState = Owner.JobState;
                }
                stream.WriteString(owner);
                stream.WriteByte(byJobState);
            }
        }
        stream.WriteDword(Owner?.GameID ?? 0);
    }

    /// <summary>
    /// CGObjCOS_Pet::BackupDB (slot 320, 0x4D4A70): the COS's save statements, then with part 0x100
    /// those of the timed jobs.
    /// </summary>
    public override void CollectSaveQueries(List<string> queries, int nParts)
    {
        base.CollectSaveQueries(queries, nParts);
        if ((nParts & 0x100) != 0)
            TimedJobMgr.CollectUpdateQueries(queries);
    }

    /// <summary>
    /// CGObjCOS_Pet::OnAsyncQueryResult (slot 373, 0x4D4AB0) for a timed job insert
    /// (AQ_TimedJobForPet, type 10): succeeded, the timed job gets its record ID and the owner is
    /// free again (OnUnpost); failed, "AQ Failed! Log out!! [AQType: 10]" and the owner is cut off
    /// (4).
    /// </summary>
    public void OnTimedJobQueryResult(Game game, TimedJobInsertJob job, bool bSucceeded)
    {
        if (bSucceeded)
        {
            TimedJobMgr.OnJobInserted(job.Result, job.TimedJob);
            job.OnUnpost();
            return;
        }
        Diagnostics.Log(LogFlags.Warning, $"AQ Failed! Log out!! [AQType: {TimedJobInsertJob.QueryType}]");
        if (Owner != null)
            game.DisconnectPlayer(Owner, 4);
    }

    // The 1 s schedule of the pet (CGObjChar::Init registers OnSchedule1s for both pets).
    private float _tick1sElapsed;

    /// <summary>
    /// CGObjChar::Update (slot 211) of a pet: the NPC's update, the 1 s schedule
    /// (<see cref="OnTick1s"/>), then the part of the kind (<see cref="UpdatePet"/>: the silk
    /// pet's 30 s schedule, the gold pet's hunger).
    /// </summary>
    /// <remarks>
    /// Deviation: the original ticks its scheduler inside CGObjChar::Update before the vital change
    /// goes out; the port runs the pet's schedules after the NPC's update. Nothing runs without a
    /// game.
    /// </remarks>
    public override void Update(float fElapsed, Game? game = null)
    {
        base.Update(fElapsed, game);
        if (game == null)
            return;
        _tick1sElapsed += fElapsed;
        if (_tick1sElapsed >= 1f)
        {
            _tick1sElapsed -= 1f;
            OnTick1s(game);
        }
        UpdatePet(game, fElapsed);
    }

    /// <summary>CGObjCOS_Pet::OnTick1s (slot 364, 0x4D4A30): the timed jobs run a second.</summary>
    public void OnTick1s(Game game) => TimedJobMgr.Update(game, 1.0f);

    /// <summary>The part of the kind's update after the NPC's (the silk pet's schedule, the gold pet's hunger).</summary>
    protected virtual void UpdatePet(Game game, float fElapsed)
    {
    }

    /// <summary>
    /// CGObjCOS_Pet::DieDefault (slot 306, GObjPC_2.cpp:739, 0x529F70): the character's death; dead
    /// (life state 2); a pet with an owner is released from it (log 215 {last attacker, the pet},
    /// kind 8).
    /// </summary>
    /// <remarks>
    /// Deviation: the original logs the pet's address as the second value; the port logs its game
    /// ID. Unlike the other COS the record ID stays.
    /// </remarks>
    protected override void OnDieDefault(Game game)
    {
        SetLifeState(2);
        if (Owner != null)
            ReleaseFromOwner(game, LogOpPetDied, LastAttackerID, GameID, ReleaseKindDied);
    }

    /// <summary>CGObjCOS_Pet slot 311 (nullsub_4): the death of a pet brings nothing (the gold pet has its own).</summary>
    protected override void OnDeath(Game game, ref uint dwResult)
    {
    }
}
