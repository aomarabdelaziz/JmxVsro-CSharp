using JmxVsro.GameServer.Objects;

namespace JmxVsro.GameServer.Commands;

/// <summary>
/// The character growth and combat requests of a player (PC_MSG_TABLE_INIT,
/// GObjPC_MsgHandler.cpp): the stat points 0x7050 / 0x7051, the auto invest 0x7402, the berserk
/// 0x70A7, the target of another player 0x70C4, the skill learning 0x70A1 and the masteries 0x70A2.
/// </summary>
public static class CombatCommands
{
    /// <summary>MSG_STR_POINT_ACK.</summary>
    public const ushort MsgStrPointAck = 0xB050;
    /// <summary>MSG_INT_POINT_ACK.</summary>
    public const ushort MsgIntPointAck = 0xB051;
    /// <summary>STAT_POINT_ERR_NONE_LEFT: no stat point left.</summary>
    public const ushort StatPointErrorNoneLeft = 0x7406;
    /// <summary>The log operations of a stat point (LogChar 24 strength, 25 intellect).</summary>
    public const byte LogOpStrPoint = 24, LogOpIntPoint = 25;

    /// <summary>MSG_BERSERK_ACK.</summary>
    public const ushort MsgBerserkAck = 0xB0A7;
    /// <summary>The body modes the berserk request tests (slot 64; BODY_MODE_BERSERK is 2).</summary>
    public const byte BodyMode1 = 1, BodyModeBerserk = 2, BodyMode3 = 3, BodyMode4 = 4, BodyMode6 = 6, BodyMode7 = 7;
    /// <summary>BERSERK_GAUGE_FULL: the Hwan count the berserk needs.</summary>
    public const byte BerserkGaugeFull = 5;
    /// <summary>PARAM_BERSERK_TIME / PARAM_BERSERK_TIME_BONUS.</summary>
    public const ushort ParamBerserkTime = 60, ParamBerserkTimeBonus = 195;

    /// <summary>SELECT_BLOCKING_STATUS: the abnormal state whose caster may not be selected.</summary>
    public const int SelectBlockingStatus = 9;
    /// <summary>The range of the observation of a selected character (0x140).</summary>
    public const int SelectRange = 0x140;

    /// <summary>Registers the requests in the player table.</summary>
    public static void Register(PlayerCommandTable table)
    {
        table.RegisterPlayer(0x7050, OnStrPointRequest);
        table.RegisterPlayer(0x7051, OnIntPointRequest);
        table.RegisterPlayer(0x7402, OnAutoInvestRequest);
        table.RegisterPlayer(0x70A7, OnBerserkRequest);
        table.RegisterPlayer(0x70C4, OnSelectTargetOfRequest);
        table.RegisterPlayer(0x70A1, OnLearnSkillRequest);
        table.RegisterPlayer(0x70A2, OnMasteryRequest);
    }

    /// <summary>CGObjPC::OnStrPointReq (0x7050): one point into the strength (log 24).</summary>
    private static void OnStrPointRequest(Game game, PlayerCharacter player, Msg msg) =>
        InvestOnePoint(game, player, MsgStrPointAck, 1, 0, LogOpStrPoint);

    /// <summary>CGObjPC::OnIntPointReq (0x7051): one point into the intellect (log 25).</summary>
    private static void OnIntPointRequest(Game game, PlayerCharacter player, Msg msg) =>
        InvestOnePoint(game, player, MsgIntPointAck, 0, 1, LogOpIntPoint);

    /// <summary>
    /// InvestOnePoint (GObjPC_MsgHandler.cpp:1437): the point is invested
    /// (<see cref="PlayerCharacter.InvestStatPoints"/>): the log (the new stat and the points left)
    /// and {1}; otherwise {2, 0x7406}. Then the player is saved (0x80).
    /// </summary>
    private static void InvestOnePoint(Game game, PlayerCharacter player, ushort wAck, int nStr, int nInt, byte byLogOperation)
    {
        if (player.AllocClientMsg(wAck) is { } ack)
        {
            if (player.InvestStatPoints(nStr, nInt))
            {
                ushort wStat = unchecked((ushort)(nStr != 0 ? player.Record.Strength : player.Record.Intellect));
                game.Services.Log.LogChar(null, player, byLogOperation, wStat, unchecked((ushort)player.Record.RemainStatPoint));
                ack.WriteByte(1);
            }
            else
            {
                ack.WriteByte(2).WriteUInt16(StatPointErrorNoneLeft);
            }
            player.SendClientMsg(ack);
        }
        game.BackupPlayer(player, 0x80);
    }

    /// <summary>CGObjPC::OnAutoInvestReq (0x7402): the setting byte (<see cref="PlayerCharacter.SetAutoInvest"/>).</summary>
    private static void OnAutoInvestRequest(Game game, PlayerCharacter player, Msg msg) =>
        player.SetAutoInvest(msg.ReadByte());

    /// <summary>
    /// CGObjPC::OnBerserkReq (0x70A7): the kind byte. Already berserk: error 4; kind 0: 3. Kind 1
    /// is refused while a transformation of the types 1 .. 4 runs (5), in the body modes 6 / 7 (5)
    /// and 1 (3). A gauge below 5: 1; the body modes 3 / 4: 3. Another kind than 1 asserts and sets
    /// that body mode. Kind 1 ends the buffs of the 'skc' flag 4, takes the five Hwan points and
    /// sets body mode 1 for the berserk time (parameter 60, plus the bonus 195 when it is positive).
    /// </summary>
    private static void OnBerserkRequest(Game game, PlayerCharacter player, Msg msg)
    {
        byte byKind = msg.ReadByte();
        if (player.BodyMode == BodyModeBerserk)
        {
            player.SendError(MsgBerserkAck, 4);
            return;
        }
        if (byKind == 0)
        {
            player.SendError(MsgBerserkAck, 3);
            return;
        }
        if (byKind == 1)
        {
            int nType = player.SkillBlock.TransformKind;
            if (nType >= 1 && nType <= 4)
            {
                player.SendError(MsgBerserkAck, 5);
                return;
            }
            if (player.BodyMode == BodyMode6 || player.BodyMode == BodyMode7)
            {
                player.SendError(MsgBerserkAck, 5);
                return;
            }
            if (player.BodyMode == BodyMode1)
            {
                player.SendError(MsgBerserkAck, 3);
                return;
            }
        }
        if (player.Record.RemainHwanCount < BerserkGaugeFull)
        {
            player.SendError(MsgBerserkAck, 1);
            return;
        }
        if (player.BodyMode == BodyMode3 || player.BodyMode == BodyMode4)
        {
            player.SendError(MsgBerserkAck, 3);
            return;
        }
        if (byKind != 1)
        {
            Util.Diagnostics.AssertFail("CGObjPC::OnBerserkReq: kind " + byKind);
            player.SetBodyMode(byKind, 0xFF, 0.0f, 0);
            return;
        }
        game.SkillEngine.EndBuffsByFlags(player, 4, null);
        player.AddHwanCount(-5, 0);
        float fTime = player.GetParam(ParamBerserkTime);
        float fBonus = player.GetParam(ParamBerserkTimeBonus);
        if (fBonus >= 0.0f && (fBonus >= 100.0 || fBonus != 0.0f))
            fTime = player.GetParam(ParamBerserkTimeBonus) + fTime;
        player.SetBodyMode(1, 0, fTime, 0);
    }

    /// <summary>
    /// CGObjPC::OnSelectTargetOfReq (0x70C4): the ID of a player whose first target this one
    /// selects. A player in a state other than 0 (state 1 with a trade excepted) and the caster of
    /// the abnormal state 9 are refused (error 3); so is an ID that is not a player with a target.
    /// FindTarget failing answers {2, result}; otherwise {1, ID}: a character or structure other
    /// than the player has its interactions written and (not a pet) is observed (relation 0, mask 2,
    /// range 0x140).
    /// </summary>
    private static void OnSelectTargetOfRequest(Game game, PlayerCharacter player, Msg msg)
    {
        byte byState = player.StallState;
        if (byState != 0 && (byState != 1 || player.TradeID == 0))
        {
            SendSelectError(player, msg);
            return;
        }
        uint dwID = msg.ReadUInt32();
        if ((player.Abnormal.Mask & (1u << SelectBlockingStatus)) != 0)
        {
            GameObject? caster = game.FindObject(player.Abnormal[SelectBlockingStatus].CasterID);
            if (caster == game.FindObject(dwID))
            {
                SendSelectError(player, msg);
                return;
            }
        }
        if (game.FindObject(dwID) is not PlayerCharacter other || other.Relations.FirstTarget is not { } first)
        {
            SendSelectError(player, msg);
            return;
        }
        uint dwTargetID = first.GameID;
        if (player.AllocClientMsg(NpcCommands.MsgSelectAck) is not { } ack)
            return;
        ushort wResult = player.FindTarget(game, dwTargetID, 0, out CharacterObject? target);
        if (wResult == FindTargetResult.Ok && target != null)
        {
            ack.WriteByte(1);
            ack.WriteUInt32(dwTargetID);
            player.Relations.DetachFirst(0);
            if (target != player)
            {
                target.WriteAvailableInteractions(game, player, ack);
                if (!target.IsPet)
                    player.Relations.GetRelation(0)?.Observe(target, 2, SelectRange);
            }
            player.SendClientMsg(ack);
            return;
        }
        ack.WriteByte(2);
        ack.WriteUInt16(wResult);
        player.SendClientMsg(ack);
    }

    /// <summary>SendSelectError (GObjPC_MsgHandler.cpp:1225): the rest is skipped, error 3.</summary>
    private static void SendSelectError(PlayerCharacter player, Msg msg)
    {
        msg.SkipRemaining();
        player.SendError(NpcCommands.MsgSelectAck, NpcCommands.SelectErrorTarget);
    }

    /// <summary>CGObjPC::OnLearnSkillReq (0x70A1, sub_515A60): {skill ID}; the skill block answers.</summary>
    private static void OnLearnSkillRequest(Game game, PlayerCharacter player, Msg msg) =>
        game.SkillEngine.LearnSkill(player, msg.ReadUInt32());

    /// <summary>CGObjPC::OnMasteryReq (0x70A2): {mastery ID, amount}; a raise notifies the relations (NOTIFY_SKILLS).</summary>
    private static void OnMasteryRequest(Game game, PlayerCharacter player, Msg msg)
    {
        uint dwMasteryID = msg.ReadUInt32();
        byte byValue = msg.ReadByte();
        if (game.SkillEngine.RaiseMastery(player, dwMasteryID, byValue) == 1)
            player.NotifySkillsChanged();
    }
}
