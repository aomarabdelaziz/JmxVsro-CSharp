using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Social.Parties;
using JmxVsro.GameServer.Util;
using JmxVsro.NavMesh;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.World.Siege;

/// <summary>
/// sSiegeQuestPCStatus (vftable 0xB0453C, SiegeFortressCommon.h): the siege quest kills of one
/// character for one quest type (<see cref="SiegeFortressManager"/>'s vector +14).
/// </summary>
/// <remarks>Deviation: a managed object instead of an entry of the pool 0xD15810 (New / Delete).</remarks>
public sealed class SiegeQuestPCStatus
{
    /// <summary>+04 m_dwCharID: the key (the low DWORD of the killer's GetID64, the CharID).</summary>
    public uint CharID { get; internal set; }
    /// <summary>+08 m_dwQuestType: 1 .. 7 (<see cref="SiegeFortressManager.GetSiegeQuestType"/>).</summary>
    public int QuestType { get; internal set; }
    /// <summary>+0C m_byCount: the kills (against RewardConditionTargetCount; a BYTE that wraps).</summary>
    public byte Count { get; internal set; }
}

/// <summary>
/// sSiegeQuestAccumulateDamage (vftable 0xB04544, SiegeFortressCommon.h): the damage one attacker
/// did to one victim of a siege quest (<see cref="SiegeFortressManager"/>'s maps +24 / +30).
/// </summary>
/// <remarks>Deviation: a managed object instead of an entry of the pool 0xD15870 (New / Delete).</remarks>
public sealed class SiegeQuestAccumulateDamage
{
    /// <summary>+04 m_dwVictimGameID: GetGameID of the victim.</summary>
    public uint VictimGameID { get; internal set; }
    /// <summary>+08 m_dwAttackerID: the low DWORD of the attacker's GetID64 (the CharID).</summary>
    public uint AttackerID { get; internal set; }
    /// <summary>+0C m_dwDamage: the damage summed up (DWORD, wraps).</summary>
    public uint Damage { get; internal set; }

    // sSiegeQuestAccumulateDamage::Delete (sub_62E5D0): the fields of an entry going back to its pool.
    internal void Release()
    {
        VictimGameID = 0;
        AttackerID = 0;
        Damage = 0;
    }
}

// The siege quests (SiegeFortressMgr.cpp 0x630F90 .. 0x631D20): the kill counts per quest type
// (m_vec14), the damage per victim and attacker (m_map24) and the top attacker per victim
// (m_map30); the kill of a victim with a quest type rewards the top attacker (_RefSiegeQuest /
// _RefSiegeQuestReward).
public sealed partial class SiegeFortressManager
{
    /// <summary>SIEGE_QUEST_TYPE_COUNT: the quest types 1 .. 7.</summary>
    public const int SiegeQuestTypeCount = 7;
    /// <summary>The 0x385F kind of a siege quest reward item the player could not take (24).</summary>
    public const byte NotifyQuestItemFailed = 24;
    /// <summary>The reward types of _RefSiegeQuestReward: 1 an item, 2 skill points.</summary>
    public const byte QuestRewardItem = 1, QuestRewardSkillPoint = 2;

    // +14 m_vec14: by quest type - 1, the kill counts by CharID (7 maps after AddSlot14).
    private Dictionary<uint, SiegeQuestPCStatus>[] _questKills = [];
    // +24 m_map24: by victim key (GetSiegeQuestKey), the damage by attacker CharID.
    private readonly Dictionary<long, Dictionary<uint, SiegeQuestAccumulateDamage>> _questDamage = [];
    // +30 m_map30: by victim key, the top attacker.
    private readonly Dictionary<long, SiegeQuestAccumulateDamage> _questTop = [];

    /// <summary>The kill count of the CharID for the quest type 1 .. 7 (m_vec14), null without one (tests).</summary>
    public SiegeQuestPCStatus? FindQuestKills(int nQuestType, uint dwCharID) =>
        nQuestType >= 1 && nQuestType <= _questKills.Length && _questKills[nQuestType - 1].TryGetValue(dwCharID, out SiegeQuestPCStatus? entry)
            ? entry
            : null;

    /// <summary>The damage of the attacker to the victim (m_map24), null without one (tests).</summary>
    public SiegeQuestAccumulateDamage? FindQuestDamage(CharacterObject chr, uint dwAttackerID) =>
        _questDamage.TryGetValue(GetSiegeQuestKey(chr), out Dictionary<uint, SiegeQuestAccumulateDamage>? damage)
        && damage.TryGetValue(dwAttackerID, out SiegeQuestAccumulateDamage? status)
            ? status
            : null;

    /// <summary>The number of victims with damage entries (m_map24's size; tests).</summary>
    public int QuestDamageVictimCount => _questDamage.Count;

    /// <summary>
    /// sub_631D10 (AddSlot14; Initialize): m_vec14 gets the 7 quest types (std::vector::resize with
    /// an empty map: the maps there are kept).
    /// </summary>
    public void AddSlot14()
    {
        int nOld = _questKills.Length;
        if (nOld >= SiegeQuestTypeCount)
            return;
        Array.Resize(ref _questKills, SiegeQuestTypeCount);
        for (int i = nOld; i < SiegeQuestTypeCount; i++)
            _questKills[i] = [];
    }

    /// <summary>
    /// CSiegeFortressMgr::vf02 (Clear, 0x62EAB0): <see cref="ClearQuests"/>, then the fortresses
    /// are dropped (DeleteFortresses, sub_62E8A0).
    /// </summary>
    /// <remarks>
    /// Nothing in the server calls it (a virtual slot of the teardown). The fortresses' own Clear
    /// (CSiegeFortressCommon::vf03) only gives their forge, request, record and stone entries back
    /// to the pools, which managed memory does not need.
    /// </remarks>
    public void Clear()
    {
        ClearQuests();
        _fortresses.Clear();
    }

    /// <summary>
    /// sub_631D20 (ClearQuests; the siege end, vf02 Clear): every kill count and every damage entry
    /// goes back (sub_62E550 / sub_62E5D0), the maps of m_vec14, m_map24 and m_map30 are emptied;
    /// the vector keeps its 7 maps.
    /// </summary>
    public void ClearQuests()
    {
        foreach (Dictionary<uint, SiegeQuestPCStatus> counts in _questKills)
            counts.Clear();
        foreach (Dictionary<uint, SiegeQuestAccumulateDamage> damage in _questDamage.Values)
        {
            foreach (SiegeQuestAccumulateDamage status in damage.Values)
                status.Release();
            damage.Clear();
        }
        _questDamage.Clear();
        _questTop.Clear();
    }

    /// <summary>
    /// sub_630F90 (GetSiegeQuestType): the quest type of a victim: 1 a structure of type 2, 2 of
    /// type 3, 3 of type 1, 4 a siege object of type 2, 5 a structure of type 5, 6 a siege object of
    /// type 1 or 4, 7 a player, else 0 (0, asserted, without a character).
    /// </summary>
    public static int GetSiegeQuestType(CharacterObject? chr)
    {
        if (chr == null)
        {
            Diagnostics.AssertFail("CSiegeFortressMgr::GetSiegeQuestType: no character");
            return 0;
        }
        if (chr.IsSiegeStructOfType(2))
            return 1;
        if (chr.IsSiegeStructOfType(3))
            return 2;
        if (chr.IsSiegeStructOfType(1))
            return 3;
        if (chr.IsSiegeObjectOfType(2))
            return 4;
        if (chr.IsSiegeStructOfType(5))
            return 5;
        if (chr.IsSiegeObjectOfType(1) || chr.IsSiegeObjectOfType(4))
            return 6;
        return chr is PlayerCharacter ? 7 : 0;
    }

    /// <summary>
    /// The key of a victim (inlined in sub_631900, sub_6317D0, sub_631A80 and sub_631BD0): a player's
    /// GetID64 (the CharID, zero-extended), else the negated 64-bit GetGameID.
    /// </summary>
    public static long GetSiegeQuestKey(CharacterObject chr) =>
        chr is PlayerCharacter pc ? pc.CharID : -(long)chr.GameID;

    /// <summary>sub_631900 (FindTopAttacker): the top attacker of the victim (m_map30), null without one.</summary>
    public SiegeQuestAccumulateDamage? FindTopAttacker(CharacterObject? chr)
    {
        if (chr == null)
        {
            Diagnostics.AssertFail("CSiegeFortressMgr::FindTopAttacker: no character");
            return null;
        }
        return _questTop.GetValueOrDefault(GetSiegeQuestKey(chr));
    }

    /// <summary>
    /// sub_6319A0 (AddQuestKill): the kill count of the CharID for the type 1 .. 7 (a new entry the
    /// first time) goes up by one; the entry, or null (asserted) for another type.
    /// </summary>
    /// <remarks>
    /// Deviation: before <see cref="AddSlot14"/> (and for a negative type) the original's
    /// std::vector::at throws; the port asserts and returns null.
    /// </remarks>
    public SiegeQuestPCStatus? AddQuestKill(uint dwCharID, int nQuestType)
    {
        if (nQuestType is > 0 and <= SiegeQuestTypeCount && nQuestType <= _questKills.Length)
        {
            Dictionary<uint, SiegeQuestPCStatus> counts = _questKills[nQuestType - 1];
            if (!counts.TryGetValue(dwCharID, out SiegeQuestPCStatus? entry))
            {
                entry = new SiegeQuestPCStatus { CharID = dwCharID, QuestType = nQuestType };
                counts[dwCharID] = entry;
            }
            entry.Count = unchecked((byte)(entry.Count + 1));
            return entry;
        }
        Diagnostics.AssertFail("CSiegeFortressMgr::AddQuestKill: quest type " + nQuestType);
        return null;
    }

    /// <summary>
    /// sub_631A30 (UpdateTopAttacker): the entry becomes the victim's top attacker when there is none,
    /// or when the top is another attacker that did less damage (unsigned).
    /// </summary>
    private void UpdateTopAttacker(SiegeQuestAccumulateDamage status, long nVictimKey)
    {
        // m_map30[key]: operator[] makes a NULL entry first.
        SiegeQuestAccumulateDamage? top = _questTop.GetValueOrDefault(nVictimKey);
        if (top == null || (top.AttackerID != status.AttackerID && top.Damage < status.Damage))
            _questTop[nVictimKey] = status;
    }

    /// <summary>
    /// sub_6317D0 (AddQuestDamage): only a player attacker and a victim with a quest type count: the
    /// damage of the attacker (by CharID) to the victim (by key) is summed (a new entry keeps the
    /// victim's game ID), then the top attacker is updated. A null attacker or victim asserts.
    /// </summary>
    public void AddQuestDamage(CharacterObject? attacker, CharacterObject? chr, int nDamage)
    {
        if (attacker == null || chr == null)
        {
            Diagnostics.AssertFail("CSiegeFortressMgr::AddQuestDamage: no character");
            return;
        }
        if (attacker is not PlayerCharacter pc || GetSiegeQuestType(chr) == 0)
            return;
        long nVictimKey = GetSiegeQuestKey(chr);
        if (!_questDamage.TryGetValue(nVictimKey, out Dictionary<uint, SiegeQuestAccumulateDamage>? damage))
        {
            damage = [];
            _questDamage.Add(nVictimKey, damage);
        }
        uint dwAttackerID = pc.CharID;
        if (damage.TryGetValue(dwAttackerID, out SiegeQuestAccumulateDamage? status))
        {
            status.Damage = unchecked(status.Damage + (uint)nDamage);
        }
        else
        {
            status = new SiegeQuestAccumulateDamage { VictimGameID = chr.GameID, AttackerID = dwAttackerID, Damage = unchecked((uint)nDamage) };
            damage[dwAttackerID] = status;
        }
        UpdateTopAttacker(status, nVictimKey);
    }

    /// <summary>sub_631BD0 (RemoveTopAttacker): the victim leaves m_map30 (asserted without a character).</summary>
    public void RemoveTopAttacker(CharacterObject? chr)
    {
        if (chr == null)
        {
            Diagnostics.AssertFail("CSiegeFortressMgr::RemoveTopAttacker: no character");
            return;
        }
        _questTop.Remove(GetSiegeQuestKey(chr));
    }

    /// <summary>
    /// sub_631A80 (ClearQuestDamage): the damage entries of the victim go back and the victim leaves
    /// m_map24, then <see cref="RemoveTopAttacker"/>; nothing when it has none.
    /// </summary>
    public void ClearQuestDamage(CharacterObject? chr)
    {
        if (chr == null)
        {
            Diagnostics.AssertFail("CSiegeFortressMgr::ClearQuestDamage: no character");
            return;
        }
        long nKey = GetSiegeQuestKey(chr);
        if (!_questDamage.TryGetValue(nKey, out Dictionary<uint, SiegeQuestAccumulateDamage>? damage))
            return;
        foreach (SiegeQuestAccumulateDamage status in damage.Values)
            status.Release();
        damage.Clear();
        _questDamage.Remove(nKey);
        RemoveTopAttacker(chr);
    }

    /// <summary>
    /// sub_631C70 (ResetQuestKills): the kill count of the CharID for the type becomes 0 (asserted for
    /// another type or an unknown CharID).
    /// </summary>
    public void ResetQuestKills(int nQuestType, uint dwCharID)
    {
        if (nQuestType > SiegeQuestTypeCount || nQuestType <= 0 || nQuestType > _questKills.Length)
        {
            Diagnostics.AssertFail("CSiegeFortressMgr::ResetQuestKills: quest type " + nQuestType);
            return;
        }
        if (!_questKills[nQuestType - 1].TryGetValue(dwCharID, out SiegeQuestPCStatus? entry))
        {
            Diagnostics.AssertFail("CSiegeFortressMgr::ResetQuestKills: CharID " + dwCharID);
            return;
        }
        entry.Count = 0;
    }

    // SiegeQuest_IsMemberInRange (sub_6313E0 / sub_631630): alive, in the world (and layer) of the
    // player and within 1000 of him (the X / Z offset from the player).
    private static bool IsQuestMemberInRange(PlayerCharacter member, PlayerCharacter pc)
    {
        if (member.LifeState != 1)
            return false;
        if (pc.WorldID != member.WorldID || pc.LayerID != member.LayerID)
            return false;
        System.Numerics.Vector3 offset = RegionId.OffsetXZ(pc.Place.Position, pc.Place.Region, member.Place.Position, member.Place.Region);
        return SiegeFortress.IsPartyOffsetInRange(offset);
    }

    // The item of a quest reward to one player (AddItem_EXT kind 6, a new stack): fortress log
    // "Item" 26, or 0x385F {24} to the player and 27 when it fails. False when the notice could not
    // be made (asserted; the callers stop).
    private static bool GiveQuestItem(Game game, PlayerCharacter pc, uint dwFortressID, RefObjCommon refObj, int nRefItemID, int nCount)
    {
        pc.AddItemExt(game, 0, refObj.CodeName128, nCount, out ushort wResult, 6, 0, 0, 0, true, 0, null);
        byte byOperation;
        if (wResult == 1)
        {
            byOperation = 26;
        }
        else
        {
            if (pc.AllocClientMsg(SiegeFortress.MsgSiegeNotify) is not { } msg)
            {
                Diagnostics.AssertFail("CSiegeFortressMgr: siege quest item notice");
                return false;
            }
            msg.WriteByte(NotifyQuestItemFailed);
            pc.SendClientMsg(msg);
            byOperation = 27;
        }
        game.Services.Log.LogSiegeFortress(dwFortressID, "Item", byOperation, pc.CharID, unchecked((uint)nRefItemID), unchecked((uint)nCount));
        return true;
    }

    /// <summary>
    /// sub_6313E0 (GiveQuestItemToParty): every living party member in the player's world within
    /// 1000 of him gets the items (AddItem_EXT kind 6; 0x385F {24} when it fails) and the fortress
    /// log "Item" (26, 27 on failure). Asserted without the party, the player, the item or a member.
    /// </summary>
    public static void GiveQuestItemToParty(Game game, Party? party, PlayerCharacter? pc, uint dwFortressID, int nRefItemID, int nCount)
    {
        if (pc == null || party == null)
        {
            Diagnostics.AssertFail("CSiegeFortressMgr::GiveQuestItemToParty: no party or player");
            return;
        }
        if (game.Services.RefData.FindRefObj(nRefItemID) is not { } refObj)
        {
            Diagnostics.AssertFail("CSiegeFortressMgr::GiveQuestItemToParty: item " + nRefItemID);
            return;
        }
        IReadOnlyList<PartyMember> members = party.Members;
        for (int i = 0; i < members.Count; i++)
        {
            PartyMember? member = members[i];
            if (member == null)
            {
                Diagnostics.AssertFail("CSiegeFortressMgr::GiveQuestItemToParty: no member");
                return;
            }
            if (game.FindPlayerByJID(member.Info.ID) is not { } memberPC || !IsQuestMemberInRange(memberPC, pc))
                continue;
            if (!GiveQuestItem(game, memberPC, dwFortressID, refObj, nRefItemID, nCount))
                return;
        }
    }

    /// <summary>
    /// sub_631630 (GiveQuestSPToParty): every living party member in the player's world within 1000
    /// of him gets the skill points (OffsetExpPoint, the sign-extended value as the skill experience)
    /// and the fortress log "Skill Point" (26; the points as the third DWORD). Asserted without the
    /// party, the player or a member.
    /// </summary>
    public static void GiveQuestSPToParty(Game game, Party? party, uint dwFortressID, PlayerCharacter? pc, int nSP)
    {
        if (pc == null || party == null)
        {
            Diagnostics.AssertFail("CSiegeFortressMgr::GiveQuestSPToParty: no party or player");
            return;
        }
        IReadOnlyList<PartyMember> members = party.Members;
        for (int i = 0; i < members.Count; i++)
        {
            PartyMember? member = members[i];
            if (member == null)
            {
                Diagnostics.AssertFail("CSiegeFortressMgr::GiveQuestSPToParty: no member");
                return;
            }
            if (game.FindPlayerByJID(member.Info.ID) is not { } memberPC || !IsQuestMemberInRange(memberPC, pc))
                continue;
            memberPC.OffsetExpPoint(game, 0, 0, nSP, false);
            game.Services.Log.LogSiegeFortress(dwFortressID, "Skill Point", 26, memberPC.CharID, 0, unchecked((uint)nSP));
        }
    }

    /// <summary>
    /// sub_631050 (OnQuestKill): the kill of a victim with a quest type 1 .. 7 (type 6 only while the
    /// siege runs). The victim's top attacker (asserted without one), online or not, counts it
    /// (<see cref="AddQuestKill"/>); the victim's damage is cleared. The rewards go to him, or to
    /// the killer when he is not online. Then every
    /// _RefSiegeQuest row of the type whose RewardConditionTargetCount the count equals gives its
    /// _RefSiegeQuestReward rows: type 1 the item (to his party, <see cref="GiveQuestItemToParty"/>,
    /// or to him with the log "Item" 26 / 27 and 0x385F {24} on failure), type 2 the skill points of
    /// GUST_Mob_Exp times RewardValue (a party: of its average level, divided by the member count,
    /// <see cref="GiveQuestSPToParty"/>; else of his level, the log "Skill Point" 26). A row that does
    /// not accumulate resets his count. A null attacker, victim, quest or reward row asserts.
    /// </summary>
    /// <remarks>
    /// As the C++ passes it, the solo skill points go to OffsetExpPoint with a zero high DWORD (the
    /// 32-bit value zero-extended) and the log has them in the second DWORD, the party's in the third.
    /// </remarks>
    public void OnQuestKill(uint dwFortressID, CharacterObject? attacker, CharacterObject? chr, int nQuestType)
    {
        if (attacker == null || chr == null)
        {
            Diagnostics.AssertFail("CSiegeFortressMgr::OnQuestKill: no character");
            return;
        }
        if (nQuestType == 0 || nQuestType > SiegeQuestTypeCount)
            return;
        if (nQuestType == 6 && !IsSiegeRunning)
            return;
        if (FindTopAttacker(chr) is not { } top)
        {
            Diagnostics.AssertFail("CSiegeFortressMgr::OnQuestKill: no top attacker");
            return;
        }
        // The killer gets the reward when the top attacker has left the server (the original casts
        // the attacker unchecked; its caller passes a player only). The progress and its reset stay
        // with the top attacker.
        PlayerCharacter? pc = _game.FindPlayerByCharID(top.AttackerID) ?? attacker as PlayerCharacter;
        if (pc == null)
        {
            Diagnostics.AssertFail("CSiegeFortressMgr::OnQuestKill: the attacker is not a player");
            return;
        }
        uint dwCreditID = top.AttackerID;
        if (AddQuestKill(dwCreditID, nQuestType) is not { } count)
        {
            Diagnostics.AssertFail("CSiegeFortressMgr::OnQuestKill: AddQuestKill");
            return;
        }
        ClearQuestDamage(chr);

        Game game = _game;
        ReferenceData refData = game.Services.RefData;
        IReadOnlyList<RefSiegeQuest> quests = refData.SiegeQuests[(byte)nQuestType];
        for (int q = 0; q < quests.Count; q++)
        {
            RefSiegeQuest? quest = quests[q];
            if (quest == null)
            {
                Diagnostics.AssertFail("CSiegeFortressMgr::OnQuestKill: no quest");
                return;
            }
            if (count.Count != quest.RewardConditionTargetCount)
                continue;
            IReadOnlyList<RefSiegeQuestReward> rewards = refData.SiegeQuestRewards[quest.QuestID];
            for (int r = 0; r < rewards.Count; r++)
            {
                RefSiegeQuestReward? reward = rewards[r];
                if (reward == null)
                {
                    Diagnostics.AssertFail("CSiegeFortressMgr::OnQuestKill: no reward");
                    return;
                }
                if (reward.RewardType == QuestRewardItem)
                {
                    if (pc.Party is { } itemParty)
                    {
                        GiveQuestItemToParty(game, itemParty, pc, dwFortressID, reward.RewardRefID, reward.RewardValue);
                        continue;
                    }
                    if (refData.FindRefObj(reward.RewardRefID) is not { } refObj)
                    {
                        Diagnostics.AssertFail("CSiegeFortressMgr::OnQuestKill: item " + reward.RewardRefID);
                        return;
                    }
                    if (!GiveQuestItem(game, pc, dwFortressID, refObj, reward.RewardRefID, reward.RewardValue))
                        return;
                }
                else if (reward.RewardType == QuestRewardSkillPoint)
                {
                    if (pc.Party is { } spParty)
                    {
                        if (refData.GetLevelData(unchecked((int)spParty.AvgLevel)) is not { } partyLevel)
                        {
                            Diagnostics.AssertFail("CSiegeFortressMgr::OnQuestKill: level " + spParty.AvgLevel);
                            return;
                        }
                        uint dwSP = unchecked((uint)partyLevel.GUST_Mob_Exp * (uint)reward.RewardValue) / (uint)spParty.Members.Count;
                        GiveQuestSPToParty(game, spParty, dwFortressID, pc, unchecked((int)dwSP));
                        continue;
                    }
                    if (refData.GetLevelData(pc.Level) is not { } level)
                    {
                        Diagnostics.AssertFail("CSiegeFortressMgr::OnQuestKill: level " + pc.Level);
                        return;
                    }
                    int nSP = unchecked(level.GUST_Mob_Exp * reward.RewardValue);
                    pc.OffsetExpPoint(game, 0, 0, unchecked((uint)nSP), false);
                    game.Services.Log.LogSiegeFortress(dwFortressID, "Skill Point", 26, pc.CharID, unchecked((uint)nSP), 0);
                }
            }
            if (quest.IsAccumulation == 0)
                ResetQuestKills(nQuestType, dwCreditID);
        }
    }
}
