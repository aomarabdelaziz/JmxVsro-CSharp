using JmxVsro.BSNet;
using JmxVsro.GameServer.Ai.Tactics;
using JmxVsro.GameServer.Commands;
using JmxVsro.GameServer.Skills;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Objects.Npc;

// The AI of an NPC (GObjNPC.cpp / GObjChar_2.cpp): its command source (the tactics), its learned
// skills and the requests its tactics push (CGObjChar slots 377 .. 384 as an NPC runs them).
public abstract partial class NpcObject
{
    private readonly HashSet<uint> _learnedSkills = [];

    /// <summary>+m_pCmdSource: the tactics of the NPC (null before the spawn and after it leaves).</summary>
    public AiTactics? Tactics { get; internal set; }

    /// <summary>The skills of the NPC's skill block (CGCharSkillBlock::m_mapSkill, LearnDefaultSkills).</summary>
    public IReadOnlyCollection<uint> LearnedSkills => _learnedSkills;

    /// <summary>
    /// CGCharSkillBlock::LearnDefaultSkills (sub_59A9D0, from CGObjNPC::Initialize): the reference's
    /// DefaultSkill 1 .. 10 and the _RefObjCharExtraSkill row's 20 skills that exist.
    /// </summary>
    /// <remarks>Deviation: called by the spawn after the object entered the world (the skill table is the game's).</remarks>
    public void LearnDefaultSkills(SkillTable table, ReferenceData refData)
    {
        if (RefChar is not { } refChar)
            return;
        for (int i = 0; i < 10; ++i)
        {
            uint dwSkillID = unchecked((uint)refChar.DefaultSkill[i]);
            if (dwSkillID != 0 && table.Find(dwSkillID) != null)
                _learnedSkills.Add(dwSkillID);
        }
        if (refData.ObjCharExtraSkills.TryGetValue(refChar.ID, out RefObjCharExtraSkill? extra))
        {
            for (int i = 0; i < 20; ++i)
            {
                uint dwSkillID = unchecked((uint)extra.SkillIDs[i]);
                if (dwSkillID != 0 && table.Find(dwSkillID) != null)
                    _learnedSkills.Add(dwSkillID);
            }
        }
    }

    /// <summary>
    /// CGObjNPC::SetCmdSource: the tactics becomes the command source (asserted without a
    /// region) and starts (<see cref="AiTactics.Start"/>).
    /// </summary>
    public bool SetCommandSource(AiTactics tactics)
    {
        Tactics = tactics;
        if (Place.Region.Value == 0)
            Diagnostics.AssertFail("CGObjNPC::SetCmdSource: no region");
        tactics.Start();
        return true;
    }

    /// <summary>The command source's event (CCmdSource::OnEvent of the tactics; 0 without one).</summary>
    public override int OnCommandEvent(int nEvent, uint dwParam1, uint dwParam2) =>
        Tactics?.OnEvent(nEvent, dwParam1, dwParam2) ?? 0;

    /// <summary>
    /// The states the message filter reads (CGMsgFilter::Filter): life, motion and body mode and,
    /// as for a player, the frozen / status 14 / status 6 abnormal states; the player-only entries
    /// are not read for an NPC.
    /// </summary>
    public FilterState FilterState => new(
        _state[CharStateByte.Life], _state[CharStateByte.Motion], _state[CharStateByte.BodyMode],
        Frozen: IsFrozenState, Status14: IsStatus14State, Status6: IsStatus6State, IsPlayer: false, 0, 0, 0, 0, 0, 0);

    // ------------------------------------------------------------------------------------------
    // The requests of the tactics (the character's handler table, g_apfnCharMsgHandler)

    /// <summary>
    /// CGObjChar::OnMoveRequest (slot 377, 0x7021) of an NPC: the move (by command or destination;
    /// another type skipped); refused in the motions 8 / 0x10 / 0x12, while casting, under the
    /// abnormal states 0xC1 / 0x4000, or when the mover does not take it. The buffs of flag 1 end;
    /// 0xB021 {game ID, the move, 1, the source position} to the region; the motion of the speed
    /// mode; the tactics gets event 6.
    /// </summary>
    internal void OnMoveRequest(Game game, Msg msg)
    {
        if (Block == null)
            Diagnostics.AssertFail("CGObjChar::OnMoveRequest: no region link");
        MoveInfo move = default;
        move.Read(msg, false);
        if (move.Type is not (MoveType.ByCommand or MoveType.ByDestination))
        {
            msg.SkipRemaining();
            return;
        }
        if (MotionState is MotionStates.Casting8 or MotionStates.Casting16 or MotionStates.Changing)
            return;
        if (IsCasting)
            return;
        if ((AbnormalMask & 0xC1) != 0 || (AbnormalMask & 0x4000) != 0)
            return;
        if (!Movement.StartMove(move, LifeState))
            return;
        OnMoveStarted(move);
        game.SkillEngine.EndBuffsByFlags(this, 1, null);
        Msg answer = new(MovementCommands.MsgMoveAck);
        answer.WriteUInt32(GameID);
        Move.Write(answer, false);
        answer.WriteByte(1);
        ushort wRegion = Place.Region.Value;
        System.Numerics.Vector3 pos = Place.Position;
        answer.WriteUInt16(wRegion);
        if ((wRegion & 0x8000) != 0)
            answer.WriteInt32((int)(pos.X * 10.0)).WriteSingle(pos.Y).WriteInt32((int)(pos.Z * 10.0));
        else
            answer.WriteUInt16(unchecked((ushort)(int)(pos.X * 10.0))).WriteSingle(pos.Y).WriteUInt16(unchecked((ushort)(int)(pos.Z * 10.0)));
        SendToBlock(answer);
        LastPlace = Place;
        SetMotionState(Move.SpeedMode != 0 ? MotionStates.Running : MotionStates.Walking);
        Tactics?.OnEvent(6, 0, 0);
    }

    /// <summary>
    /// The rest of slot 301 (StartMove) after the mover took the move: nothing for an NPC; a ridden
    /// COS passes the move to its rider (CGObjCOS::StartMove).
    /// </summary>
    protected virtual void OnMoveStarted(in MoveInfo move)
    {
    }

    /// <summary>
    /// The rest of slot 302 (StopTurn) after the mover turned: nothing for an NPC; a ridden COS
    /// turns its rider too (CGObjCOS::StopTurn).
    /// </summary>
    protected virtual void OnTurnStopped(float fAngle)
    {
    }

    /// <summary>+m_LastPlace: the place of the last move (CGObjChar::SaveLastPlace).</summary>
    public NavMesh.NavPlace LastPlace { get; private set; }

    /// <summary>
    /// CGObjChar::OnMoveToPlaceRequest (slot 378, 0x7022) of an NPC: the place {region WORD, x, y,
    /// z} the tactics warps to (MoveToPlace with reason 7).
    /// </summary>
    /// <remarks>
    /// The original's message holds a raw GOBJ_PLACE (cell pointers); the tactics here writes the
    /// region and the position and the cell is resolved again (see <see cref="AiTactics.SendWarpCmd"/>).
    /// </remarks>
    internal void OnMoveToPlaceRequest(Game game, Msg msg)
    {
        ushort wRegion = msg.ReadUInt16();
        float fX = BitConverter.UInt32BitsToSingle(msg.ReadUInt32());
        float fY = BitConverter.UInt32BitsToSingle(msg.ReadUInt32());
        float fZ = BitConverter.UInt32BitsToSingle(msg.ReadUInt32());
        NavMesh.NavPlace place = new(new NavMesh.RegionId(wRegion), new System.Numerics.Vector3(fX, fY, fZ));
        game.Map.Navigation.ResolveCell(ref place);
        MoveToPlace(place, 7);
    }

    /// <summary>CGObjChar::OnStopRequest (slot 379, 0x7023) of an NPC: WORD angle; skipped while moving by destination; the stop with the notice.</summary>
    internal void OnStopRequest(Msg msg)
    {
        if (Block == null)
            Diagnostics.AssertFail("CGObjChar::OnStopRequest: no region link");
        if (Move.Type == MoveType.ByDestination)
        {
            msg.SkipRemaining();
            return;
        }
        ushort wAngle = msg.ReadUInt16();
        StopMove(MoveInfo.UnpackAngle(wAngle), true);
        msg.SkipRemaining();
    }

    /// <summary>CGObjChar::OnTurnRequest (slot 380, 0x7024) of an NPC: WORD angle; 0xB024 {game ID, angle} to the region.</summary>
    internal void OnTurnRequest(Msg msg)
    {
        if (Block == null)
            Diagnostics.AssertFail("CGObjChar::OnTurnRequest: no region link");
        if (Move.Type == MoveType.ByDestination && Movement.IsMoving)
        {
            msg.SkipRemaining();
            return;
        }
        ushort wAngle = msg.ReadUInt16();
        Movement.StopTurn(MoveInfo.UnpackAngle(wAngle));
        OnTurnStopped(MoveInfo.UnpackAngle(wAngle));
        Msg answer = new(MovementCommands.MsgTurnAck);
        answer.WriteUInt32(GameID).WriteUInt16(wAngle);
        SendToBlock(answer);
    }

    /// <summary>
    /// CGObjChar::ChangeMotion (sub_4B1480, 0x704F) of an NPC: not while casting or transformed (msch
    /// 1) or in motion 0x12; sitting (4) is a player's; 2 / 3 the speed mode (from standing or
    /// moving), 12 motion 12; then 0x30BF {game ID, 1, motion} to the region.
    /// </summary>
    internal void ChangeMotion(byte byMotion)
    {
        if (IsCasting || SkillBlock.TransformKind == 1)
            return;
        byte byCur = MotionState;
        if (byCur == MotionStates.Changing)
            return;
        if (byMotion == MotionStates.Sitting)
            return;
        if (byCur == byMotion)
            return;
        switch (byMotion)
        {
            case MotionStates.Walking:
            case MotionStates.Running:
                if (byCur is not (MotionStates.Standing or MotionStates.Walking or MotionStates.Running))
                    return;
                byte byMode = byMotion != MotionStates.Walking ? (byte)1 : (byte)0;
                Movement.SetSpeedMode(byMode);
                if (Movement.IsMoving)
                    SetMotionState(byMode != 0 ? MotionStates.Running : MotionStates.Walking);
                UpdateSpeed();
                break;
            case MotionStates.Standing:
                // Only from sitting (4), which an NPC never is.
                return;
            case MotionStates.Motion12:
                SetMotionState(MotionStates.Motion12);
                break;
            default:
                Diagnostics.AssertFail("CGObjChar::ChangeMotion: motion " + byMotion);
                return;
        }
        Msg msg = new(PlayerCharacter.MsgStateChange);
        msg.WriteUInt32(GameID).WriteByte(1).WriteByte(byMotion);
        SendToBlock(msg);
    }

    /// <summary>CGObjChar::OnEmotionRequest (slot 384, 0x7091 / the tactics' 0x3091): BYTE emotion; 0x3091 {game ID, emotion} to the region.</summary>
    internal void OnEmotionRequest(Msg msg)
    {
        byte byEmotion = msg.ReadByte();
        Msg answer = new(0x3091);
        answer.WriteUInt32(GameID).WriteByte(byEmotion);
        SendToBlock(answer);
    }
}
