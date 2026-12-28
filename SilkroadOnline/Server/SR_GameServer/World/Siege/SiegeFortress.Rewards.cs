using JmxVsro.BSNet;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Social.Guilds;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.World.Siege;

// The rewards of the owner guild at the end of a siege (SiegeFortressCommon.cpp: GiveRewards
// sub_626BD0, GiveExpToOwnerGuild sub_61F920, GiveExpToOwnerAlliance sub_61F990; GameWorldLayer.cpp:
// CGameWorldLayer::GiveExpToMembers).
public sealed partial class SiegeFortress
{
    /// <summary>The 0x385F kind of the reward notice (0x13).</summary>
    public const byte NotifyRewards = 0x13;
    /// <summary>The 0x385F kind of a reward item the master could not take (0x14, then 0).</summary>
    public const byte NotifyRewardItemFailed = 0x14;
    /// <summary>The reward types of _RefSiegeFortressRewards: 1 an item for the master, 5 experience.</summary>
    public const byte RewardTypeItem = 1, RewardTypeExp = 5;

    /// <summary>
    /// sub_626BD0 (GiveRewards): the reward rows of the fortress, in order. Type 1: the item
    /// (RewardValue, RewardCount) for the online guild master (AddItem_EXT, a new stack, answer kind
    /// 6): fortress log 0x17 / char log 0xEB when added, else 0x385F {0x14, 0} to the master and
    /// 0x18 / 0xEC; an offline master is skipped; no master record ("Failed to add reward. Why not
    /// exist GuildMaster?? : %d") or an unknown item ("Not found siege fortress reward.
    /// RewardTypeID : %d, RewardValue : %d") asserts and stops. Type 5: RewardValue times the level
    /// row value of every member of the owner's alliance (if any) or guild in layer 1 of the
    /// fortress's world, fortress log 0x0B. Another type logs "What are you doing now?? It's
    /// unknown RewardTypeID : %d, RewardValue : %d. FortressID[%d]", asserts and stops. Then 0x385F
    /// {0x13} to the alliance (when it got experience) or the record's guild in the world.
    /// </summary>
    public void GiveRewards(Game game, Guild? guild)
    {
        if (guild == null)
        {
            Diagnostics.Log(0x2000001, $"Failed to add reward. Guild == NULL. SiegeFortress[{Rec.FortressID}], OwnerGuildID[{Rec.GuildID}]");
            Diagnostics.AssertFail("CSiegeFortress::GiveRewards: no guild");
            return;
        }
        int nFortressID = Rec.FortressID;
        ReferenceData refData = game.Services.RefData;
        IReadOnlyList<RefSiegeFortressReward> rewards = refData.SiegeFortressRewards[nFortressID];
        if (rewards.Count == 0)
            return;
        GuildAlliance? alliance = game.Guilds.FindGuildAlliance(guild.AllianceIDChecked);
        bool bAllianceExp = false;
        foreach (RefSiegeFortressReward reward in rewards)
        {
            if (reward.RewardTypeID == RewardTypeItem)
            {
                if (guild.MasterRecord is not { } master)
                {
                    Diagnostics.AssertFail("CSiegeFortress::GiveRewards: no master");
                    Diagnostics.Log(0x2000001, $"Failed to add reward. Why not exist GuildMaster?? : {guild.GetID()}");
                    return;
                }
                if (game.FindPlayerByName(master.CharName) is not { } pc)
                    continue;
                if (refData.FindRefObj(reward.RewardValue) is not { } refObj)
                {
                    Diagnostics.Log(0x2000001, $"Not found siege fortress reward. RewardTypeID : {reward.RewardTypeID}, RewardValue : {reward.RewardValue}");
                    Diagnostics.AssertFail("CSiegeFortress::GiveRewards: reward item");
                    return;
                }
                pc.AddItemExt(game, 0, refObj.CodeName128, reward.RewardCount, out ushort wResult, 6, 0, 0, 0, true, 0, null);
                byte byFortressLogOp;
                byte byCharLogOp;
                if (wResult == 1)
                {
                    byFortressLogOp = 0x17;
                    byCharLogOp = 0xEB;
                }
                else
                {
                    if (pc.AllocClientMsg(MsgSiegeNotify) is not { } notice)
                    {
                        Diagnostics.AssertFail("CSiegeFortress::GiveRewards: no packet");
                        return;
                    }
                    notice.WriteByte(NotifyRewardItemFailed);
                    notice.WriteByte(0);
                    pc.SendClientMsg(notice);
                    byFortressLogOp = 0x18;
                    byCharLogOp = 0xEC;
                }
                game.Services.Log.LogSiegeFortress(FortressID, refObj.CodeName128, byFortressLogOp, pc.CharID, unchecked((uint)refObj.ID), 0);
                game.Services.Log.LogChar(refObj.CodeName128, pc, byCharLogOp, FortressID, unchecked((uint)refObj.ID));
            }
            else if (reward.RewardTypeID == RewardTypeExp)
            {
                long nMultiplier = unchecked((uint)reward.RewardValue);
                if (alliance != null)
                {
                    GiveExpToOwnerAlliance(game, nMultiplier);
                    bAllianceExp = true;
                }
                else
                {
                    GiveExpToOwnerGuild(game, nMultiplier);
                }
                game.Services.Log.LogSiegeFortress(FortressID, null, 0x0B, 0, unchecked((uint)reward.RewardValue), 0);
            }
            else
            {
                // The original's text prints the FortressID for the RewardValue's %d (no third %d).
                Diagnostics.Log(0x2000001,
                    $"What are you doing now?? It's unknown RewardTypeID : {reward.RewardTypeID}, RewardValue : {reward.RewardValue}. FortressID[{Rec.FortressID}]");
                Diagnostics.AssertFail("CSiegeFortress::GiveRewards: reward type " + reward.RewardTypeID);
                return;
            }
        }
        Msg msg = new(MsgSiegeNotify);
        msg.WriteByte(NotifyRewards);
        if (alliance != null && bAllianceExp)
            SendToFortressAlliance(game, GetOwnerAllianceID(game), msg);
        else
            SendToFortressGuild(game, GuildID, msg);
    }

    /// <summary>sub_61F920 (GiveExpToOwnerGuild): the members of the record's guild in layer 1 of the fortress's world.</summary>
    private void GiveExpToOwnerGuild(Game game, long nMultiplier)
    {
        if (WorldID == 0xFFFF)
            Diagnostics.AssertFail("CSiegeFortress::GiveExpToOwnerGuild: world 0xFFFF");
        if (GetWorld(game) is { } world)
            GiveExpToMembers(game, world, false, GuildID, nMultiplier);
    }

    /// <summary>sub_61F990 (GiveExpToOwnerAlliance): the members of the owner guild's alliance in layer 1 (nothing without the owner guild).</summary>
    private void GiveExpToOwnerAlliance(Game game, long nMultiplier)
    {
        if (WorldID == 0xFFFF)
            Diagnostics.AssertFail("CSiegeFortress::GiveExpToOwnerAlliance: world 0xFFFF");
        if (GetOwnerGuild(game) is not { } guild)
            return;
        if (GetWorld(game) is { } world)
            GiveExpToMembers(game, world, true, guild.AllianceIDChecked, nMultiplier);
    }

    /// <summary>
    /// CGameWorldLayer::GiveExpToMembers (through CGameWorld::GiveExpToGuildMembers /
    /// GiveExpToAllianceMembers, layer 1): every player of the layer in the alliance (with a guild)
    /// or the guild gets the multiplier times GUST_Mob_Exp (+0x1C of the level row) of its level;
    /// a missing level row asserts and stops; a missing layer asserts.
    /// </summary>
    /// <remarks>
    /// As the C++ passes it (OffsetExpPoint(0, 0, 0, low, high, 0)), the value is the 64-bit pair
    /// of arguments 4 / 5, which CGObjPC::OffsetExpPoint reads as the skill experience; the port
    /// keeps that.
    /// </remarks>
    private static void GiveExpToMembers(Game game, SiegeGameWorld world, bool bAlliance, uint dwID, long nMultiplier)
    {
        if (world.GetLayer(1) is not { } layer)
        {
            Diagnostics.AssertFail("CGameWorld::GiveExpToGuildMembers: layer 1");
            return;
        }
        ReferenceData refData = game.Services.RefData;
        List<PlayerCharacter> members = [];
        foreach (PlayerObject player in layer.Users.Values)
        {
            if (player is not PlayerCharacter pc)
                continue;
            if (bAlliance)
            {
                if (pc.GuildID == 0 || pc.AllianceID != dwID)
                    continue;
            }
            else if (pc.GuildID != dwID)
            {
                continue;
            }
            members.Add(pc);
        }
        foreach (PlayerCharacter pc in members)
        {
            if (refData.GetLevelData(pc.Level) is not { } level)
            {
                Diagnostics.AssertFail("CGameWorldLayer::GiveExpToMembers: level " + pc.Level);
                return;
            }
            long nExp = unchecked((uint)level.GUST_Mob_Exp) * nMultiplier;
            pc.OffsetExpPoint(game, 0, 0, nExp, false);
        }
    }
}
