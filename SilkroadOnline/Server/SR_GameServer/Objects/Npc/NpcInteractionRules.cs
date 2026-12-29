namespace JmxVsro.GameServer.Objects.Npc;

/// <summary>The interaction kinds of the NPCs the game server checks (GObjNPCNPC.cpp, GObjPC_MsgHandler.cpp).</summary>
public static class NpcInteraction
{
    /// <summary>1: the NPC's shop (InitShop; the buy / sell / buy back requests).</summary>
    public const byte Trade = 1;
    /// <summary>2: the talk (OnNPCTalkReq: talk state 5, event 1).</summary>
    public const byte Talk = 2;
    /// <summary>3: the chest (INTERACTION_CHEST).</summary>
    public const byte Chest = 3;
    /// <summary>4: the repair (CGObjNPCNPC::OnRepairRequest).</summary>
    public const byte Repair = 4;
    /// <summary>7: a designated return point (TELEPORT_FLAG_DESIGNATE, the reference's teleport flags).</summary>
    public const byte Designate = 7;
    /// <summary>10: the talk of event 18 (answered as kind 2).</summary>
    public const byte Talk18 = 10;
    /// <summary>12: the special trade (quotations; the talk answer adds a byte of the main process).</summary>
    public const byte SpecialTrade = 0x0C;
    /// <summary>13: buys the specialty goods at 0.75 of their reference price (CGObjNPCNPC::CalcSellPrice).</summary>
    public const byte SpecialtyBuyer = 0x0D;
    /// <summary>15: the guild chest (INTERACTION_GUILD_CHEST) / the guild (NPC_INTERACTION_GUILD).</summary>
    public const byte GuildChest = 0x0F;
    /// <summary>0x11: the gacha machine (CGObjNPCNPC::OnGachaRequest).</summary>
    public const byte Gacha = 0x11;
    /// <summary>0x12: the gacha operator (CGObjNPCNPC::OnInteraction18Request).</summary>
    public const byte GachaOperator = 0x12;
    /// <summary>0x23: the open market (OnNPCTalkReq: StartOpenMarketSearch).</summary>
    public const byte OpenMarket = 0x23;
}

/// <summary>
/// The interactions CGObjNPCNPC::Initialize (slot 212) adds by the code name
/// (NPCNPC_INTERACTION_RULE, GObjNPCNPC.cpp): when the code name contains one of the names of a
/// rule (strstr), its kinds are added in order (slot 89). The rules run in this order.
/// </summary>
public static class NpcInteractionRules
{
    private sealed record Rule(string[] Names, byte[] Kinds);

    private static readonly string[] s_warehouse = ["WAREHOUSE", "warehouse", "NPC_SD_M_AREA_WAREHOUSE", "NPC_SD_T_AREA_WAREHOUSE2"];
    private static readonly string[] s_smithArmor =
    [
        "NPC_CH_SMITH", "NPC_CH_ARMOR", "NPC_WC_SMITH", "NPC_WC_ARMOR", "NPC_KT_SMITH",
        "NPC_KT_ARMOR", "NPC_EU_SMITH", "NPC_EU_ARMOR", "NPC_CA_SMITH", "NPC_CA_ARMOR",
        "NPC_SD_M_AREA_SMITH", "NPC_SD_M_AREA_ARMOR", "NPC_SD_T_AREA_SMITH", "NPC_SD_T_AREA_ARMOR",
    ];
    private static readonly string[] s_smith =
    [
        "NPC_CH_SMITH", "NPC_WC_SMITH", "NPC_KT_SMITH", "NPC_EU_SMITH", "NPC_CA_SMITH",
        "NPC_SD_M_AREA_SMITH", "NPC_SD_T_AREA_SMITH",
    ];
    private static readonly string[] s_horse =
    [
        "NPC_CH_HORSE", "NPC_WC_HORSE", "NPC_KT_HORSE", "NPC_EU_HORSE", "NPC_CA_HORSE",
        "NPC_SD_M_AREA_HORSE",
    ];
    private static readonly string[] s_guild =
    [
        "NPC_CH_GENARAL_SP", "NPC_WC_GUILD", "NPC_KT_GUILD", "NPC_EU_GUILD", "NPC_CA_GUILD",
        "NPC_SD_M_AREA_GUILD", "NPC_SD_T_AREA_GUILD2",
    ];
    private static readonly string[] s_soldier = ["NPC_CH_SOLDIER_EM1", "NPC_EU_ADVICE3"];
    private static readonly string[] s_thiefBuy = ["NPC_TD_THIEF_BUY"];
    private static readonly string[] s_minister = ["NPC_CH_GENARAL_SW", "NPC_WC_GENARAL_SW", "NPC_KT_MINISTER"];
    private static readonly string[] s_merchant =
    [
        "NPC_CH_DOCTOR", "NPC_WC_DOCTOR", "NPC_KT_DESIGNER", "NPC_EU_MERCHANT", "NPC_CA_MERCHANT",
        "NPC_SD_M_AREA_MERCHANT",
    ];
    private static readonly string[] s_hunter =
    [
        "NPC_CH_GENARAL_SW", "NPC_WC_GENARAL_SW", "NPC_KT_MINISTER", "NPC_EU_HUNTER",
        "NPC_CA_HUNTER", "NPC_SD_M_AREA_HUNTER",
    ];
    private static readonly string[] s_thiefSell = ["NPC_TD_THIEF_SELL", "NPC_SD_T_AREA_THIEF"];
    private static readonly string[] s_special =
    [
        "NPC_CH_SPECIAL2", "NPC_WC_SPECIAL2", "NPC_TK_SPECIAL", "NPC_RM_SPECIAL", "NPC_EU_SPECIAL",
        "NPC_CA_SPECIAL", "NPC_SD_M_AREA_SPECIAL", "NPC_SD_M_AREA_SPECIAL2",
        "NPC_SD_M_AREA_SPECIAL3",
    ];
    private static readonly string[] s_official =
    [
        "NPC_CH_FORTRESS_OFFICIAL", "NPC_WC_FORTRESS_OFFICIAL", "NPC_KT_FORTRESS_OFFICIAL",
        "NPC_EU_FORTRESS_OFFICIAL", "NPC_CA_FORTRESS_OFFICIAL",
    ];
    private static readonly string[] s_manager =
    [
        "NPC_CH_FORTRESS_MANAGER1", "NPC_CH_FORTRESS_MANAGER2", "NPC_WC_FORTRESS_MANAGER1",
        "NPC_WC_FORTRESS_MANAGER2", "NPC_KT_FORTRESS_MANAGER", "NPC_EU_FORTRESS_MANAGER",
        "NPC_CA_FORTRESS_MANAGER1", "NPC_CA_FORTRESS_MANAGER2",
    ];
    private static readonly string[] s_battleAide =
    [
        "NPC_CH_FORTRESS_BATTLEAIDE1", "NPC_CH_FORTRESS_BATTLEAIDE2",
        "NPC_WC_FORTRESS_BATTLEAIDE1", "NPC_WC_FORTRESS_BATTLEAIDE2",
        "NPC_KT_FORTRESS_BATTLEAIDE", "NPC_EU_FORTRESS_BATTLEAIDE",
        "NPC_CA_FORTRESS_BATTLEAIDE1", "NPC_CA_FORTRESS_BATTLEAIDE2",
    ];
    private static readonly string[] s_fortressSmith =
    [
        "NPC_CH_FORTRESS_SMITH1", "NPC_CH_FORTRESS_SMITH2", "NPC_WC_FORTRESS_SMITH1",
        "NPC_WC_FORTRESS_SMITH2", "NPC_KT_FORTRESS_SMITH", "NPC_EU_FORTRESS_SMITH",
        "NPC_CA_FORTRESS_SMITH1", "NPC_CA_FORTRESS_SMITH2",
    ];
    private static readonly string[] s_trainer =
    [
        "NPC_CH_FORTRESS_TRAINER1", "NPC_CH_FORTRESS_TRAINER2", "NPC_WC_FORTRESS_TRAINER1",
        "NPC_WC_FORTRESS_TRAINER2", "NPC_KT_FORTRESS_TRAINER", "NPC_EU_FORTRESS_TRAINER",
        "NPC_CA_FORTRESS_TRAINER1", "NPC_CA_FORTRESS_TRAINER2",
    ];
    private static readonly string[] s_pulley =
    [
        "STRUCTURE_GATE_PULLEY_JA_01", "STRUCTURE_GATE_PULLEY_JA_02",
        "STRUCTURE_GATE_PULLEY_JA_03", "STRUCTURE_GATE_PULLEY_BJ_01",
        "STRUCTURE_GATE_PULLEY_BJ_02", "STRUCTURE_GATE_PULLEY_HT_01",
        "STRUCTURE_GATE_PULLEY_HT_02", "STRUCTURE_GATE_PULLEY_HT_03",
    ];
    private static readonly string[] s_agent = ["NPC_SD_THIEF_AGENT_CHANGER", "NPC_SD_GUILD_AGENT", "NPC_SD_GUILD_AGENT2", "NPC_SD_GUILD_AGENT3"];

    // The rules before the agents (0x4C6501 .. 0x4C6D5D).
    private static readonly Rule[] s_first =
    [
        new(s_warehouse, [3, 1]),
        new(s_smithArmor, [4]),
        new(s_smith, [0x20]),
        new(s_horse, [1, 0x0B]),
        new(s_guild, [0x0F, 1]),
        new(s_soldier, [0x1E]),
        new(s_thiefBuy, [0x0C, 0x0D]),
        new(s_minister, [0x0E]),
        new(s_merchant, [0x14]),
        new(s_hunter, [0x16]),
        new(s_thiefSell, [0x15]),
    ];

    // The rules after the agents (0x4C6E0B .. 0x4C75B1).
    private static readonly Rule[] s_second =
    [
        new(s_special, [0x0C]),
        new(s_official, [0x18, 1]),
        new(s_manager, [0x17]),
        new(s_battleAide, [0x19, 1]),
        new(s_fortressSmith, [0x1A, 4]),
        new(s_trainer, [0x1B]),
        new(s_pulley, [0x1F]),
    ];

    /// <summary>The rules before the agents.</summary>
    public static void ApplyFirst(NpcObject npc, string code) => Apply(npc, code, s_first);

    /// <summary>The rules after the agents.</summary>
    public static void ApplySecond(NpcObject npc, string code) => Apply(npc, code, s_second);

    /// <summary>The code name contains one of the agent names (hidden on a teenage shard).</summary>
    public static bool IsAgent(string code) => ContainsAny(code, s_agent);

    /// <summary>
    /// The single NPCs after the rules: the battle arena manager 0x21 or else exchanger 0x22, the
    /// open market 0x23, the flag world recall 0x27, the instance exit 0x29 (strstr), and the
    /// siege dungeon teleport 0x28 (the whole name, CompareStringA ignoring the case).
    /// </summary>
    public static void ApplyNamed(NpcObject npc, string code)
    {
        if (code.Contains("NPC_BATTLE_ARENA_MANAGER", StringComparison.Ordinal))
            npc.AddAvailableInteraction(0x21);
        else if (code.Contains("NPC_BATTLE_ARENA_EXCHANGER", StringComparison.Ordinal))
            npc.AddAvailableInteraction(0x22);
        if (code.Contains("NPC_OPEN_MARKET_JUEL", StringComparison.Ordinal))
            npc.AddAvailableInteraction(NpcInteraction.OpenMarket);
        if (code.Contains("NPC_FWORLD_RECALL_PARTY", StringComparison.Ordinal))
            npc.AddAvailableInteraction(0x27);
        if (code.Contains("NPC_INS_EXIT_TELEPORT", StringComparison.Ordinal))
            npc.AddAvailableInteraction(0x29);
        if (string.Equals(code, "NPC_SIEGE_DUNGEON_TELEPORT", StringComparison.OrdinalIgnoreCase))
            npc.AddAvailableInteraction(0x28);
    }

    private static void Apply(NpcObject npc, string code, Rule[] rules)
    {
        foreach (Rule rule in rules)
        {
            if (!ContainsAny(code, rule.Names))
                continue;
            foreach (byte byKind in rule.Kinds)
                npc.AddAvailableInteraction(byKind);
        }
    }

    private static bool ContainsAny(string code, string[] names)
    {
        foreach (string name in names)
        {
            if (code.Contains(name, StringComparison.Ordinal))
                return true;
        }
        return false;
    }
}
