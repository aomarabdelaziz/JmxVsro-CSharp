using JmxVsro.GameServer.Skills;
using JmxVsro.GameServer.Social.Parties;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Objects.Npc;

// The death of an NPC (GObjNPC.cpp: CGObjNPC::OnDeath slot 311, DistributeExp slot 399,
// GiveExpToPC 0x4C4800).
public abstract partial class NpcObject
{
    /// <summary>
    /// CGObjNPC::OnDeath (slot 311): the experience goes to the attackers
    /// (<see cref="DistributeExp"/>, which leaves the member count of the last party share in
    /// <paramref name="dwResult"/>); a player killer's kill follows
    /// (<see cref="PlayerCharacter.OnKillNPC"/>), then the death event 30 of kind 0 {this} (a
    /// handler answering 3 keeps the drops) and the drops (<see cref="DropItems"/>).
    /// </summary>
    /// <remarks>
    /// The death event 30 (kind 0) goes to the NPC's handlers, then to the flag world
    /// (<see cref="World.IWorldEventHooks.OnNpcDeath"/>); 3 keeps the drops.
    /// </remarks>
    protected override void OnDeath(Game game, ref uint dwResult)
    {
        if (LifeState != 2)
            return;
        PlayerCharacter? killer = DistributeExp(game, ref dwResult);
        killer?.OnKillNPC(game, this);
        if (FireObjectEvent(Events.GameEvents.KindBefore, Events.GameEvents.NpcDeath) == Events.GameEvents.Handled
            || (World is JmxVsro.GameServer.World.IWorldEventHooks hooks && hooks.OnNpcDeath(game, this) == 3))
            return;
        DropItems(game, killer);
    }

    // NPC_EXP_SHARE: a share of the experience, a player's or a party's that shares the experience.
    private sealed class ExpShare(PlayerCharacter? player, Party? party, uint dwDamage, PlayerCharacter best)
    {
        public PlayerCharacter? Player { get; } = player;
        public Party? Party { get; } = party;
        public uint Damage { get; set; } = dwDamage;
        public PlayerCharacter Best { get; set; } = best;
        public uint BestDamage { get; set; } = dwDamage;
    }

    /// <summary>
    /// CGObjNPC::DistributeExp (slot 399): the damage of every attacker with any is grouped by
    /// player, or by party for a party that shares the experience (type bit 0); each share keeps
    /// its best attacker. The best attacker of the share with the most damage is the killer.
    /// Every share gets its experience: a party's by <see cref="Party.ShareKillExp"/> (its member
    /// count goes to <paramref name="dwResult"/>), a player's by <see cref="GiveExpToPC"/>. Null
    /// without a player attacker.
    /// </summary>
    /// <remarks>
    /// The original keys the shares by pointer, so its order (which decides an equal maximum and
    /// the order of the experience) is the heap's; the port goes by the players' ascending game
    /// IDs, then the parties' ascending IDs, the first share of the maximum winning. A COS
    /// attacker counts for its owner.
    /// </remarks>
    internal PlayerCharacter? DistributeExp(Game game, ref uint dwResult)
    {
        if (_damageMap.Count == 0)
            return null;
        Dictionary<object, ExpShare> byTarget = [];
        foreach ((uint dwAttackerID, uint dwDamage) in _damageMap)
        {
            if (dwDamage == 0)
                continue;
            PlayerCharacter pc;
            switch (game.FindObject(dwAttackerID))
            {
                case PlayerCharacter attacker:
                    pc = attacker;
                    break;
                case Cos.CosObject { Owner: { } cosOwner }:
                    // A COS counts for its owner.
                    pc = cosOwner;
                    break;
                default:
                    continue;
            }
            Party? party = pc.Party is { } p && (p.Type & Party.TypeShareExp) != 0 ? p : null;
            object key = (object?)party ?? pc;
            if (!byTarget.TryGetValue(key, out ExpShare? share))
            {
                byTarget.Add(key, new ExpShare(party == null ? pc : null, party, dwDamage, pc));
                continue;
            }
            share.Damage += dwDamage;
            if (share.BestDamage < dwDamage)
            {
                share.Best = pc;
                share.BestDamage = dwDamage;
            }
        }
        if (byTarget.Count == 0)
            return null;
        List<ExpShare> shares = [.. byTarget.Values];
        shares.Sort(static (a, b) =>
        {
            if ((a.Party == null) != (b.Party == null))
                return a.Party == null ? -1 : 1;
            return a.Party == null ? a.Player!.GameID.CompareTo(b.Player!.GameID) : a.Party.ID.CompareTo(b.Party!.ID);
        });

        uint dwMax = 0;
        ExpShare? max = null;
        foreach (ExpShare share in shares)
        {
            if (share.Damage > dwMax)
            {
                max = share;
                dwMax = share.Damage;
            }
        }
        PlayerCharacter? killer = max?.Best;
        foreach (ExpShare share in shares)
        {
            if (share.Party != null)
            {
                share.Party.ShareKillExp(killer, this, share.Damage, out ushort wCount);
                dwResult = (dwResult & 0xFFFF0000) | wCount;
            }
            else
            {
                GiveExpToPC(game, share.Player!, share.Damage);
            }
        }
        return killer;
    }

    /// <summary>
    /// CGObjNPC::GiveExpToPC (0x4C4800): the kill experience of the damage (GainKillExp with all
    /// flags); a party member's rate is 1 + 0.03 a further member, a party support monster's is
    /// scaled by the reached rate of the levels.
    /// </summary>
    internal void GiveExpToPC(Game game, PlayerCharacter pc, uint dwDamage)
    {
        float fRate = 1.0f;
        if (pc.Party != null)
            fRate = (float)((pc.GetPartyMemberCount() - 1) * (double)0.03f + 1.0);
        if (this is MonsterObject { IsPartyMonster: true })
            fRate = Formulae.GetReachedRate(Level, pc.Level) * fRate;
        pc.GainKillExp(game, this, dwDamage, fRate, -1);
    }
}
