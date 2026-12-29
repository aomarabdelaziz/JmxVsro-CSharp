using JmxVsro.GameServer.Quests.Content.Alexandria;
using JmxVsro.GameServer.Quests.Content.China;
using JmxVsro.GameServer.Quests.Content.Europe;
using JmxVsro.GameServer.Quests.Content.Events;
using JmxVsro.GameServer.Quests.Content.Khotan;
using JmxVsro.GameServer.Quests.Content.Roc;
using JmxVsro.GameServer.Quests.Content.Special;
using JmxVsro.GameServer.Quests.Content.Taklamakan;
using JmxVsro.GameServer.Quests.Content.Trade;
using JmxVsro.GameServer.Quests.Content.Tutorial;
using JmxVsro.GameServer.Quests.Content.Westchina;
using JmxVsro.GameServer.Quests.Engine;

namespace JmxVsro.GameServer.Quests.Content;

/// <summary>
/// The quest and event objects written in code (the CQEV_* / CQNO_* / CQSP_* / CQTUTORIAL* classes,
/// static objects of the original such as g_QEVENT_GUIDE) that QuestScripts_Initialize adds to the
/// registry before the objects of the script lists, and the scripts' event handler.
/// </summary>
/// <remarks>
/// The classes are in the group folders (Events, Special, Tutorial, China, Westchina, Khotan, Trade,
/// Europe, Taklamakan, Alexandria, Roc) with their shared shapes in Shapes and Templates. The
/// original keeps one static object per class; here each game makes its own set.
/// </remarks>
internal static class QuestContent
{
    /// <summary>
    /// sub_9155B0 (QuestScripts_RegisterEvents): QEV_GUILD_SUPPORT, QEV_PANDORA_BOX_100LV,
    /// QEV_CHINS_COURAGE_BOX, QEV_CHINS_TRIAL_BOX, QEV_CHINS_CHALLENGE_BOX, QEV_CHINS_HERO_BOX;
    /// QEV_CH_EVENT_KISAENG_081201 when the shard's bFlagEvent is 1 (slot 39); QEV_WINTER_EVENT_2009
    /// when g_bWinterEvent2009 is 1.
    /// </summary>
    public static IEnumerable<QuestObject> CreateEvents(Game game, QuestServer server)
    {
        List<QuestObject> events =
        [
            new QEV_GUILD_SUPPORT(),
            new QEV_PANDORA_BOX_100LV(),
            new QEV_CHINS_COURAGE_BOX(),
            new QEV_CHINS_TRIAL_BOX(),
            new QEV_CHINS_CHALLENGE_BOX(),
            new QEV_CHINS_HERO_BOX(),
        ];
        if (server.GetShardInfo().FlagEvent == 1)
            events.Add(new QEV_CH_EVENT_KISAENG_081201());
        if (game.Config.WinterEvent2009)
            events.Add(new QEV_WINTER_EVENT_2009());
        return events;
    }

    /// <summary>
    /// sub_915680 (QuestScripts_RegisterObjects): the 190 quest objects of the content, in the
    /// original's order (the comments give the original's global objects).
    /// </summary>
    public static IEnumerable<QuestObject> CreateObjects(Game game) =>
        [
            new QuestEventGuide(),                  // g_QEVENT_GUIDE 0xD2EB44
            new QSP_ALL_POTION_3(),                 // g_QSP_ALL_POTION_3 0xD2F040
            new QNO_CH_PRIEST_1(),                  // g_QNO_CH_PRIEST_1 0xD31FD8
            new QNO_CH_SHAMAN_1(),                  // g_QNO_CH_SHAMAN_1 0xD32550
            new QNO_CH_POTION_2(),                  // g_QNO_CH_POTION_2 0xD2FEC8
            new QNO_CH_SHAMAN_2(),                  // g_QNO_CH_SHAMAN_2 0xD309B8
            new QNO_CH_POTION_4(),                  // g_QNO_CH_POTION_4 0xD2F3D8
            new QNO_CH_LOTTERY_1(),                 // g_QNO_CH_LOTTERY_1 0xD30F30
            new QNO_CH_POTION_5(),                  // g_QNO_CH_POTION_5 0xD2F950
            new QNO_CH_EUROPE_3(),                  // g_QNO_CH_EUROPE_3 0xD30440
            new QNO_CH_BIGMAN_1(),                  // g_QNO_CH_BIGMAN_1 0xD31A20
            new QNO_CH_LOTTERY_2(),                 // g_QNO_CH_LOTTERY_2 0xD314A8
            new QNO_WC_SMITH_3(),                   // g_QNO_WC_SMITH_3 0xD340A8
            new QNO_WC_SOLDIER_EA2_3(),             // g_QNO_WC_SOLDIER_EA2_3 0xD32AC8
            new QNO_WC_WAREHOUSE_W_2(),             // g_QNO_WC_WAREHOUSE_W_2 0xD335B8
            new QNO_WC_POTION_3(),                  // g_QNO_WC_POTION_3 0xD33B30
            new QNO_WC_POTION_4(),                  // g_QNO_WC_POTION_4 0xD34B98
            new QNO_WC_ACCESSORY_3(),               // g_QNO_WC_ACCESSORY_3 0xD33040
            new QNO_WC_WAREHOUSE_W_3(),             // g_QNO_WC_WAREHOUSE_W_3 0xD34620
            new QNO_WC_ARMOR_1(),                   // g_QNO_WC_ARMOR_1 0xD35110
            new QNO_WC_PRIEST1_1(),                 // g_QNO_WC_PRIEST1_1 0xD35688
            new QNO_WC_SOLDIER_SO_1(),              // g_QNO_WC_SOLDIER_SO_1 0xD35CE0
            new QNO_WC_PRIEST3_1(),                 // g_QNO_WC_PRIEST3_1 0xD35C00
            new QNO_KT_SMITH_2(),                   // g_QNO_KT_SMITH_2 0xD3AB50
            new QNO_KT_ACCESSORY_2(),               // g_QNO_KT_ACCESSORY_2 0xD39AE8
            new QNO_KT_SMITH_3(),                   // g_QNO_KT_SMITH_3 0xD3B0C8
            new QNO_KT_ACCESSORY_3(),               // g_QNO_KT_ACCESSORY_3 0xD3A060
            new QNO_KT_HORSE_1(),                   // g_QNO_KT_HORSE_1 0xD3A5D8
            new QSP_ALL_POTION_1(),                 // g_QSP_ALL_POTION_1 0xD2EB78
            new QNO_RM_FLYSHIP2_2(),                // g_QNO_RM_FLYSHIP2_2 0xD369B0
            new QNO_RM_FLYSHIP1_2(),                // g_QNO_RM_FLYSHIP1_2 0xD35EC0
            new QNO_RM_FLYSHIP1_3(),                // g_QNO_RM_FLYSHIP1_3 0xD36438
            new QNO_RM_SLAVE1_3(),                  // g_QNO_RM_SLAVE1_3 0xD38FF8
            new QNO_RM_SLAVE2_2(),                  // g_QNO_RM_SLAVE2_2 0xD39570
            new QNO_RM_OLDWOMAN_2(),                // g_QNO_RM_OLDWOMAN_2 0xD36F28
            new QNO_RM_OLDWOMAN_3(),                // g_QNO_RM_OLDWOMAN_3 0xD374A0
            new QNO_RM_OLDWOMAN_4(),                // g_QNO_RM_OLDWOMAN_4 0xD37A18
            new QNO_RM_OLDWOMAN_5(),                // g_QNO_RM_OLDWOMAN_5 0xD37F90
            new QNO_RM_OLDWOMAN_6(),                // g_QNO_RM_OLDWOMAN_6 0xD38508
            new QNO_RM_OLDWOMAN_7(),                // g_QNO_RM_OLDWOMAN_7 0xD38A80
            new QSP_ALL_POTION_2(),                 // g_QSP_ALL_POTION_2 0xD2EEC8
            new QNO_EU_CONS_2(),                    // g_QNO_EU_CONS_2 0xD3B640
            new QNO_EU_CONS_3_1(),                  // g_QNO_EU_CONS_3_1 0xD3BBB8
            new QNO_EU_CONS_4(),                    // g_QNO_EU_CONS_4 0xD3C130
            new QNO_EU_CONS_6(),                    // g_QNO_EU_CONS_6 0xD3C6A8
            new QNO_EU_CONS_7(),                    // g_QNO_EU_CONS_7 0xD3CC20
            new QNO_EU_EASTEU_1(),                  // g_QNO_EU_EASTEU_1 0xD3D198
            new QNO_EU_EASTEU_2(),                  // g_QNO_EU_EASTEU_2 0xD3D710
            new QNO_EU_EASTEU_3(),                  // g_QNO_EU_EASTEU_3 0xD3DC88
            new QNO_EU_EASTEU_4(),                  // g_QNO_EU_EASTEU_4 0xD3E200
            new QNO_EU_EASTEU_5(),                  // g_QNO_EU_EASTEU_5 0xD3E778
            new QNO_EU_EASTEU_8(),                  // g_QNO_EU_EASTEU_8 0xD3ECF0
            new QNO_EU_EASTEU_9(),                  // g_QNO_EU_EASTEU_9 0xD3F268
            new QNO_EU_EASTEU_11(),                 // g_QNO_EU_EASTEU_11 0xD3F7E0
            new QNO_EU_EASTEU_11_1(),               // g_QNO_EU_EASTEU_11_1 0xD3FD58
            new QNO_EU_EASTEU_12(),                 // g_QNO_EU_EASTEU_12 0xD402D0
            new QNO_EU_EASTEU_14(),                 // g_QNO_EU_EASTEU_14 0xD40848
            new QNO_EU_EASTEU_14_1(),               // g_QNO_EU_EASTEU_14_1 0xD40DC0
            new QNO_EU_EASTEU_15(),                 // g_QNO_EU_EASTEU_15 0xD41338
            new QNO_EU_EASTEU_17(),                 // g_QNO_EU_EASTEU_17 0xD418B0
            new QNO_EU_EASTEU_17_1(),               // g_QNO_EU_EASTEU_17_1 0xD41E28
            new QNO_EU_EASTEU_19(),                 // g_QNO_EU_EASTEU_19 0xD423A0
            new QNO_EU_EASTEU_21(),                 // g_QNO_EU_EASTEU_21 0xD42918
            new QNO_CA_HORSE_3(),                   // g_QNO_CA_HORSE_3 0xD42E90
            new QNO_EU_ADVENTURER_1(),              // g_QNO_EU_ADVENTURER_1 0xD43408
            new QNO_EU_FERRY2_1(),                  // g_QNO_EU_FERRY2_1 0xD43980
            new QNO_EU_GENERAL_1(),                 // g_QNO_EU_GENERAL_1 0xD43EF8
            new QNO_EU_GENERAL_2(),                 // g_QNO_EU_GENERAL_2 0xD44470
            new QNO_EU_IVY_1(),                     // g_QNO_EU_IVY_1 0xD449E8
            new QNO_EU_IVY_2(),                     // g_QNO_EU_IVY_2 0xD44F60
            new QNO_EU_IVY_3(),                     // g_QNO_EU_IVY_3 0xD454D8
            new QNO_EU_WITCH_1(),                   // g_QNO_EU_WITCH_1 0xD45A50
            new QNO_EU_WITCH_1_1(),                 // g_QNO_EU_WITCH_1_1 0xD45FC8
            new QNO_CA_GORIA_2(),                   // g_QNO_CA_GORIA_2 0xD46540
            new QNO_CA_GORIA_3(),                   // g_QNO_CA_GORIA_3 0xD46AB8
            new QNO_CA_GORIA_6(),                   // g_QNO_CA_GORIA_6 0xD47030
            new QNO_CA_GORIA_7(),                   // g_QNO_CA_GORIA_7 0xD475A8
            new QNO_CA_THIEF_2(),                   // g_QNO_CA_THIEF_2 0xD47B20
            new QNO_CA_THIEF_4(),                   // g_QNO_CA_THIEF_4 0xD48098
            new QNO_CA_THIEF_5(),                   // g_QNO_CA_THIEF_5 0xD48610
            new QNO_CA_TREASURE_4(),                // g_QNO_CA_TREASURE_4 0xD48B88
            new QNO_CA_TREASURE_5(),                // g_QNO_CA_TREASURE_5 0xD49100
            new QNO_CA_WAREHOUSE_1(),               // g_QNO_CA_WAREHOUSE_1 0xD49678
            new QNO_CA_WAREHOUSE_2(),               // g_QNO_CA_WAREHOUSE_2 0xD49BF0
            new QNO_CA_WAREHOUSE_3(),               // g_QNO_CA_WAREHOUSE_3 0xD4A168
            new QNO_CA_WAREHOUSE_4(),               // g_QNO_CA_WAREHOUSE_4 0xD4A6E0
            new QNO_EU_CONS_11(),                   // g_QNO_EU_CONS_11 0xD4AC58
            new QNO_TQ_FINDTHIEF_1(),               // g_QNO_TQ_FINDTHIEF_1 0xD4EDF8
            new QNO_TQ_FINDTHIEF_2(),               // g_QNO_TQ_FINDTHIEF_2 0xD4F370
            new QNO_TQ_GENERALORDER_1(),            // g_QNO_TQ_GENERALORDER_1 0xD4F8E8
            new QNO_TQ_GENERALORDER_4(),            // g_QNO_TQ_GENERALORDER_4 0xD4FE60
            new QNO_TQ_ORNAMENT_2(),                // g_QNO_TQ_ORNAMENT_2 0xD503D8
            new QNO_TQ_ORNAMENT_3(),                // g_QNO_TQ_ORNAMENT_3 0xD50950
            new QNO_TQ_ORNAMENT_4(),                // g_QNO_TQ_ORNAMENT_4 0xD50EC8
            new QNO_TQ_STONEBOARD_1(),              // g_QNO_TQ_STONEBOARD_1 0xD51440
            new QNO_TQ_STONEBOARD_2(),              // g_QNO_TQ_STONEBOARD_2 0xD519B8
            new QNO_TQ_STONEBOARD_4(),              // g_QNO_TQ_STONEBOARD_4 0xD51F30
            new QNO_TQ_BAEKRYOUNG_2(),              // g_QNO_TQ_BAEKRYOUNG_2 0xD524A8
            new QNO_TQ_BAEKRYOUNG_4(),              // g_QNO_TQ_BAEKRYOUNG_4 0xD52A20
            new QNO_TQ_BAEKRYOUNG_5(),              // g_QNO_TQ_BAEKRYOUNG_5 0xD52F98
            new QNO_TQ_BAEKRYOUNG_6(),              // g_QNO_TQ_BAEKRYOUNG_6 0xD53510
            new QNO_TQ_BAEKRYOUNG_9(),              // g_QNO_TQ_BAEKRYOUNG_9 0xD53A88
            new QNO_TQ_BAEKRYOUNG_10(),             // g_QNO_TQ_BAEKRYOUNG_10 0xD54000
            new QNO_TQ_BAEKRYOUNG_11(),             // g_QNO_TQ_BAEKRYOUNG_11 0xD54578
            new QNO_TQ_BAEKRYOUNG_12(),             // g_QNO_TQ_BAEKRYOUNG_12 0xD54AF0
            new QNO_TQ_BAEKRYOUNG_13(),             // g_QNO_TQ_BAEKRYOUNG_13 0xD55068
            new QNO_TQ_BAEKRYOUNG_14(),             // g_QNO_TQ_BAEKRYOUNG_14 0xD555E0
            new QNO_TQ_BAEKRYOUNG_15(),             // g_QNO_TQ_BAEKRYOUNG_15 0xD55B58
            new QNO_TQ_BAEKRYOUNG_16(),             // g_QNO_TQ_BAEKRYOUNG_16 0xD560D0
            new QNO_TQ_BAEKRYOUNG_17(),             // g_QNO_TQ_BAEKRYOUNG_17 0xD56648
            new QNO_CH_HWAN_1_1(),                  // g_QNO_CH_HWAN_1_1 0xD56BC0
            new QNO_CH_HWAN_1_2(),                  // g_QNO_CH_HWAN_1_2 0xD57138
            new QNO_CH_HWAN_1_3(),                  // g_QNO_CH_HWAN_1_3 0xD576B0
            new QNO_CH_HWAN_1_3_1(),                // g_QNO_CH_HWAN_1_3_1 0xD57C28
            new QNO_CH_HWAN_1_4(),                  // g_QNO_CH_HWAN_1_4 0xD581A0
            new QNO_CH_HWAN_1_4_1(),                // g_QNO_CH_HWAN_1_4_1 0xD58718
            new QNO_CH_HWAN_1_5(),                  // g_QNO_CH_HWAN_1_5 0xD58C90
            new QNO_CH_HWAN_1_6(),                  // g_QNO_CH_HWAN_1_6 0xD59208
            new QNO_EU_HWAN_1_1(),                  // g_QNO_EU_HWAN_1_1 0xD59780
            new QNO_EU_HWAN_1_2(),                  // g_QNO_EU_HWAN_1_2 0xD59CF8
            new QNO_EU_HWAN_1_3(),                  // g_QNO_EU_HWAN_1_3 0xD5A270
            new QNO_EU_HWAN_1_3_1(),                // g_QNO_EU_HWAN_1_3_1 0xD5A7E8
            new QNO_EU_HWAN_1_4(),                  // g_QNO_EU_HWAN_1_4 0xD5AD60
            new QNO_EU_HWAN_1_4_1(),                // g_QNO_EU_HWAN_1_4_1 0xD5B2D8
            new QNO_EU_HWAN_1_5(),                  // g_QNO_EU_HWAN_1_5 0xD5B850
            new QNO_EU_HWAN_1_6(),                  // g_QNO_EU_HWAN_1_6 0xD5BDC8
            new QNO_CH_HWAN_2_1(),                  // g_QNO_CH_HWAN_2_1 0xD5C340
            new QNO_CH_HWAN_2_2(),                  // g_QNO_CH_HWAN_2_2 0xD5C8B8
            new QNO_CH_HWAN_2_3(),                  // g_QNO_CH_HWAN_2_3 0xD5CE30
            new QNO_CH_HWAN_2_4(),                  // g_QNO_CH_HWAN_2_4 0xD5D3A8
            new QNO_CH_HWAN_2_5(),                  // g_QNO_CH_HWAN_2_5 0xD5D920
            new QNO_CH_HWAN_2_6(),                  // g_QNO_CH_HWAN_2_6 0xD5DE98
            new QNO_EU_HWAN_2_1(),                  // g_QNO_EU_HWAN_2_1 0xD5E410
            new QNO_EU_HWAN_2_2(),                  // g_QNO_EU_HWAN_2_2 0xD5E988
            new QNO_EU_HWAN_2_3(),                  // g_QNO_EU_HWAN_2_3 0xD5EF00
            new QNO_EU_HWAN_2_4(),                  // g_QNO_EU_HWAN_2_4 0xD5F478
            new QNO_EU_HWAN_2_5(),                  // g_QNO_EU_HWAN_2_5 0xD5F9F0
            new QNO_EU_HWAN_2_6(),                  // g_QNO_EU_HWAN_2_6 0xD5FF68
            new QNO_RM_MEETROC_1(),                 // g_QNO_RM_MEETROC_1 0xD604E0
            new QNO_RM_MEETROC_2(),                 // g_QNO_RM_MEETROC_2 0xD60A58
            new QNO_RM_MEETROC_6(),                 // g_QNO_RM_MEETROC_6 0xD60FD0
            new QNO_RM_MEETROC_ECT_1(),             // g_QNO_RM_MEETROC_ECT_1 0xD61548
            new QNO_RM_MEETROC_ECT_2(),             // g_QNO_RM_MEETROC_ECT_2 0xD61AC0
            new QNO_RM_MEETROC_ECT_3(),             // g_QNO_RM_MEETROC_ECT_3 0xD62038
            new QNO_RM_ARCHEMY_1(),                 // g_QNO_RM_ARCHEMY_1 0xD625B0
            new QNO_RM_ARCHEMY_2(),                 // g_QNO_RM_ARCHEMY_2 0xD62B28
            new QNO_RM_ARCHEMY_3(),                 // g_QNO_RM_ARCHEMY_3 0xD630A0
            new QNO_RM_ARCHEMY_4(),                 // g_QNO_RM_ARCHEMY_4 0xD63618
            new QNO_RM_ARCHEMY_5(),                 // g_QNO_RM_ARCHEMY_5 0xD63B90
            new QNO_RM_ARCHEMY_6(),                 // g_QNO_RM_ARCHEMY_6 0xD64108
            new QNO_RM_ARCHEMY_7(),                 // g_QNO_RM_ARCHEMY_7 0xD64680
            new QNO_RM_ARCHEMY_8(),                 // g_QNO_RM_ARCHEMY_8 0xD64BF8
            new QEV_ALL_BASIC_0(),                  // g_QEV_ALL_BASIC_0 0xD25780
            new QEV_ALL_BASIC_1(),                  // g_QEV_ALL_BASIC_1 0xD25D00
            new QEV_ALL_BASIC_2(),                  // g_QEV_ALL_BASIC_2 0xD26280
            new QEV_ALL_BASIC_3(),                  // g_QEV_ALL_BASIC_3 0xD26800
            new QEV_ALL_BASIC_4(),                  // g_QEV_ALL_BASIC_4 0xD26D80
            new QEV_ALL_BASIC_5(),                  // g_QEV_ALL_BASIC_5 0xD272F8
            new QEV_ALL_BASIC_6(),                  // g_QEV_ALL_BASIC_6 0xD27870
            new QEV_ALL_BASIC_7(),                  // g_QEV_ALL_BASIC_7 0xD27DE8
            new QEV_ALL_BASIC_8(),                  // g_QEV_ALL_BASIC_8 0xD28360
            new QEV_ALL_BASIC_9(),                  // g_QEV_ALL_BASIC_9 0xD288D8
            new QEV_ALL_BASIC_10(),                 // g_QEV_ALL_BASIC_10 0xD28E50
            new QEV_ALL_BASIC_11(),                 // g_QEV_ALL_BASIC_11 0xD293C8
            new QEV_ALL_BASIC_12(),                 // g_QEV_ALL_BASIC_12 0xD29940
            new QNO_TRADE_CH_SPECIAL2_1(),          // g_QNO_TRADE_CH_SPECIAL2_1 0xD4B1D0
            new QNO_TRADE_WC_SPECIAL2_1(),          // g_QNO_TRADE_WC_SPECIAL2_1 0xD4B748
            new QNO_TRADE_TK_SPECIAL_1(),           // g_QNO_TRADE_TK_SPECIAL_1 0xD4BCC0
            new QNO_TRADE_RM_SPECIAL_1(),           // g_QNO_TRADE_RM_SPECIAL_1 0xD4C238
            new QNO_TRADE_AM_SPECIAL_1(),           // g_QNO_TRADE_AM_SPECIAL_1 0xD4C7B0
            new QSP_CH_EXINVENTORY_1(),             // g_QSP_CH_EXINVENTORY_1 0xD4CD28
            new QSP_WC_EXINVENTORY_2(),             // g_QSP_WC_EXINVENTORY_2 0xD4D2A0
            new QSP_KT_EXINVENTORY_3(),             // g_QSP_KT_EXINVENTORY_3 0xD4D818
            new QSP_RM_EXINVENTORY_4(),             // g_QSP_RM_EXINVENTORY_4 0xD4DD90
            new QSP_EU_EXINVENTORY_1(),             // g_QSP_EU_EXINVENTORY_1 0xD4E308
            new QSP_CA_EXINVENTORY_2(),             // g_QSP_CA_EXINVENTORY_2 0xD4E880
            new QTUTORIAL2_CH_1(),                  // g_QTUTORIAL2_CH_1 0xD29EB8
            new QTUTORIAL2_CH_2(),                  // g_QTUTORIAL2_CH_2 0xD2A430
            new QTUTORIAL2_CH_3(),                  // g_QTUTORIAL2_CH_3 0xD2A9A8
            new QTUTORIAL2_CH_4(),                  // g_QTUTORIAL2_CH_4 0xD2AF20
            new QTUTORIAL2_CH_5(),                  // g_QTUTORIAL2_CH_5 0xD2B498
            new QTUTORIAL2_CH_7(),                  // g_QTUTORIAL2_CH_7 0xD2BA10
            new QTUTORIAL2_EU_1(),                  // g_QTUTORIAL2_EU_1 0xD2BF88
            new QTUTORIAL2_EU_2(),                  // g_QTUTORIAL2_EU_2 0xD2C500
            new QTUTORIAL2_EU_3(),                  // g_QTUTORIAL2_EU_3 0xD2CA78
            new QTUTORIAL2_EU_4(),                  // g_QTUTORIAL2_EU_4 0xD2CFF0
            new QTUTORIAL2_EU_5(),                  // g_QTUTORIAL2_EU_5 0xD2D568
            new QTUTORIAL2_EU_7(),                  // g_QTUTORIAL2_EU_7 0xD2DAE0
            new QTUTORIAL2_CH_6(),                  // g_QTUTORIAL2_CH_6 0xD2E058
            new QTUTORIAL2_EU_6(),                  // g_QTUTORIAL2_EU_6 0xD2E5D0
        ];

    /// <summary>g_GetHaveQuestID (CGetHaveQuestID, QEV_WINTER_EVENT_2009.h; BasicQuest.cpp SetQuestEventHandler): the scripts' event handler.</summary>
    public static IQuestEventHandler? CreateEventHandler(Game game, QuestManager manager) => new GetHaveQuestID(manager);
}
