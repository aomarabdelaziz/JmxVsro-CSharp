using System.Numerics;
using JmxVsro.BSNet;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.World.Siege;

/// <summary>
/// CGameWorld_Siege (GameWorld_Siege.cpp, ctor 0x600C60): the world of a fortress (INS_FORT_*).
/// It keeps its fortress (slot 59 / 60), six timers (+0x50), +84 (1: the war has not started
/// in the world; slot 41), +88 (the seconds left of the 300 s war start; slot 42) and +8C (the
/// seconds left of the 180 s heart break; slot 45).
/// </summary>
/// <remarks>
/// The world update (vf16, <see cref="Update"/>) runs from CGameWorldMgr::Update every 300 ms.
/// </remarks>
public sealed class SiegeGameWorld(RefGameWorld refWorld) : GameWorld(refWorld, GameWorldKind.Siege)
{
    // +50 m_aTimer[6]: set flag and start tick.
    private readonly bool[] _timerSet = new bool[6];
    private readonly uint[] _timerTick = new uint[6];

    /// <summary>+80 m_pFortress: the fortress of the world (slot 59 sets it, slot 60 reads it).</summary>
    public SiegeFortress? Fortress { get; private set; }
    /// <summary>+84 m_dw84 (slot 41): 1 while the war of the world has not started (the ctor's 1).</summary>
    public uint Dw84 { get; private set; } = 1;
    /// <summary>+88 m_dw88 (slot 42): the seconds left of the 300 s war start.</summary>
    public uint Dw88 { get; private set; }
    /// <summary>+8C m_dw8C (slot 45): the seconds left of the 180 s heart break.</summary>
    public uint Dw8C { get; private set; }

    /// <summary>Whether a timer (0 .. 5) is set (tests).</summary>
    public bool IsTimerSet(int nTimer) => _timerSet[nTimer];

    /// <summary>CGameWorld_Siege::vf59 (SetFortress).</summary>
    public void SetFortress(SiegeFortress? fortress) => Fortress = fortress;

    /// <summary>GetTickCount_wrap_7 (0x600D70, ResetTimers): every timer cleared, timer 0 set at now.</summary>
    public void ResetTimers(uint dwTick)
    {
        Array.Clear(_timerSet);
        Array.Clear(_timerTick);
        _timerSet[0] = true;
        _timerTick[0] = dwTick;
    }

    /// <summary>CGameWorld_Siege::vf28 (GetEntryUntouchableTime): 11 s.</summary>
    public override float EntryUntouchableTime => 11.0f;

    /// <summary>CGameWorld_Siege::vf31 (0x5ECFD0, IsSiegeWorld): 1.</summary>
    public static int Slot31 => 1;

    /// <summary>CGameWorld_Siege::vf32: the FortressID of the fortress, 0 without one.</summary>
    public uint FortressID => Fortress?.FortressID ?? 0;

    /// <summary>
    /// CGameWorld_Siege::vf10 (CGameWorldMgr::Sub5F7400): the kinds 0 / 1 (slots 11 / 12 of the
    /// world, nothing in the siege world's table), 2 slot 55, 3 slot 56, 4 slot 57, 5 slot 58;
    /// another kind asserts. The world ID is asserted to be the world's.
    /// </summary>
    public int Slot10(Game game, ushort wWorldID, short nKind)
    {
        if (wWorldID != ID)
            Diagnostics.AssertFail("CGameWorld_Siege::vf10: world " + wWorldID);
        switch (nKind)
        {
            case 0:
            case 1:
                // CGameWorld::vf11 / vf12: nothing of the siege world.
                return 0;
            case 2:
                return Slot61(game, 0);
            case 3:
                return Slot61(game, 2);
            case 4:
                return Slot57(game);
            case 5:
                return Slot61(game, 1);
            default:
                Diagnostics.AssertFail("CGameWorld_Siege::vf10: kind " + nKind);
                return 0;
        }
    }

    /// <summary>
    /// CGameWorld_Siege::vf57: +8C 180, timer 5 at now, and 0x385F {10, FortressID} to the players
    /// of layer 1.
    /// </summary>
    public int Slot57(Game game)
    {
        Dw8C = 180;
        _timerSet[5] = true;
        _timerTick[5] = game.TickCount;
        Msg msg = new(SiegeFortress.MsgSiegeNotify);
        msg.WriteByte(10);
        msg.WriteUInt32(Fortress?.FortressID ?? 0);
        return SendToLayer(game, 1, msg);
    }

    /// <summary>
    /// CGameWorld_Siege::vf61: kind 0 timer 1 (the war players' update after 5 s), kind 1 timer 3
    /// (the 300 s war start) and StartSiege, kind 2 timer 2 (the end of the war at the next
    /// update); another kind asserts. 1.
    /// </summary>
    public int Slot61(Game game, uint dwKind)
    {
        switch (dwKind)
        {
            case 0:
                _timerTick[1] = game.TickCount;
                _timerSet[1] = true;
                return 1;
            case 1:
                _timerSet[3] = true;
                _timerTick[3] = game.TickCount;
                StartSiege(game);
                return 1;
            case 2:
                _timerTick[2] = game.TickCount;
                _timerSet[2] = true;
                return 1;
            default:
                Diagnostics.AssertFail("CGameWorld_Siege::vf61: kind " + dwKind);
                return 1;
        }
    }

    /// <summary>
    /// sub_601400 (StartSiege): +84 0 and +88 300 (layer 1 and the fortress asserted); each war
    /// guild gets its fortress guild info in world / layer 1 / 1
    /// (<see cref="GameWorldManager.SendFortressGuildInfo"/>).
    /// </summary>
    /// <remarks>
    /// A player of a war guild in layer 1 goes (mode 2) to world / layer 1 / 1 at the fortress point
    /// of mode 1 value 1 of the fortress (<see cref="SiegeFortressManager.PickFortressStruct"/>; the
    /// point's world is not used; a missing point asserts and the player stays); another player
    /// gets the fortress guild info and the fortress info B
    /// (<see cref="PlayerCharacter.SendFortressGuildInfo"/>, <see cref="PlayerCharacter.SendFortressInfoB"/>).
    /// </remarks>
    public int StartSiege(Game game)
    {
        if (GetLayer(1) is not { } layer || Fortress is not { } fortress)
        {
            Diagnostics.AssertFail("CGameWorld_Siege::StartSiege: no layer 1 / fortress");
            return 0;
        }
        Dw84 = 0;
        Dw88 = 300;
        foreach (uint dwGuildID in fortress.WarGuilds)
            game.Worlds.SendFortressGuildInfo(game, 0x10001, dwGuildID);
        foreach (PlayerObject obj in layer.Users.Values.ToArray())
        {
            if (obj is not PlayerCharacter pc)
                continue;
            if (!fortress.WarGuilds.Contains(pc.GuildID))
            {
                pc.SendFortressGuildInfo(game);
                pc.SendFortressInfoB(game, FortressID);
                continue;
            }
            if (SiegeFortressManager.PickFortressStruct(game.Services.RefData, 1, 1, FortressID) is not { } point)
            {
                Diagnostics.AssertFail("CGameWorld_Siege::StartSiege: no point");
                continue;
            }
            GetTeleportPoint(point, out _, out ushort wRegion, out Vector3 pos);
            game.MovePlayer(pc, 1, 1, wRegion, pos, 2);
        }
        return 1;
    }

    /// <summary>
    /// CGameWorld_Siege::vf39 / vf40 (CountWarPlayers): the players of layer 1 in a war guild of the
    /// fortress, and the object count of the layer; -1 (asserted) without layer 1 or fortress.
    /// </summary>
    public int CountWarPlayers(out int nUsers)
    {
        nUsers = 0;
        if (GetLayer(1) is not { } layer || Fortress is not { } fortress)
        {
            Diagnostics.AssertFail("CGameWorld_Siege::CountWarPlayers: no layer 1 / fortress");
            return -1;
        }
        int nCount = 0;
        foreach (PlayerObject obj in layer.Users.Values)
        {
            if (obj is PlayerCharacter pc && fortress.WarGuilds.Contains(pc.GuildID))
                ++nCount;
        }
        nUsers = layer.Users.Count;
        return nCount;
    }

    /// <summary>CGameWorld_Siege::vf39: the war players of layer 1 (0 on an error).</summary>
    public int Slot39()
    {
        int nCount = CountWarPlayers(out _);
        return nCount < 0 ? 0 : nCount;
    }

    /// <summary>CGameWorld_Siege::vf40: the other players of layer 1 (0 on an error).</summary>
    public int Slot40()
    {
        int nCount = CountWarPlayers(out int nUsers);
        return nCount < 0 ? 0 : nUsers - nCount;
    }

    /// <summary>CGameWorld_Siege::vf44: +8C is 0.</summary>
    public bool Slot44 => Dw8C == 0;

    /// <summary>
    /// CGameWorld_Siege::vf36 (GetReturnPoint): the asserted fortress; a player of a guild gets
    /// a fortress point of the reference teleports (<see cref="SiegeFortressManager.PickFortressStruct"/>
    /// of the player's world: mode 2 for the owner guild, mode 1 for a guild of its alliance; a
    /// missing point asserts, false), else the guild's structure point
    /// (<see cref="SiegeFortress.GetStructTeleportPos"/>); then <see cref="GetDefaultReturnPoint"/>,
    /// else asserted and logged "Failed to GetTeleportFortressGatePos. Fortress ID : %d" (false).
    /// </summary>
    public bool GetReturnPoint(Game game, PlayerCharacter pc, out ushort wWorld, out ushort wRegion, out Vector3 pos)
    {
        wWorld = 0;
        wRegion = 0;
        pos = default;
        if (Fortress is not { } fortress)
        {
            Diagnostics.AssertFail("CGameWorld_Siege::GetReturnPoint: no fortress");
            return false;
        }
        ReferenceData refData = game.Services.RefData;
        uint dwGuildID = pc.GuildID;
        if (dwGuildID != 0)
        {
            RefTeleport? point = null;
            bool bPoint = false;
            if (fortress.GetOwnerGuild(game) is { } owner && owner.GetID() == dwGuildID)
            {
                point = SiegeFortressManager.PickFortressStruct(refData, pc.WorldID, 2, 0);
                bPoint = true;
            }
            else if (fortress.IsAllianceGuild(game, pc.GuildID))
            {
                point = SiegeFortressManager.PickFortressStruct(refData, pc.WorldID, 1, 0);
                bPoint = true;
            }
            if (bPoint)
            {
                if (point == null)
                {
                    Diagnostics.AssertFail("CGameWorld_Siege::GetReturnPoint: no point");
                    return false;
                }
                GetTeleportPoint(point, out wWorld, out wRegion, out pos);
                return true;
            }
            if (fortress.GetStructTeleportPos(game, pc.GuildID, out wWorld, out wRegion, out pos))
                return true;
        }
        if (GetDefaultReturnPoint(refData, out wWorld, out wRegion, out pos))
            return true;
        Diagnostics.AssertFail("CGameWorld_Siege::GetReturnPoint");
        Diagnostics.Log(0x2000001, $"Failed to GetTeleportFortressGatePos. Fortress ID : {FortressID}");
        return false;
    }

    /// <summary>
    /// CGameWorld_Siege::GetDefaultReturnPoint (GameWorld_Siege.cpp:466): the fortress point of mode 1
    /// value 1 of this world's fortress (<see cref="SiegeFortressManager.PickFortressStruct"/>); false without one.
    /// </summary>
    public bool GetDefaultReturnPoint(ReferenceData refData, out ushort wWorld, out ushort wRegion, out Vector3 pos)
    {
        if (SiegeFortressManager.PickFortressStruct(refData, 1, 1, FortressID) is { } point)
        {
            GetTeleportPoint(point, out wWorld, out wRegion, out pos);
            return true;
        }
        wWorld = 0;
        wRegion = 0;
        pos = default;
        return false;
    }

    // AJ_POINT_RECORD::Get48: the teleport's GenRegion / GenPos / GenWorldID.
    private static void GetTeleportPoint(RefTeleport teleport, out ushort wWorld, out ushort wRegion, out Vector3 pos)
    {
        wRegion = teleport.GenRegion?.RegionID ?? 0;
        pos = new Vector3(teleport.GenPosX, teleport.GenPosY, teleport.GenPosZ);
        wWorld = teleport.GenWorldID;
    }

    /// <summary>
    /// CGameWorld_Siege::vf43 (GetFortressGatePos): the point of the fortress's gate teleport
    /// (CSiegeFortress +78, the teleport map of the reference data; AJ_POINT_RECORD::Get48);
    /// asserted and false without the fortress or the teleport.
    /// </summary>
    public bool GetFortressGatePos(ReferenceData refData, out ushort wWorld, out ushort wRegion, out Vector3 pos)
    {
        if (Fortress is { } fortress && refData.FindTeleport(fortress.GatePointID) is { } teleport)
        {
            wRegion = teleport.GenRegion?.RegionID ?? 0;
            pos = new Vector3(teleport.GenPosX, teleport.GenPosY, teleport.GenPosZ);
            wWorld = teleport.GenWorldID;
            return true;
        }
        Diagnostics.AssertFail("CGameWorld_Siege::GetFortressGatePos");
        wWorld = 0;
        wRegion = 0;
        pos = default;
        return false;
    }

    /// <summary>
    /// sub_601170 (UpdateWarPlayers): the players of layer 1. Kind 2 (the end of the war): the rank
    /// buff ends and a player outside the owner guilds goes to the gate; then the guild sets and
    /// the battle records of the fortress are cleared. Kinds 0 / 1: a player outside the owner
    /// guild goes to the gate (layer 1 of the gate's world, move mode 2); kind 0 sends the fortress
    /// info B to the owner guild's players. Layer 1, the gate point and the fortress are asserted.
    /// </summary>
    public void UpdateWarPlayers(Game game, uint dwKind)
    {
        if (GetLayer(1) is not { } layer)
        {
            Diagnostics.AssertFail("CGameWorld_Siege::UpdateWarPlayers: no layer 1");
            return;
        }
        if (!GetFortressGatePos(game.Services.RefData, out ushort wWorld, out ushort wRegion, out Vector3 pos))
        {
            Diagnostics.AssertFail("CGameWorld_Siege::UpdateWarPlayers: no gate");
            return;
        }
        if (Fortress is not { } fortress)
        {
            Diagnostics.AssertFail("CGameWorld_Siege::UpdateWarPlayers: no fortress");
            return;
        }
        foreach (PlayerObject obj in layer.Users.Values.ToArray())
        {
            if (obj is not PlayerCharacter pc)
                continue;
            if (dwKind == 2)
            {
                fortress.EndRankBuff(game, pc);
                if (!fortress.OwnerGuilds.Contains(pc.GuildID))
                    game.MovePlayer(pc, wWorld, 1, wRegion, pos, 2);
                continue;
            }
            if (fortress.GetOwnerGuild(game) is not { } owner || owner.GetID() != pc.GuildID)
            {
                game.MovePlayer(pc, wWorld, 1, wRegion, pos, 2);
                continue;
            }
            if (dwKind == 0)
                pc.SendFortressInfoB(game, FortressID);
        }
        if (dwKind == 2)
        {
            fortress.ClearGuildMaps();
            fortress.ClearBattleRecords(game);
        }
    }

    /// <summary>
    /// CGameWorld_Siege::vf16 (Update): the set timers by the tick (a set timer without the
    /// fortress asserts and ends the update): 0 every 30 s the forge check; 1 after 5 s the war
    /// players' update 0; 2 the war players' update 2, then timers 2 / 5 and +8C cleared; 3 the
    /// seconds left of 300 s into +88, then +84 1 and +88 0; 5 the seconds left of 180 s into
    /// +8C, then cleared. Timer 4 (never set) sends the structure info every 30 s of its tick.
    /// It replaces CGameWorld::vf16 (no layer update), as in the original.
    /// </summary>
    public override void Update(Game game)
    {
        uint dwTick = game.TickCount;
        for (int i = 0; i < 6; ++i)
        {
            if (_timerSet[i])
            {
                if (Fortress == null)
                {
                    Diagnostics.AssertFail("CGameWorld_Siege::Update: no fortress");
                    return;
                }
                switch (i)
                {
                    case 0:
                        if (unchecked(dwTick - _timerTick[0]) >= 30000)
                        {
                            _timerTick[0] = dwTick;
                            Fortress.CheckItemForges(game);
                        }
                        continue;
                    case 1:
                        if (unchecked(dwTick - _timerTick[1]) >= 5000)
                        {
                            UpdateWarPlayers(game, 0);
                            _timerSet[1] = false;
                            _timerTick[1] = 0;
                        }
                        continue;
                    case 2:
                        UpdateWarPlayers(game, 2);
                        _timerSet[2] = false;
                        _timerTick[2] = 0;
                        _timerSet[5] = false;
                        _timerTick[5] = 0;
                        Dw8C = 0;
                        continue;
                    case 3:
                        Dw88 = unchecked(_timerTick[3] - dwTick + 300000) / 1000;
                        if (unchecked(dwTick - _timerTick[3]) >= 300000)
                        {
                            _timerSet[3] = false;
                            _timerTick[3] = 0;
                            Dw84 = 1;
                            Dw88 = 0;
                        }
                        continue;
                    case 5:
                        Dw8C = unchecked(_timerTick[5] - dwTick + 180000) / 1000;
                        if (unchecked(dwTick - _timerTick[5]) >= 180000)
                        {
                            _timerSet[5] = false;
                            _timerTick[5] = 0;
                            Dw8C = 0;
                        }
                        continue;
                }
            }
            if (i == 4 && unchecked(dwTick - _timerTick[4]) >= 30000)
            {
                _timerTick[4] = dwTick;
                Slot37(game);
            }
        }
    }

    /// <summary>
    /// CGameWorld::SendToInstance (layer, msg): the message to the players of the layer, as one
    /// agent multicast; the count of targets.
    /// </summary>
    public int SendToLayer(Game game, ushort wLayerID, Msg msg)
    {
        if (GetLayer(wLayerID) is not { } layer)
            return 0;
        Net.AgentMulticast multicast = game.Map.Multicast;
        multicast.Reset();
        int nCount = 0;
        foreach (PlayerObject player in layer.Users.Values)
        {
            if (player.Client is { } client)
            {
                multicast.AddTarget(client);
                ++nCount;
            }
        }
        if (nCount > 0)
            multicast.Send(msg);
        return nCount;
    }

    /// <summary>
    /// CGameWorld::SendToLayerAlliance (GameWorld.cpp, vf33): the message to the members of the
    /// alliance among the players of the layer, as one agent multicast; 2 (asserted) without the
    /// layer, else 1.
    /// </summary>
    public int SendToLayerAlliance(Game game, ushort wLayerID, uint dwAllianceID, Msg msg)
    {
        if (GetLayer(wLayerID) is not { } layer)
        {
            Diagnostics.AssertFail("CGameWorld::SendToLayerAlliance: layer " + wLayerID);
            return 2;
        }
        Net.AgentMulticast multicast = game.Map.Multicast;
        multicast.Reset();
        int nCount = 0;
        foreach (PlayerObject player in layer.Users.Values)
        {
            if (player is PlayerCharacter pc && pc.AllianceID == dwAllianceID && pc.Client is { } client)
            {
                multicast.AddTarget(client);
                ++nCount;
            }
        }
        if (nCount > 0)
            multicast.Send(msg);
        msg.SkipRemaining();
        return 1;
    }

    /// <summary>
    /// CGameWorld::SendToLayerGuild (GameWorld.cpp): the message to the members of the guild among
    /// the players of the layer, as one agent multicast; 2 (asserted) without the layer, else 1.
    /// </summary>
    public int SendToLayerGuild(Game game, ushort wLayerID, uint dwGuildID, Msg msg)
    {
        if (GetLayer(wLayerID) is not { } layer)
        {
            Diagnostics.AssertFail("CGameWorld::SendToLayerGuild: layer " + wLayerID);
            return 2;
        }
        Net.AgentMulticast multicast = game.Map.Multicast;
        multicast.Reset();
        int nCount = 0;
        foreach (PlayerObject player in layer.Users.Values)
        {
            if (player is PlayerCharacter pc && pc.GuildID == dwGuildID && pc.Client is { } client)
            {
                multicast.AddTarget(client);
                ++nCount;
            }
        }
        if (nCount > 0)
            multicast.Send(msg);
        msg.SkipRemaining();
        return 1;
    }

    /// <summary>
    /// CGameWorld_Siege::vf37 (SendMsgSiegeStructAllInfoForSiegeUser): 0x385F with the structure
    /// info of the fortress (<see cref="SiegeFortress.WriteStructInfo"/>) to the players of layer 1
    /// as one agent multicast; a player without a client logs "CGameWorldSiege::
    /// SendMsgSiegeStructAllInfoForSiegeUser() - Cant get client context from PC!!!". 0 without the
    /// fortress; the layer count without layer 1 or its users (the callers ignore the result).
    /// </summary>
    public int Slot37(Game game)
    {
        if (Fortress is not { } fortress)
            return 0;
        if (GetLayer(1) is not { } layer || layer.Users.Count == 0)
            return Layers.Count;
        Net.AgentMulticast multicast = game.Map.Multicast;
        multicast.Reset();
        int nCount = 0;
        Msg msg = new(SiegeFortress.MsgSiegeNotify);
        fortress.WriteStructInfo(game, msg);
        foreach (PlayerObject obj in layer.Users.Values)
        {
            if (obj is not PlayerCharacter pc)
                continue;
            if (pc.Client is { } client)
            {
                multicast.AddTarget(client);
                ++nCount;
            }
            else
            {
                Diagnostics.Log(0x2000001, "CGameWorldSiege::SendMsgSiegeStructAllInfoForSiegeUser() - Cant get client context from PC!!!");
            }
        }
        if (nCount > 0)
            multicast.Send(msg);
        msg.SkipRemaining();
        return 1;
    }

    /// <summary>
    /// CGameWorld_Siege::vf38: 0x385F with the structure info of the fortress
    /// (<see cref="SiegeFortress.WriteStructInfo"/>) to the player; asserted without the fortress.
    /// </summary>
    public void Slot38(Game game, PlayerCharacter pc)
    {
        if (Fortress is not { } fortress)
        {
            Diagnostics.AssertFail("CGameWorld_Siege::Slot38: no fortress");
            return;
        }
        if (pc.AllocClientMsg(SiegeFortress.MsgSiegeNotify) is not { } msg)
            return;
        fortress.WriteStructInfo(game, msg);
        pc.SendClientMsg(msg);
    }
}
