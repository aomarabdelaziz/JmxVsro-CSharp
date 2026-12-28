using System.Globalization;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Social.Guilds;
using JmxVsro.GameServer.Util;
using JmxVsro.GameServer.World;
using JmxVsro.GameServer.World.Siege;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Util;

namespace JmxVsro.GameServer.Objects.Siege;

/// <summary>
/// CGObjSiegeObject (GObjSiegeObject.cpp; TypeID 1-2-4, GObjPool_New1_2_4): an object of a
/// fortress (the guards 1 / 4, the summoned objects 2 and 3 that leave after 120 s / 1200 s). Its
/// record is the <see cref="InstanceSiegeFortressObject"/> row (ID, OwnerGuildID, HP).
/// </summary>
/// <remarks>
/// As <see cref="SiegeStructObject"/>: a shadow NPC record for the reference, the HP of the siege
/// record, the fortress manager through the game of the slots.
/// </remarks>
public sealed class SiegeObject : NpcObject
{
    private bool _saveDue;

    /// <summary>An object of the siege record, with the shadow NPC record of its reference.</summary>
    public SiegeObject(InstanceSiegeFortressObject record, InstanceCOS shadow) : base(shadow) => ObjectRecord = record;

    /// <summary>m_pRecord: the _SiegeFortressObject row of the object.</summary>
    public InstanceSiegeFortressObject ObjectRecord { get; }

    /// <summary>m_nRemainTime: the milliseconds left of a type 2 (120000) / type 3 (1200000) object.</summary>
    public int RemainTime { get; private set; }

    /// <inheritdoc/>
    public override int CurHP => ObjectRecord.GetHP();
    /// <inheritdoc/>
    public override int CurMP => ObjectRecord.GetMP();
    /// <inheritdoc/>
    protected override void StoreHP(int nHP) => ObjectRecord.SetHP(nHP);
    /// <inheritdoc/>
    protected override void StoreMP(int nMP) => ObjectRecord.SetMP(nMP);

    /// <summary>CGObjSiegeObject::vf400 (0x4CCCA0): the record's ID.</summary>
    public uint SiegeObjectID => unchecked((uint)ObjectRecord.ID);
    /// <summary>CGObjSiegeObject::vf401 (0x4CCCB0): the record's FortressID (it hides
    /// CGObj::m_dwFortressID, which the object's slot 401 never reads).</summary>
    public new uint FortressID => unchecked((uint)ObjectRecord.FortressID);
    /// <summary>CGObjSiegeObject::vf402 (0x4CCCC0): the record's OwnerGuildID.</summary>
    public uint OwnerGuildID => unchecked((uint)ObjectRecord.OwnerGuildID);
    /// <summary>CGObjSiegeObject::vf404 (0x4CCD10): the record's HP.</summary>
    public int RecordHP => ObjectRecord.HP;
    /// <summary>CGObjSiegeObject::vf405 (0x4CCD20): the record's OwnerLevel.</summary>
    public byte OwnerLevel => ObjectRecord.OwnerLevel;

    /// <summary>The code name of the reference (slot 58).</summary>
    public string CodeName => Ref?.CodeName128 ?? string.Empty;

    /// <summary>
    /// The guild manager of the game (the original's singleton), for the owner guild's name of the
    /// spawn data. Set by the spawn.
    /// </summary>
    internal GuildManager? Guilds { get; set; }

    /// <summary>CGObjSiegeObject::vf403 (0x4CCCD0): the record's HP.</summary>
    public void SetRecordHP(int nHP) => ObjectRecord.HP = nHP;

    /// <summary>
    /// CGObjSiegeObject::vf212 (0x4CCF20): the NPC's initialisation, the parameters of the
    /// reference (with 1), the post initialisation; a type 2 object stays 120000 ms, a type 3 one
    /// 1200000 ms.
    /// </summary>
    /// <remarks>The original learns the default skills a second time here; the spawn's tactics attach learns them.</remarks>
    public override bool Initialize(GameMap map, uint dwGameID, ushort wWorldID, ushort wLayerID)
    {
        if (!base.Initialize(map, dwGameID, wWorldID, wLayerID))
            return false;
        LoadRefParams(1);
        PostInitialize();
        if (IsSiegeObjectOfType(2))
            RemainTime = 120000;
        else if (IsSiegeObjectOfType(3))
            RemainTime = 1200000;
        return true;
    }

    /// <summary>
    /// CGObjSiegeObject::vf211 (0x4CD320): the character's update; a type 2 / 3 object counts its
    /// time down and at 0 leaves: without an ID it logs "CGObjSiegeObject::Update, SiegeObjID is
    /// 0!!!, SetLifeState( OBJ_LIFESTATE_GONE ) has been called forcibly" and goes (life state 3),
    /// else the fortress removes it (CSiegeFortressMgr::RemoveObject).
    /// </summary>
    /// <remarks>The saves of <see cref="SendVitalChange"/> are posted after the update (the game is needed).</remarks>
    public override void Update(float fElapsed, Game? game = null)
    {
        base.Update(fElapsed, game);
        if (game != null && _saveDue)
        {
            _saveDue = false;
            game.Siege.SaveObject(FortressID, SiegeObjectID);
            SetRecordHP(CurHP);
        }
        if (!IsSiegeObjectOfType(2) && !IsSiegeObjectOfType(3))
            return;
        RemainTime = (int)(RemainTime - fElapsed * 1000.0);
        if (RemainTime > 0)
            return;
        uint dwID = SiegeObjectID;
        if (dwID == 0)
        {
            Diagnostics.Log(0x2000001, "CGObjSiegeObject::Update, SiegeObjID is 0!!!, SetLifeState( OBJ_LIFESTATE_GONE ) has been called forcibly");
            SetLifeState(3);
            return;
        }
        game?.Siege.RemoveObject(FortressID, dwID);
    }

    /// <summary>CGObjSiegeObject::vf362 (nullsub 0x66B100): no regeneration.</summary>
    protected override void RegenerateHPMP()
    {
    }

    /// <summary>CGObjSiegeObject::vf356 (0x677A00): 1.</summary>
    public override bool IsEnemyDefault(CharacterObject? target, byte byFilter) => true;

    /// <summary>CGObjSiegeObject::vf394: 1.</summary>
    public override bool CheckAttackableDefault(CharacterObject? target, int nFlags, out ushort wError)
    {
        wError = 0;
        return true;
    }

    /// <summary>
    /// CGObjSiegeObject::vf294 (0x4CCFC0): the record (RefObjID), the state chain, the NPC part,
    /// then the owner guild and its name (an unknown owner asserts and writes an empty name).
    /// </summary>
    public override void WriteData(ByteStream stream, int nMode)
    {
        if (nMode != 2)
            Diagnostics.AssertFail("CGObjSiegeObject::WriteToStream: mode " + nMode);
        ObjectRecord.Write(stream, nMode);
        WriteCharState(stream, nMode);
        WriteNpcPart(stream);
        stream.WriteDword(OwnerGuildID);
        Guild? guild = Guilds?.FindGuild(OwnerGuildID);
        if (guild == null)
            Diagnostics.AssertFail("CGObjSiegeObject::WriteToStream: no owner guild " + OwnerGuildID);
        stream.WriteString(guild?.Name ?? string.Empty);
    }

    /// <summary>
    /// CGObjSiegeObject::vf313 (0x4CD290): after the character's vital change, a record HP more
    /// than 100 from the current HP saves the object (CSiegeFortressMgr::SaveObject) and keeps it.
    /// </summary>
    /// <remarks>
    /// The original's current HP is the record's (GetCurHP is CInstanceChar::GetHP), so the test
    /// never passes there either; it is kept as it is. The save is posted at the next update.
    /// </remarks>
    public override byte SendVitalChange()
    {
        byte bySent = base.SendVitalChange();
        if (bySent == 0)
            return bySent;
        if (Math.Abs(RecordHP - CurHP) > 100)
            _saveDue = true;
        return bySent;
    }

    /// <summary>CGObjSiegeObject::vf406 (0x4CD3F0): "DELETE FROM _SiegeFortressObject WHERE [ID] = %d".</summary>
    public string BuildDeleteQuery() => string.Create(CultureInfo.InvariantCulture,
        $"DELETE FROM _SiegeFortressObject WHERE [ID] = {unchecked((int)SiegeObjectID)}");

    /// <summary>sub_4CFCE0 (slot 407): CDBRecord::BuildUpdate of the record with every group; null when it fails.</summary>
    public string? BuildUpdateQuery() => ObjectRecord.BuildUpdate(out string sql, -1) != 0 ? sql : null;

    /// <summary>CGObjSiegeObject::vf306 (0x52D260): an object not dead is removed by the fortress (RemoveObject).</summary>
    public override void DieDefault(Game game)
    {
        if (LifeState != 2)
            game.Siege.RemoveObject(FortressID, SiegeObjectID);
    }

    /// <summary>CGObjSiegeObject::vf307 (0x52D260): <see cref="DieDefault"/>.</summary>
    public override void DieInSiege(Game game) => DieDefault(game);

    /// <summary>
    /// CGObjSiegeObject::vf317 / vf318 (0x52D8B0): in a siege world a type 2 object takes from a
    /// player only the basic attack; slot 317 is the NPC's.
    /// </summary>
    protected internal override void TakeDamageDefault(Game game, CharacterObject? attacker, int nDamage, int nThreat, ushort wHitKind)
    {
        if (IsTakingSiegeDamage && attacker is PlayerCharacter pc && IsSiegeObjectOfType(2)
            && pc.BasicAttackSkillID != pc.SkillBlock.LastSkillID)
            return;
        base.TakeDamageDefault(game, attacker, nDamage, nThreat, wHitKind);
    }

    /// <summary>
    /// CGObjSiegeObject::vf357 (0x52CAF0): during a siege (after CGObjChar::IsEnemyDefault; an
    /// unknown owner asserts) the players and COS owners outside the owner guild and its alliance,
    /// the siege objects of other guilds (an unknown one is no enemy) and any other character are
    /// enemies; outside a siege (an owner needed, asserted when unknown) only players outside the
    /// owner guild and its alliance in the murderer state or of a hostile guild.
    /// </summary>
    public bool IsEnemyInSiege(SiegeFortressManager siege, CharacterObject? target, byte byFilter)
    {
        GuildManager guilds = siege.Game.Guilds;
        if (siege.IsSiegeRunning)
        {
            if (target == null || !base.IsEnemyDefault(target, byFilter))
                return false;
            if (guilds.FindGuild(OwnerGuildID) is not { } guild)
            {
                Diagnostics.AssertFail("CGObjSiegeObject::IsEnemyInSiege: no owner guild");
                return false;
            }
            if (target is PlayerCharacter pc)
            {
                if (guild.GetID() == pc.GuildID)
                    return false;
                if (guild.AllianceIDChecked == 0)
                    return true;
                return pc.AllianceID != guild.AllianceIDChecked;
            }
            if (target is Cos.CosObject cos)
            {
                PlayerCharacter? owner = cos.Owner;
                if (guild.GetID() == (owner?.GuildID ?? 0))
                    return false;
                if (guild.AllianceIDChecked == 0)
                    return true;
                return (owner?.AllianceID ?? 0) != guild.AllianceIDChecked;
            }
            if (target is SiegeObject obj)
            {
                if (guild.GetID() == obj.OwnerGuildID)
                    return false;
                if (guilds.FindGuild(obj.OwnerGuildID) is not { } other)
                    return false;
                if (guild.AllianceIDChecked == 0)
                    return true;
                return guild.AllianceIDChecked != other.AllianceIDChecked;
            }
            return true;
        }
        if (OwnerGuildID == 0)
            return false;
        if (guilds.FindGuild(OwnerGuildID) is not { } owned)
        {
            Diagnostics.AssertFail("CGObjSiegeObject::IsEnemyInSiege: no owner guild");
            return false;
        }
        if (target is not PlayerCharacter player)
            return false;
        if (owned.GetID() == player.GuildID)
            return false;
        if (owned.AllianceIDChecked != 0 && player.AllianceID == owned.AllianceIDChecked)
            return false;
        if (player.PKState == 2)
            return true;
        return owned.IsHostileGuild(player.GuildID);
    }

    /// <summary>
    /// CGObjSiegeObject::vf395 (0x52C6A0): during a siege (no owner: true; an unknown owner 0x3042)
    /// a player: safe body modes 0x3020, out of sight (but for type 2) 0x3042, the owner guild or
    /// its alliance 0x303C; a COS likewise by its owner; a siege object: type 2 0x3042, the owner
    /// guild 0x303C, an unknown guild 0x3042, the alliance 0x303C; a siege structure 0x3042; else
    /// true. Outside a siege: no owner 0x3043, an unknown owner 0x3042, a target other than a
    /// player 0x3043; the owner guild or its alliance refuse with 0x3042 (set first), a murderer or
    /// a player of a hostile guild is attackable (the error stays 0x3042), else 0x3043.
    /// </summary>
    public bool CheckAttackableInSiege(SiegeFortressManager siege, CharacterObject? target, out ushort wError)
    {
        wError = 0;
        GuildManager guilds = siege.Game.Guilds;
        if (siege.IsSiegeRunning)
        {
            if (OwnerGuildID == 0)
                return true;
            if (guilds.FindGuild(OwnerGuildID) is not { } guild)
            {
                Diagnostics.AssertFail("CGObjSiegeObject::CheckAttackableInSiege: no owner guild");
                return SiegeStructObject.Refuse(out wError, 0x3042);
            }
            if (target is PlayerCharacter pc)
            {
                if (BodyMode == 2 || pc.BodyMode is 2 or 3 or 4)
                    return SiegeStructObject.Refuse(out wError, 0x3020);
                if (!IsSiegeObjectOfType(2) && !siege.CanSee(this, pc))
                    return SiegeStructObject.Refuse(out wError, 0x3042);
                if (guild.GetID() == pc.GuildID)
                    return SiegeStructObject.Refuse(out wError, 0x303C);
                if (guild.AllianceIDChecked == 0)
                    return true;
                if (pc.AllianceID != guild.AllianceIDChecked)
                    return true;
                return SiegeStructObject.Refuse(out wError, 0x303C);
            }
            if (target is Cos.CosObject cos)
            {
                if (!IsSiegeObjectOfType(2) && !siege.CanSee(this, cos))
                    return SiegeStructObject.Refuse(out wError, 0x3042);
                PlayerCharacter? owner = cos.Owner;
                if (guild.GetID() == (owner?.GuildID ?? 0))
                    return SiegeStructObject.Refuse(out wError, 0x303C);
                if (guild.AllianceIDChecked == 0)
                    return true;
                if ((owner?.AllianceID ?? 0) != guild.AllianceIDChecked)
                    return true;
                return SiegeStructObject.Refuse(out wError, 0x303C);
            }
            if (target is SiegeObject obj)
            {
                if (obj.IsSiegeObjectOfType(2))
                    return SiegeStructObject.Refuse(out wError, 0x3042);
                if (guild.GetID() == obj.OwnerGuildID)
                    return SiegeStructObject.Refuse(out wError, 0x303C);
                if (guilds.FindGuild(obj.OwnerGuildID) is not { } other)
                {
                    Diagnostics.AssertFail("CGObjSiegeObject::CheckAttackableInSiege: no target guild");
                    return SiegeStructObject.Refuse(out wError, 0x3042);
                }
                if (guild.AllianceIDChecked == 0)
                    return true;
                if (guild.AllianceIDChecked != other.AllianceIDChecked)
                    return true;
                return SiegeStructObject.Refuse(out wError, 0x303C);
            }
            if (target?.IsSiegeStruct == true)
                return SiegeStructObject.Refuse(out wError, 0x3042);
            return true;
        }
        if (OwnerGuildID == 0)
            return SiegeStructObject.Refuse(out wError, 0x3043);
        if (guilds.FindGuild(OwnerGuildID) is not { } owned)
        {
            Diagnostics.AssertFail("CGObjSiegeObject::CheckAttackableInSiege: no owner guild");
            return SiegeStructObject.Refuse(out wError, 0x3042);
        }
        if (target is not PlayerCharacter player)
            return SiegeStructObject.Refuse(out wError, 0x3043);
        wError = 0x3042;
        if (owned.GetID() == player.GuildID)
            return false;
        if (owned.AllianceIDChecked != 0 && player.AllianceID == owned.AllianceIDChecked)
            return false;
        if (player.PKState == 2)
            return true;
        if (owned.IsHostileGuild(player.GuildID))
            return true;
        return SiegeStructObject.Refuse(out wError, 0x3043);
    }
}
