using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Quests.Engine;
using JmxVsro.GameServer.Util;
using JmxVsro.NavMesh;

namespace JmxVsro.GameServer.Quests.Events;

/// <summary>
/// CSummonScrollEvent (SummonScrollEvent.h/.cpp; vftable 0xB3FB1C, 34 slots, 0x2C0 bytes; ctor
/// 0x933560): the base of the summon scroll / Pandora box events (CQEV_GUILD_SUPPORT 11000,
/// CQEV_PANDORA_BOX_100LV 10100; the IDs 10005 and 10111 are handled too). Using the item (slot 1)
/// summons monsters of the player's level around the player (one when the player is not in a
/// party); a summoned monster that dies (event 6, slot 28) drops gold three times and one pay item
/// picked by the ratios. Slot 21 (the set-up of the derived event) is pure.
/// </summary>
public abstract class SummonScrollEvent : QuestObject
{
    /// <summary>SUMMON_EVENT_10005.</summary>
    public const uint Event10005 = 10005;
    /// <summary>SUMMON_EVENT_PANDORA_BOX (CQEV_PANDORA_BOX_100LV).</summary>
    public const uint EventPandoraBox = 10100;
    /// <summary>SUMMON_EVENT_10111.</summary>
    public const uint Event10111 = 10111;
    /// <summary>SUMMON_EVENT_GUILD_SUPPORT (CQEV_GUILD_SUPPORT).</summary>
    public const uint EventGuildSupport = 11000;

    // EngineAngle::TwoPi (2pi as a double, as Nest.cs).
    private const double TwoPi = 2.0 * Math.PI;

    /// <summary>s_apszSummonMob: the monsters of SummonMonsters, one per level band.</summary>
    private static readonly string[] SummonMobs =
    [
        "MOB_CH_YEOHA", "MOB_CH_TIGER", "MOB_CH_WHITETIGER_CLON", "MOB_CH_CHAKJI",
        "MOB_WC_DEVILBUG", "MOB_WC_DEMONHORSE", "MOB_WC_EARTHGHOST", "MOB_WC_HYEONGCHEON",
        "MOB_OA_ONG", "MOB_OA_BLACKROBBERARCHER_CLON", "MOB_OA_REDSCORPION", "MOB_KT_BUNWANG",
        "MOB_KT_WHITESPIDER", "MOB_KK_ISHADE_CLON", "MOB_KK_PENON_W", "MOB_KK_YETI_CLON",
        "MOB_TK_EDIMMU", "MOB_DH_SOLDIEREARTHGHOST", "MOB_TK_DEVILEYE", "MOB_TK_BONESOLDIER",
        "MOB_TK_BONEHUNTER", "MOB_TK_BONEGENERAL", "MOB_RM_ANTELOPE", "MOB_RM_WINGTRIBESPEAR_CLON",
        "MOB_RM_WINGTRIBESPEAR",
    ];

    /// <summary>s_anSummonMobMaxLevel: the highest level of each band.</summary>
    private static readonly int[] SummonMobMaxLevels =
    [
        12, 15, 18, 20, 23, 25, 28, 32, 35, 38, 43, 46, 50, 53, 58, 61, 64, 68, 71, 74, 78, 81, 84,
        86, 90,
    ];

    /// <summary>The monsters slot 17 registers at (s_apszMob: the bands' and MOB_CH_STRONG_MANGNYANG).</summary>
    private static readonly string[] RegisteredMobs =
    [
        "MOB_CH_YEOHA", "MOB_CH_TIGER", "MOB_CH_WHITETIGER_CLON", "MOB_CH_CHAKJI",
        "MOB_WC_DEVILBUG", "MOB_WC_DEMONHORSE", "MOB_WC_EARTHGHOST", "MOB_WC_HYEONGCHEON",
        "MOB_OA_ONG", "MOB_OA_BLACKROBBERARCHER_CLON", "MOB_OA_REDSCORPION", "MOB_KT_BUNWANG",
        "MOB_KT_WHITESPIDER", "MOB_KK_ISHADE_CLON", "MOB_KK_PENON_W", "MOB_KK_YETI_CLON",
        "MOB_TK_EDIMMU", "MOB_DH_SOLDIEREARTHGHOST", "MOB_TK_DEVILEYE", "MOB_TK_BONESOLDIER",
        "MOB_TK_BONEHUNTER", "MOB_TK_BONEGENERAL", "MOB_RM_ANTELOPE",
        "MOB_RM_WINGTRIBESPEAR_CLON", "MOB_RM_WINGTRIBESPEAR", "MOB_CH_STRONG_MANGNYANG",
    ];

    /// <summary>STRONG_MOB_MIN_LEVEL.</summary>
    private const int StrongMobMinLevel = 30;
    /// <summary>STRONG_MOB_MAX_LEVEL.</summary>
    private const int StrongMobMaxLevel = 110;

    /// <summary>s_apszStrongMob: the monsters of SummonStrongMonsters by level (30 .. 110).</summary>
    private static readonly string[] StrongMobs =
    [
        "MOB_EVE_STRONG_WC_HYEONGCHEON", "MOB_EVE_STRONG_CA_PERYTON_CLON",
        "MOB_EVE_STRONG_OA_SCORPION", "MOB_EVE_STRONG_CA_ONG_CLON", "MOB_EVE_STRONG_CA_ONG",
        "MOB_EVE_STRONG_OA_YEOWA_CLON", "MOB_EVE_STRONG_OA_BLACKROBBERARCHER",
        "MOB_EVE_STRONG_CA_MONKEY_CLON", "MOB_EVE_STRONG_OA_BLACKROBBER",
        "MOB_EVE_STRONG_CA_GOLEM_CLON", "MOB_EVE_STRONG_OA_REDSCORPION",
        "MOB_EVE_STRONG_OA_REDEYEGHOST", "MOB_EVE_STRONG_OA_REDEYEGHOST_CLON",
        "MOB_EVE_STRONG_KT_ONG_CLON2", "MOB_EVE_STRONG_KT_BUNWANG_CLON",
        "MOB_EVE_STRONG_KT_BUNWANG", "MOB_EVE_STRONG_KT_DESERTTRUNKZ_CLON",
        "MOB_EVE_STRONG_KT_WHITESPIDER_CLON", "MOB_EVE_STRONG_KT_WHITESPIDER",
        "MOB_EVE_STRONG_KT_MUJIGI", "MOB_EVE_STRONG_KT_MUJIGI_CLON", "MOB_EVE_STRONG_KK_ISHADE",
        "MOB_EVE_STRONG_KK_SPIDER_CLON", "MOB_EVE_STRONG_KK_SPIDER", "MOB_EVE_STRONG_KK_PENON_F",
        "MOB_EVE_STRONG_KK_PENON_W", "MOB_EVE_STRONG_KK_PLANAR", "MOB_EVE_STRONG_KK_PLANAR_CLON",
        "MOB_EVE_STRONG_KK_GWHITESPIDER", "MOB_EVE_STRONG_KK_YETI", "MOB_EVE_STRONG_KK_YETI_CLON",
        "MOB_EVE_STRONG_DH_BUGGHOST_CLON", "MOB_EVE_STRONG_DH_WORKEARTHGHOST_CLON",
        "MOB_EVE_STRONG_DH_BUGGHOST", "MOB_EVE_STRONG_DH_WORKEARTHGHOST",
        "MOB_EVE_STRONG_DH_SOLDIEREARTHGHOST_CLON", "MOB_EVE_STRONG_DH_SOLDIEREARTHGHOST",
        "MOB_EVE_STRONG_DH_BLINDMON_CLON", "MOB_EVE_STRONG_DH_BLINDMON",
        "MOB_EVE_STRONG_DH_YACHA_CLON", "MOB_EVE_STRONG_RM_FEATHERMASK_CLON",
        "MOB_EVE_STRONG_TK_BONESOLDIER_CLON", "MOB_EVE_STRONG_RM_ROCKY_CLON",
        "MOB_EVE_STRONG_RM_FEATHERMASK", "MOB_EVE_STRONG_TK_BONEHUNTER_CLON",
        "MOB_EVE_STRONG_RM_GOAT_CLON", "MOB_EVE_STRONG_TK_BONEHUNTER",
        "MOB_EVE_STRONG_TK_BONEMAGE_CLON", "MOB_EVE_STRONG_RM_WINGTRIBE_CLON",
        "MOB_EVE_STRONG_TK_BONEGENERAL_CLON", "MOB_EVE_STRONG_RM_WINGTRIBE",
        "MOB_EVE_STRONG_TQ_TOMBSOLDIER_CLON2", "MOB_EVE_STRONG_RM_ANTELOPE_CLON",
        "MOB_EVE_STRONG_TQ_QINSHITOMBSTONE_CLON", "MOB_EVE_STRONG_TQ_TOMBARCHER_CLON2",
        "MOB_EVE_STRONG_RM_WINGTRIBESPEAR_CLON", "MOB_EVE_STRONG_TQ_TOMBSTONEGHOST_CLON2",
        "MOB_EVE_STRONG_RM_WINGTRIBESPEAR", "MOB_EVE_STRONG_TQ_ROYALSOLDIER_CLON2",
        "MOB_EVE_STRONG_TQ_ROYALSOLDIER_CLON", "MOB_EVE_STRONG_TQ_TOMBBUGGHOST_CLON2",
        "MOB_EVE_STRONG_TQ_SNAKESLAVE_CLON2", "MOB_EVE_STRONG_TQ_SNAKEWOMAN_CLON2",
        "MOB_EVE_STRONG_TQ_SNAKESLAVE_CLON", "MOB_EVE_STRONG_TQ_SNAKEDEMON_CLON2",
        "MOB_EVE_STRONG_TQ_SNAKESLAVE", "MOB_EVE_STRONG_TQ_SNAKEDEMON_CLON",
        "MOB_EVE_STRONG_TQ_SNAKEMAN_CLON2", "MOB_EVE_STRONG_TQ_SNAKEMAN_CLON",
        "MOB_EVE_STRONG_TQ_SNAKEMAN", "MOB_EVE_STRONG_TQ_MANGNYANG", "MOB_EVE_STRONG_SD_WENEG",
        "MOB_EVE_STRONG_SD_KEISAS", "MOB_EVE_STRONG_SD_SAND_HYENA", "MOB_EVE_STRONG_SD_RERET",
        "MOB_EVE_STRONG_SD_MUMMY_RAGE", "MOB_EVE_STRONG_SD_TELBASTA", "MOB_EVE_STRONG_SD_EVILBUG",
        "MOB_EVE_STRONG_SD_BLOODKHEPRI", "MOB_EVE_STRONG_SD_AKERU", "MOB_EVE_STRONG_SD_SOPEDU",
    ];

    /// <summary>CSummonScrollEvent::ctor (0x933560): the ID 0, both WORDs of the world instance 1.</summary>
    protected SummonScrollEvent(string codeName) : base(codeName)
    {
        ID = 0;
    }

    /// <summary>+030 m_nPayItemCount.</summary>
    public int PayItemCount;
    /// <summary>+034 m_nRatioCount.</summary>
    public int RatioCount;
    /// <summary>+038 m_nDropItemCount.</summary>
    public int DropItemCount;
    /// <summary>+03C m_afCumRatio: the cumulative ratios of the pay items.</summary>
    public readonly float[] CumulativeRatios = new float[40];
    /// <summary>+0DC m_afDropRatio: as in CNormalEvent.</summary>
    public readonly float[] DropRatios = new float[20];
    /// <summary>+12C m_afRatio: percent per pay item.</summary>
    public readonly float[] Ratios = new float[40];
    /// <summary>+1CC m_apszPayItem: the pay item code names.</summary>
    public readonly string?[] PayItems = new string?[40];
    /// <summary>+26C m_apszDropItem: the scroll / box items.</summary>
    public readonly string?[] DropItems = new string?[20];
    /// <summary>+2BC m_dwWorldInstance (low WORD): the game world of the summons (1; slot 1 copies the player's).</summary>
    public ushort WorldID = 1;
    /// <summary>+2BE m_dwWorldInstance (high WORD): the layer of the summons (1).</summary>
    public ushort LayerID = 1;

    /// <summary>
    /// Slot 1 (vf01 0x933B90): the item is used in a field region (the region's IsBattleField, +2)
    /// by a player of level 10 or more (30 for the events 10100 and 11000, which are refused in the
    /// worlds of CGameWorldMgr::Sub5F6C90). 10100 goes to slot 24; 10005, 11000 and 10111 summon
    /// one monster when the item is the event's first drop item and the player is not in a party
    /// (none otherwise). The player's world instance becomes the summons' first.
    /// </summary>
    /// <remarks>The original returns 1 / 0 as an int; true / false here.</remarks>
    public override bool CheckRaise(Game game, PlayerCharacter pc, InventoryItem item)
    {
        NavPlace pos = pc.Place;
        WorldID = pc.WorldID;
        LayerID = pc.LayerID;
        if (game.RefData.FindRegion(pos.Region.Value) is not { } region)
            return false;
        if (region.IsBattleField == 0)
        {
            if (ID == Event10005 || ID == EventGuildSupport)
            {
                pc.SendQuestEventMessage("SN_TALK_QEV_CH_EVENT_0818_01");
            }
            else if (ID == EventPandoraBox || ID == Event10111)
            {
                pc.SendQuestEventMessage("SN_TALK_QEV_CH_EVENT_KISAENG_060517_N");
                return false;
            }
            return false;
        }
        if (pc.Level < 30 && (ID == EventPandoraBox || ID == EventGuildSupport))
        {
            pc.SendQuestEventMessage("UIIT_MSG_PANDORA_USE_ERROR");
            return false;
        }
        if (ID == EventPandoraBox || ID == EventGuildSupport)
        {
            if (game.IsNoScrollWorld(pc.WorldID))
            {
                pc.SendQuestEventMessage("UIIT_MSG_ARENA_ERR_PANDORA_USE");
                return false;
            }
        }
        if (pc.Level < 10)
        {
            pc.SendQuestEventMessage("SN_TALK_QEV_CH_EVENT_0729_02");
            return false;
        }
        if (ID != Event10005 && ID != EventGuildSupport && ID != Event10111)
        {
            if (ID != EventPandoraBox)
                return false;
            OnUseBox(game, pc, pos);
            pc.SendQuestEventMessage("SN_TALK_QEV_CH_EVENT_KISAENG_060517_M");
            return true;
        }
        // A party member's count stays 0: the original stores the party's +8 into another local
        // and summons nothing.
        int nCount = 0;
        if (QuestServer.CompareText(item.Record.RefObj?.CodeName128 ?? string.Empty, DropItems[0] ?? string.Empty) == 0)
        {
            if (pc.Party == null)
            {
                nCount = 1;
                pc.SendQuestEventMessage("SN_TALK_QEV_CH_EVENT_0729_03");
            }
            else
            {
                pc.SendQuestEventMessage("SN_TALK_QEV_CH_EVENT_KISAENG_060517_L");
            }
        }
        if (ID == EventGuildSupport)
            SummonStrongMonsters(game, pc, nCount);
        else
            SummonMonsters(game, pc, nCount);
        return true;
    }

    /// <summary>
    /// Slot 2 (vf02 0x933880): the events 4, 6, 9, 15, 20, 21 and 28 go to slots 27 .. 33 (their
    /// result is the result). An unknown event is asserted and logged, 0.
    /// </summary>
    public override int RaiseEvent(Game game, GameObject? obj, int nEvent, int nKind, object? arg)
    {
        switch (nEvent)
        {
            case 4: return OnEvent04(game, obj, 4, nKind, arg);
            case 6: return OnEvent06(game, obj, 6, nKind, arg);
            case 9: return OnEvent09(game, obj, 9, nKind, arg);
            case 15: return OnEvent15(game, obj, 15, nKind, arg);
            case 20: return OnEvent20(game, obj, 20, nKind, arg);
            case 21: return OnEvent21(game, obj, 21, nKind, arg);
            case 28: return OnEvent28(game, obj, 28, nKind, arg);
            default:
                Diagnostics.AssertFail($"UNHANDLED QUEST EVENT!! EVENTID[{nEvent}]");
                return 0;
        }
    }

    /// <summary>
    /// Slot 3 (vf03 0x934A20): the registrations of the events 4 and 21 into the player's volatile
    /// data of the event (slots 0 and 3). 1 when the last one was made.
    /// </summary>
    /// <remarks>The original returns the last registration as a DWORD; without the event's data nothing is kept here.</remarks>
    public override int OnAccepted(Game game, PlayerCharacter pc)
    {
        object?[]? data = pc.Quests.FindEventData(ID);
        QuestEventRegistration? e04 = pc.RegisterEventHandler(1, ID, 4);
        QuestEventRegistration? e21 = pc.RegisterEventHandler(1, ID, 21);
        if (data != null)
        {
            data[0] = e04;
            data[3] = e21;
        }
        return e21 != null ? 1 : 0;
    }

    /// <summary>Slot 4 (vf04 0x933860): "Quest Uninitialize: [%d]" logged. 0.</summary>
    public override int Uninitialize(Game game) => game.Quests.Server.Log(0, $"Quest Uninitialize: [{(int)ID}]");

    /// <summary>
    /// Slot 17 (vf17 0x933640): an event, automatic; the set-up (slot 21; a failure asserted and
    /// logged "Quest SetupConfig fail : %d", 0), every pay and drop item code name checked
    /// ("false codename[ ITEM] in Quest : [%d] -> %s", asserted, 0), the drop items registered
    /// (slot 25), the cumulative ratios, the summoned monsters and MOB_CH_STRONG_MANGNYANG
    /// registered (slot 26; a failure asserted, 0). 1.
    /// </summary>
    public override int Initialize(Game game)
    {
        IsEvent = 1;
        AutoQuest = 1;
        QuestServer server = game.Quests.Server;
        if (SetupConfig(game) == 0)
        {
            Diagnostics.AssertFail("CSummonScrollEvent::Slot17: SetupConfig");
            server.Log(0x2000000, $"Quest SetupConfig fail : {ID}");
            return 0;
        }
        for (int i = 0; i < PayItemCount; ++i)
        {
            if (!server.IsRefObjCodeName(PayItems[i] ?? string.Empty))
            {
                Diagnostics.AssertFail("CSummonScrollEvent::Slot17: " + PayItems[i]);
                server.Log(0x2000000, $"false codename[ ITEM] in Quest : [{ID}] -> {PayItems[i]}");
                return 0;
            }
        }
        for (int i = 0; i < DropItemCount; ++i)
        {
            string codeName = DropItems[i] ?? string.Empty;
            if (!server.IsRefObjCodeName(codeName))
            {
                Diagnostics.AssertFail("CSummonScrollEvent::Slot17: " + codeName);
                server.Log(0x2000000, $"false codename[ ITEM] in Quest : [{ID}] -> {DropItems[i]}");
                return 0;
            }
            if (RegisterAtItem(game, codeName) == 0)
            {
                Diagnostics.AssertFail("CSummonScrollEvent::Slot17: RegisterAtItem " + codeName);
                return 0;
            }
        }
        BuildCumulativeRatios();
        for (int i = 0; i < RegisteredMobs.Length; ++i)
        {
            if (RegisterAtMob(game, RegisteredMobs[i]) == 0)
            {
                Diagnostics.AssertFail("CSummonScrollEvent::Slot17: RegisterAtMob " + RegisteredMobs[i]);
                return 0;
            }
        }
        return 1;
    }

    /// <summary>Slot 21 (pure): the set-up of the derived event (ID, counts, ratios, items).</summary>
    public abstract int SetupConfig(Game game);

    /// <summary>Slot 22 (nullsub_1 0x66B100): the level -> monster table of the derived event.</summary>
    public virtual void SetupLevelMonsters(Game game)
    {
    }

    /// <summary>
    /// Slot 23 (nullsub_7 0x934DA0, ret 0xC): the monsters of a level (CQEV_PANDORA_BOX_100LV fills
    /// a spawn list and its count). 0 in the base (eax not set).
    /// </summary>
    public virtual int GetLevelMonsters(Game game, int nLevel, List<uint> refObjIDs, ref byte byCount) => 0;

    /// <summary>Slot 24 (ReturnConst_1_5 0x9856E0, ret 8): the use of the Pandora box (event 10100): the player and its position. 1.</summary>
    public virtual int OnUseBox(Game game, PlayerCharacter pc, NavPlace place) => 1;

    /// <summary>Slot 25 (vf25 0x934B20; CQuestBase::RegisterAtItemObj): the event registered at the reference object of the drop item code name.</summary>
    public virtual int RegisterAtItem(Game game, string codeName) => RegisterAtItemObj(game, codeName);

    /// <summary>
    /// Slot 26 (vf26 0x933980): the event registered at the reference object of the monster code
    /// name in the monster events (g_mapRefObjEventIDs, once). 1; a code name without a reference
    /// object (or with the ID 0) asserted, 0.
    /// </summary>
    public virtual int RegisterAtMob(Game game, string codeName)
    {
        if (game.RefData.FindRefObjByCodeName(codeName) is not { } refObj)
        {
            Diagnostics.AssertFail("CSummonScrollEvent::RegisterAtMob: " + codeName);
            return 0;
        }
        uint dwRefObjID = (uint)refObj.ID;
        if (dwRefObjID == 0)
        {
            Diagnostics.AssertFail("CSummonScrollEvent::RegisterAtMob: ID 0 " + codeName);
            return 0;
        }
        QuestLookups.Add(game.Quests.Lookups.RefObjEventIDs, dwRefObjID, ID);
        return 1;
    }

    /// <summary>
    /// Slot 27 (vf27 0x9348B0): event 4: the summon events (10005, 10100, 11000, 10111) wait for the
    /// death of their monsters (the player gets event 6; 1 when made, the original returns the
    /// registration). Else the ID.
    /// </summary>
    public virtual int OnEvent04(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        uint dwID = ID;
        if (dwID == Event10005 || dwID == EventPandoraBox || dwID == EventGuildSupport || dwID == Event10111)
            return (other as CharacterObject)?.RegisterEventHandler(1, dwID, 6) != null ? 1 : 0;
        return unchecked((int)dwID);
    }

    /// <summary>
    /// Slot 28 (vf28 0x9348F0): a monster of class 7 (the summoned ones) of an event other than
    /// 10100 / 11000 dies: three gold drops of the monster's level (4 x the _RefDropGold value,
    /// RefMagicOptTables::PickDropGold) and one pay item (index 0 with the count 2500, else 1) for
    /// the player. The pay item drop's result; the ID for 10100 / 11000, the class for another class.
    /// </summary>
    /// <remarks>An object that is not a monster has no class here (the original calls the IGObj stub): 0.</remarks>
    public virtual int OnEvent06(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (ID == EventPandoraBox || ID == EventGuildSupport)
            return unchecked((int)ID);
        if (obj is not MonsterObject monster)
            return 0;
        byte byClass = monster.Class;
        if (byClass != 7)
            return byClass;
        uint dwOwnerID = (other as GameObject)?.GameID ?? 0;
        for (int i = 3; i > 0; --i)
        {
            int nGold = game.DropGenerator.PickDropGold(monster.Level);
            if (nGold > 0)
                monster.ForceDropItem(game, "ITEM_ETC_GOLD_03", unchecked((int)(4u * (uint)nGold)), dwOwnerID, 0, true, false, 0, null);
        }
        int nIndex = PickPayItemIndex(game);
        int nDropCount = nIndex != 0 ? 1 : 2500;
        return monster.ForceDropItem(game, PayItems[nIndex] ?? string.Empty, nDropCount, dwOwnerID, 0, true, false, 0, null);
    }

    /// <summary>Slot 29 (nullsub_6 0x92F270): event 9; 0.</summary>
    public virtual int OnEvent09(Game game, GameObject? obj, int nEvent, int nKind, object? other) => 0;
    /// <summary>Slot 30 (nullsub_6): event 15; 0.</summary>
    public virtual int OnEvent15(Game game, GameObject? obj, int nEvent, int nKind, object? other) => 0;
    /// <summary>Slot 31 (nullsub_6): event 21; 0.</summary>
    public virtual int OnEvent21(Game game, GameObject? obj, int nEvent, int nKind, object? other) => 0;
    /// <summary>Slot 32 (nullsub_6): event 20; 0.</summary>
    public virtual int OnEvent20(Game game, GameObject? obj, int nEvent, int nKind, object? other) => 0;
    /// <summary>Slot 33 (nullsub_6): event 28; 0.</summary>
    public virtual int OnEvent28(Game game, GameObject? obj, int nEvent, int nKind, object? other) => 0;

    /// <summary>sub_934A70: the cumulative ratios of the pay items (over the pay item count).</summary>
    public void BuildCumulativeRatios()
    {
        CumulativeRatios[0] = Ratios[0];
        for (int i = 1; i < PayItemCount; ++i)
            CumulativeRatios[i] = Ratios[i] + CumulativeRatios[i - 1];
    }

    /// <summary>sub_934AB0: a pay item index by a draw of 0 .. 100 against the cumulative ratios (the first one above the draw); 0 when none is.</summary>
    public int PickPayItemIndex(Game game)
    {
        float fRand = (float)(game.Quests.Server.Rand() / 32767.0);
        float fDraw = (float)(fRand * 100.0 + 0.0);
        int nCount = PayItemCount;
        if (nCount <= 0)
            return 0;
        for (int i = 0; i < nCount; ++i)
        {
            if (CumulativeRatios[i] > fDraw)
                return i;
        }
        return 0;
    }

    /// <summary>
    /// sub_933EE0: event 11000: <paramref name="nCount"/> monsters MOB_EVE_STRONG_* of the player's
    /// level (30 .. 110; nothing below 30, the level cut to 110) around the player.
    /// </summary>
    public void SummonStrongMonsters(Game game, PlayerCharacter pc, int nCount)
    {
        NavPlace pos = pc.Place;
        int nLevel = pc.Level;
        if (nLevel < StrongMobMinLevel)
            return;
        if (nLevel > StrongMobMaxLevel)
            nLevel = StrongMobMaxLevel;
        string mob = StrongMobs[nLevel - StrongMobMinLevel];
        uint dwRefObjID = GetRefObjID(game, mob);
        uint dwAI = game.Quests.Server.GetAIOfCodeName(mob, 0);
        SpawnAround(game, dwRefObjID, dwAI, pos, nCount);
    }

    /// <summary>
    /// sub_934470: <paramref name="nCount"/> monsters of the first level band (up to 90) that holds
    /// the player's level (nothing below 10) around the player. The ID of every band's monster is
    /// looked up until the band is found.
    /// </summary>
    public void SummonMonsters(Game game, PlayerCharacter pc, int nCount)
    {
        NavPlace pos = pc.Place;
        int nLevel = pc.Level;
        if (nLevel < 10)
            return;
        if (nLevel > 90)
            nLevel = 90;
        uint dwRefObjID = 0;
        uint dwAI = 0;
        for (int i = 0; i < SummonMobs.Length; ++i)
        {
            uint dwID = GetRefObjID(game, SummonMobs[i]);
            if (nLevel <= SummonMobMaxLevels[i])
            {
                dwRefObjID = dwID;
                dwAI = game.Quests.Server.GetAIOfCodeName(SummonMobs[i], 0);
                break;
            }
        }
        SpawnAround(game, dwRefObjID, dwAI, pos, nCount);
    }

    /// <summary>
    /// The summon loop of sub_933EE0 / sub_934470: a random angle (whole radians 0 .. 6, passed as
    /// the angle WORD) and a radius of 20 .. 100 around the position; kind 1, no owner, flags 7. The
    /// place has no cell and no mesh object.
    /// </summary>
    private void SpawnAround(Game game, uint dwRefObjID, uint dwAI, NavPlace pos, int nCount)
    {
        QuestServer server = game.Quests.Server;
        uint dwWorldInstance = (uint)WorldID | ((uint)LayerID << 16);
        for (int i = nCount; i > 0; --i)
        {
            float fRand = (float)(server.Rand() / 32767.0);
            float fAngle = (float)(fRand * TwoPi + 0.0);
            fRand = (float)(server.Rand() / 32767.0);
            float fRadius = (float)(fRand * 80.0 + 20.0);
            NavPlace place = new(pos.Region, pos.Position);
            server.SpawnMonster(dwWorldInstance, 1, unchecked((int)dwRefObjID), dwAI, place, (ushort)(int)fAngle, fRadius, null, 7);
        }
    }

    /// <summary>sub_934CC0: the reference object ID of the code name; asserted and 0 without one.</summary>
    public static uint GetRefObjID(Game game, string codeName)
    {
        if (game.RefData.FindRefObjByCodeName(codeName) is { } refObj)
            return (uint)refObj.ID;
        Diagnostics.AssertFail("CSummonScrollEvent::GetRefObjID: " + codeName);
        return 0;
    }
}
