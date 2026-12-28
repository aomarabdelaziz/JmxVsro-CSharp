using System.Globalization;
using JmxVsro.BSLib.DB;
using JmxVsro.BSNet;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Social.Guilds;
using JmxVsro.GameServer.Util;
using JmxVsro.GameServer.World;
using JmxVsro.GameServer.World.Siege;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;
using JmxVsro.ServerCommon.Util;

namespace JmxVsro.GameServer.Objects.Siege;

/// <summary>
/// CGObjSiegeStruct (GObjSiegeStruct.cpp; TypeID 1-2-5, GObjPool_New1_2_5): a structure of a
/// fortress (the heart 1, the towers 2, the gates 3, the command posts 5, the barricades 6, ...)
/// at the event zone of its spot (RefEventStructID). Its record is the
/// <see cref="InstanceSiegeFortressStruct"/> row (HP, State, OwnerGuildID).
/// </summary>
/// <remarks>
/// The NPC base keeps a <see cref="InstanceCOS"/>: the structure gets a shadow one for its
/// reference (RefCharID = RefObjID) and reads its HP from the siege record (the original's
/// GetCurHP is the record's GetHP). The fortress manager is reached through the game the slots
/// get (the original's singleton).
/// </remarks>
public sealed class SiegeStructObject : NpcObject
{
    // The source file the CLAMP log of CalcRepair names.
    private const string SourceFile = "D:\\WORK2005\\Source\\SilkroadOnline\\Server\\SR_GameServer\\GObjSiegeStruct.cpp";

    private bool _saveDue;

    /// <summary>A structure of the siege record, with the shadow NPC record of its reference.</summary>
    public SiegeStructObject(InstanceSiegeFortressStruct record, InstanceCOS shadow) : base(shadow) => StructRecord = record;

    /// <summary>m_pRecord: the _SiegeFortressStruct row of the structure.</summary>
    public InstanceSiegeFortressStruct StructRecord { get; }

    /// <summary>m_nSavedHP: the HP of the last save (the HP after the initialisation).</summary>
    public int SavedHP { get; private set; }
    /// <summary>m_nPendingGold: the gold of a repair, taken when its save is done.</summary>
    public int PendingGold { get; internal set; }

    /// <inheritdoc/>
    public override int CurHP => StructRecord.GetHP();
    /// <inheritdoc/>
    public override int CurMP => StructRecord.GetMP();
    /// <inheritdoc/>
    protected override void StoreHP(int nHP) => StructRecord.SetHP(nHP);
    /// <inheritdoc/>
    protected override void StoreMP(int nMP) => StructRecord.SetMP(nMP);

    /// <summary>CGObjSiegeStruct::vf400 (0x4CED10): the record's FortressID (it hides
    /// CGObj::m_dwFortressID, which the structure's slot 400 never reads).</summary>
    public new uint FortressID => unchecked((uint)StructRecord.FortressID);
    /// <summary>CGObjSiegeStruct::vf401 (0x4CED20): the record's OwnerGuildID.</summary>
    public uint OwnerGuildID => unchecked((uint)StructRecord.OwnerGuildID);
    /// <summary>CGObjSiegeStruct::vf402 (0x4CED30): the record's RefEventStructID (the spot).</summary>
    public uint RefEventStructID => unchecked((uint)StructRecord.RefEventStructID);
    /// <summary>CGObjSiegeStruct::vf403 (0x4CED40): the record's RefObjID.</summary>
    public uint RecordRefObjID => unchecked((uint)StructRecord.RefObjID);
    /// <summary>CGObjSiegeStruct::vf405 (0x4CED50): the record's State.</summary>
    public ushort State => unchecked((ushort)StructRecord.State);
    /// <summary>CGObjSiegeStruct::vf406 (0x4CED60): the record's MakeDate.</summary>
    public DBTimestamp MakeDate => StructRecord.MakeDate;

    /// <summary>The code name of the reference (slot 58).</summary>
    public string CodeName => Ref?.CodeName128 ?? string.Empty;

    /// <summary>CGObjSiegeStruct::vf54 (0x4CECD0): bit 6 of the reference's flags.</summary>
    public bool CanRepair => ((uint)(Record.RefObj?.Flags ?? 0) >> 6 & 1) != 0;
    /// <summary>CGObjSiegeStruct::vf55 (0x4CECF0): bit 7 of the reference's flags.</summary>
    public bool CanRevive => ((uint)(Record.RefObj?.Flags ?? 0) >> 7 & 1) != 0;

    /// <summary>
    /// CGObjSiegeStruct::vf212 (0x4CEF60): the NPC's initialisation, the parameters of the
    /// reference (sub_4CEFE0 with 1, <see cref="NpcObject.LoadRefParams"/>), the post initialisation,
    /// then the saved HP.
    /// </summary>
    /// <remarks>The original learns the default skills a second time here; the spawn's tactics attach learns them (Game.AttachTactics).</remarks>
    public override bool Initialize(GameMap map, uint dwGameID, ushort wWorldID, ushort wLayerID)
    {
        if (!base.Initialize(map, dwGameID, wWorldID, wLayerID))
            return false;
        LoadRefParams(1);
        PostInitialize();
        SavedHP = CurHP;
        return true;
    }

    /// <summary>CGObjSiegeStruct::vf362 (nullsub 0x66B100): no regeneration.</summary>
    protected override void RegenerateHPMP()
    {
    }

    /// <summary>CGObjSiegeStruct::vf356 (0x677A00): 1.</summary>
    public override bool IsEnemyDefault(CharacterObject? target, byte byFilter) => true;

    /// <summary>CGObjSiegeStruct::vf394: 1.</summary>
    public override bool CheckAttackableDefault(CharacterObject? target, int nFlags, out ushort wError)
    {
        wError = 0;
        return true;
    }

    /// <summary>
    /// CGObjSiegeStruct::vf294 (0x4CF540): the record (RefObjID, HP), the RefEventStructID, the
    /// state, the state chain, the NPC part (flags, name, interactions), then for a type 5
    /// structure the owner guild and, with an owner found, its name.
    /// </summary>
    public override void WriteData(ByteStream stream, int nMode)
    {
        if (nMode != 2)
            Diagnostics.AssertFail("CGObjSiegeStruct::WriteToStream: mode " + nMode);
        StructRecord.Write(stream, nMode);
        stream.WriteDword(RefEventStructID);
        stream.WriteWord(State);
        WriteCharState(stream, nMode);
        WriteNpcPart(stream);
        if (!IsSiegeStructOfType(5))
            return;
        stream.WriteDword(OwnerGuildID);
        if (OwnerGuildID != 0 && Guilds?.FindGuild(OwnerGuildID) is { } guild)
            stream.WriteString(guild.Name);
    }

    /// <summary>
    /// The guild manager of the game (the original's singleton), for the owner guild's name of the
    /// spawn data, which is written without a game. Set by the spawn.
    /// </summary>
    internal GuildManager? Guilds { get; set; }

    /// <summary>
    /// CGObjSiegeStruct::vf313 (0x4CFB60): after the character's vital change, a change of 500 HP
    /// or more from the saved HP saves the structure (types 5 / 6 only while alive) and keeps the
    /// HP as saved.
    /// </summary>
    /// <remarks>
    /// Deviation: the save (CSiegeFortressMgr::SaveStruct) needs the game: it is posted at the
    /// structure's next update (<see cref="Update"/>).
    /// </remarks>
    public override byte SendVitalChange()
    {
        byte bySent = base.SendVitalChange();
        if (bySent == 0)
            return bySent;
        if (Math.Abs(SavedHP - CurHP) < 500)
            return bySent;
        if (IsSiegeStructOfType(6) || IsSiegeStructOfType(5))
        {
            if (CurHP <= 0)
                return bySent;
        }
        _saveDue = true;
        SavedHP = CurHP;
        return bySent;
    }

    /// <inheritdoc/>
    /// <remarks>A save of <see cref="SendVitalChange"/> is posted after the update.</remarks>
    public override void Update(float fElapsed, Game? game = null)
    {
        base.Update(fElapsed, game);
        if (_saveDue && game != null)
        {
            _saveDue = false;
            game.Siege.SaveStruct(FortressID, RefEventStructID);
        }
    }

    /// <summary>CGObjSiegeStruct::vf370 (0x4CFFD0): the relations reset (CGObjRelationMgr::Reset).</summary>
    /// <remarks>A structure has no own relations: Release detaches the observers as Reset does.</remarks>
    public void ReleaseRelations() => Relations.Release();

    /// <summary>
    /// CGObjSiegeStruct::vf404 (0x4CF860): a forced change and the type 6 structures take the
    /// state as it is; type 5 only sends it; the others add bits (type 3 also clears them with 0,
    /// and resets its relations when the first bit comes). True when the state was sent.
    /// </summary>
    public bool SetState(Game game, ushort wState, bool bForce)
    {
        if (bForce || IsSiegeStructOfType(6))
        {
            StructRecord.State = unchecked((short)wState);
            SendState(game);
            return true;
        }
        if (IsSiegeStructOfType(5))
        {
            SendState(game);
            return true;
        }
        if (IsSiegeStructOfType(3) && wState != 0 && State == 0)
            ReleaseRelations();
        if (wState != 0 && (wState & State) == 0)
        {
            StructRecord.State = unchecked((short)(State | wState));
            SendState(game);
            return true;
        }
        if (IsSiegeStructOfType(3) && wState == 0 && State != 0)
        {
            StructRecord.State = 0;
            SendState(game);
            return true;
        }
        return false;
    }

    /// <summary>
    /// CGObjSiegeStruct::vf410 (0x4CF9A0): 0x385F {11, FortressID, game ID, RefEventStructID, WORD
    /// state, [type 5: the owner guild's name when found]} to the players of the structure's world
    /// and layer (CGameWorldMgr::SendToWorldLayer).
    /// </summary>
    public void SendState(Game game)
    {
        Msg msg = new(SiegeFortress.MsgSiegeNotify);
        msg.WriteByte(11);
        msg.WriteUInt32(FortressID);
        msg.WriteUInt32(GameID);
        msg.WriteUInt32(RefEventStructID);
        msg.WriteUInt16(State);
        if (IsSiegeStructOfType(5) && game.Guilds.FindGuild(OwnerGuildID) is { } guild)
            msg.WriteString(guild.Name);
        game.Worlds.SendToWorldLayer(game, WorldID | (uint)LayerID << 16, msg);
    }

    /// <summary>CGObjSiegeStruct::vf407 (0x4CFFB0): Except_3 of the reference (asserted, 0 without one).</summary>
    public int GetRefExcept3()
    {
        if (Record.RefObj is not RefObjChar refChar)
        {
            Diagnostics.AssertFail("CGObjSiegeStruct::GetRefExcept3: no reference");
            return 0;
        }
        return refChar.Except[2];
    }

    /// <summary>CGObjSiegeStruct::vf408 (0x4CFC40): "DELETE FROM _SiegeFortressStruct WHERE RefEventStructID=%d AND RefObjID=%d".</summary>
    public string BuildDeleteQuery() => string.Create(CultureInfo.InvariantCulture,
        $"DELETE FROM _SiegeFortressStruct WHERE RefEventStructID={unchecked((int)RefEventStructID)} AND RefObjID={(Ref?.ID ?? 0)}");

    /// <summary>sub_4CFCE0 (slot 409): CDBRecord::BuildUpdate of the record with every group; null when it fails.</summary>
    public string? BuildUpdateQuery() => StructRecord.BuildUpdate(out string sql, -1) != 0 ? sql : null;

    /// <summary>sub_4CFD00 (TakePendingGold): the pending gold is taken from the character (reason 0x28); false without one.</summary>
    public bool TakePendingGold(Game game, PlayerCharacter? pc)
    {
        if (PendingGold == 0 || pc == null)
            return false;
        pc.OffsetGold(game.Services.Log, -PendingGold, 0x28, 1, 0);
        PendingGold = 0;
        return true;
    }

    /// <summary>
    /// sub_4CFD50 (CalcRepair): the cost of the missing HP. No gold 0x2830; full HP 0x2831; the cost
    /// per HP is CostRepair over the max HP (1 .. 1e38), the gold may cover at most 4000000 HP (else
    /// 0x2830 when it covers less than the missing HP); the cost is at most 100000000. A structure
    /// at 0 HP counts as 1 HP and gets one HP more, clamped to 1 .. max HP ("CLAMP() ==> ..." with
    /// line 419 when the max HP is below 1).
    /// </summary>
    public uint CalcRepair(long nGold, out int nHP, out ushort wError)
    {
        nHP = 0;
        wError = 0;
        if (nGold <= 0)
        {
            wError = 0x2830;
            return 0;
        }
        bool bWasDead = false;
        int nCurHP = CurHP;
        if (nCurHP == 0)
        {
            nCurHP = 1;
            bWasDead = true;
        }
        int nMissing = MaxHP - nCurHP;
        if (nMissing <= 0)
        {
            nHP = 0;
            wError = 0x2831;
            return 0;
        }
        if (Record.RefObj == null)
            Diagnostics.AssertFail("CGObjSiegeStruct::CalcRepair: no reference");
        float fCost = unchecked((uint)(Record.RefObj?.CostRepair ?? 0));
        float fCostPerHP = (float)(fCost / (double)MaxHP);
        if (fCostPerHP < 1.0f)
            fCostPerHP = 1.0f;
        else if (fCostPerHP >= 1.0e38f)
            fCostPerHP = 1.0e38f;
        long nMaxHP = (long)(nGold / (double)fCostPerHP);
        if (nMaxHP < 0)
            nMaxHP = 0;
        else if (nMaxHP >= 4000000)
            nMaxHP = 4000000;
        if (nMissing > nMaxHP)
        {
            wError = 0x2830;
            return 0;
        }
        nHP = nMissing;
        uint dwCost = unchecked((uint)(long)(fCostPerHP * (double)nMissing));
        if (dwCost >= 100000000)
            dwCost = 100000000;
        if (bWasDead)
        {
            if (nCurHP != 1)
                Diagnostics.AssertFail("CGObjSiegeStruct::CalcRepair: dead HP");
            ++nHP;
            if (MaxHP < 1)
            {
                Diagnostics.Log(0x2000001, string.Create(CultureInfo.InvariantCulture,
                    $"CLAMP() ==> min({1.0:F3}) exceeded max({(double)MaxHP:F3}) value), File: {SourceFile}, Line: {419}"));
                nHP = 1;
            }
            else if (nHP < 1)
            {
                nHP = 1;
                return dwCost;
            }
            if (nHP >= MaxHP)
                nHP = MaxHP;
        }
        return dwCost;
    }

    /// <summary>
    /// CGObjSiegeStruct::vf306 (0x52A0A0): a structure not dead: type 6 gets state 1 and is
    /// removed (CSiegeFortressMgr::Sub634F60), the others get state 1 (type 3: 3) and a type 5 is
    /// replaced (Sub634FD0), else saved (SaveStruct); then the command source gets event 0 and the
    /// actions stop. The structure keeps its life state.
    /// </summary>
    public override void DieDefault(Game game)
    {
        if (LifeState == 2)
            return;
        if (IsSiegeStructOfType(6))
        {
            SetState(game, 1, false);
            game.Siege.Sub634F60(FortressID, RefEventStructID);
        }
        else
        {
            DestroyedOther(game);
        }
        Stop(game);
    }

    /// <summary>CGObjSiegeStruct::vf307 (0x52D2B0): as <see cref="DieDefault"/>; a type 6 structure already in state 1 is left alone.</summary>
    public override void DieInSiege(Game game)
    {
        if (LifeState == 2)
            return;
        if (IsSiegeStructOfType(6))
        {
            if (State == 1)
                return;
            SetState(game, 1, false);
            game.Siege.Sub634F60(FortressID, RefEventStructID);
        }
        else
        {
            DestroyedOther(game);
        }
        Stop(game);
    }

    // SiegeStructDestroyedOther (GObjPC_2.cpp): state 1 (type 3: 3), then the replacement of a
    // type 5 (Sub634FD0) or the save of the others (SaveStruct).
    private void DestroyedOther(Game game)
    {
        SetState(game, IsSiegeStructOfType(3) ? (ushort)3 : (ushort)1, false);
        if (IsSiegeStructOfType(5))
            game.Siege.Sub634FD0(FortressID, RefEventStructID);
        else
            game.Siege.SaveStruct(FortressID, RefEventStructID);
    }

    // SiegeStructStop: event 0 of the command source, then the actions stop.
    private void Stop(Game game)
    {
        OnCommandEvent(0, 0, 0);
        game.SkillEngine.StopActions(this, 0);
    }

    /// <summary>
    /// CGObjSiegeStruct::vf317 / vf318 (0x52D920): in a siege world only a player's basic attack
    /// hurts (its last skill is the basic attack), and a type 1 structure (the heart) adds the
    /// damage to the attacker guild's stone state (CSiegeFortressMgr::Sub6352C0). Slot 317 is the
    /// NPC's.
    /// </summary>
    protected internal override void TakeDamageDefault(Game game, CharacterObject? attacker, int nDamage, int nThreat, ushort wHitKind)
    {
        if (!IsTakingSiegeDamage)
        {
            base.TakeDamageDefault(game, attacker, nDamage, nThreat, wHitKind);
            return;
        }
        if (attacker is not PlayerCharacter pc)
            return;
        if (pc.BasicAttackSkillID != pc.SkillBlock.LastSkillID)
            return;
        base.TakeDamageDefault(game, attacker, nDamage, nThreat, wHitKind);
        if (IsSiegeStructOfType(1))
            game.Siege.Sub6352C0(FortressID, pc, nDamage);
    }

    /// <summary>CGObjSiegeStruct::vf357 (0x52CD50): only during a siege, no siege object or structure, then CGObjChar::IsEnemyDefault.</summary>
    public bool IsEnemyInSiege(SiegeFortressManager siege, CharacterObject? target, byte byFilter)
    {
        if (!siege.IsSiegeRunning || target == null)
            return false;
        if (target.IsSiegeObject || target.IsSiegeStruct)
            return false;
        return IsEnemyCharDefault(target, byFilter);
    }

    /// <summary>
    /// CGObjSiegeStruct::vf395 (0x52C500): only during a siege (0x3043); a structure without an
    /// owner guild may be attacked by anyone (true); an unknown owner asserts (0x3042); a player in
    /// a safe body mode 0x3020, of the owner guild or its alliance 0x303C; a COS of such an owner
    /// 0x303C; else true.
    /// </summary>
    public bool CheckAttackableInSiege(SiegeFortressManager siege, CharacterObject? target, out ushort wError)
    {
        wError = 0;
        if (!siege.IsSiegeRunning)
            return Refuse(out wError, 0x3043);
        if (OwnerGuildID == 0)
            return true;
        if (siege.Game.Guilds.FindGuild(OwnerGuildID) is not { } guild)
        {
            Diagnostics.AssertFail("CGObjSiegeStruct::CheckAttackableInSiege: no owner guild");
            return Refuse(out wError, 0x3042);
        }
        if (target is PlayerCharacter pc)
        {
            if (BodyMode == 2 || pc.BodyMode is 2 or 3 or 4)
                return Refuse(out wError, 0x3020);
            if (pc.GuildID == OwnerGuildID)
                return Refuse(out wError, 0x303C);
            if (pc.AllianceID == 0)
                return true;
            if (pc.AllianceID == guild.AllianceIDChecked)
                return Refuse(out wError, 0x303C);
            return true;
        }
        if (target is Cos.CosObject cos)
        {
            PlayerCharacter? owner = cos.Owner;
            if (owner?.GuildID == OwnerGuildID)
                return Refuse(out wError, 0x303C);
            if ((owner?.AllianceID ?? 0) == 0)
                return true;
            if (owner!.AllianceID == guild.AllianceIDChecked)
                return Refuse(out wError, 0x303C);
            return true;
        }
        return true;
    }

    // CGObjChar::IsEnemyDefault (vf356 of the character, not the structure's slot).
    private bool IsEnemyCharDefault(CharacterObject target, byte byFilter) => base.IsEnemyDefault(target, byFilter);

    internal static bool Refuse(out ushort wError, ushort wValue)
    {
        wError = wValue;
        return false;
    }
}
