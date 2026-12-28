using JmxVsro.GameServer.Objects;

namespace JmxVsro.GameServer.Commands;

/// <summary>
/// The default handlers of the client packets (the dynamic initializers PC_MSG_TABLE_INIT,
/// sub_50D0C0, and CHAR_MSG_TABLE_INIT): every opcode of the original tables, each with its
/// handler or, until its phase ports it, <see cref="PlayerCommandTable.Pending"/>.
/// </summary>
public static class PlayerCommands
{
    /// <summary>The table of the original with the handlers ported so far.</summary>
    public static PlayerCommandTable CreateDefault()
    {
        PlayerCommandTable table = new();
        RegisterCharacterTable(table);
        RegisterPlayerTable(table);
        return table;
    }

    // CHAR_MSG_TABLE_INIT (GObjChar_2.cpp).
    private static void RegisterCharacterTable(PlayerCommandTable table)
    {
        MovementCommands.Register(table);                                   // 0x7021 .. 0x7024, 0x704F
        ChatCommands.Register(table);                                       // 0x7025, 0x7091
        SkillCommands.Register(table);                                      // 0x7070 OnSkillRequest, 0x7074 OnAutoCommandRequest
        StorageCommands.RegisterCharacter(table);                           // 0x7034 StorageOperation
    }

    // PC_MSG_TABLE_INIT (GObjPC_MsgHandler.cpp): the opcodes of each feature; the order of the
    // original matters only for its duplicate asserts, which no opcode hits.
    private static void RegisterPlayerTable(PlayerCommandTable table)
    {
        // The handlers of this phase.
        table.RegisterPlayer(0x7158, OnClientConfigRequest);
        table.RegisterPlayer(0x700F, OnNoOpRequest);
        table.RegisterPlayer(0x70C0, OnNoOpRequest);
        table.RegisterPlayer(0x70B6, OnSkippedRequest);
        table.RegisterPlayer(0x70ED, OnSkippedRequest);
        table.RegisterPlayer(0x700D, OnShardLocaleCheckRequest);

        // The steps of Phase 2 part 3 that follow.
        LogoutCommands.Register(table);                                     // 0x7005, 0x7006, 0x705B
        NpcCommands.Register(table);                                        // 0x7045, 0x7046, 0x704B, 0x703C, 0x7059
        TeleportCommands.Register(table);                                   // 0x705A, 0x751D

        // Items (Phase 3): storage, NPC talk and shops, exchange, stall, enchant, sockets, silk mall, open market.
        StorageCommands.RegisterPlayer(table);                              // 0x7034
        UseItemCommands.Register(table);                                    // 0x704C
        ExchangeCommands.Register(table);                                   // 0x7080 .. 0x7084
        StallCommands.Register(table);                                      // 0x70B1 .. 0x70B5, 0x70BA
        EnchantCommands.Register(table);                                    // 0x7150, 0x7151, 0x716A, 0x74A7, 0x74A9
        OpenMarketCommands.Register(table);                                 // 0x7506 .. 0x750C, 0x750E
        QuotationCommands.Register(table);                                  // 0x74D4
        MallCommands.Register(table);                                       // 0x7121
        ItemDropCommands.Register(table);                                   // 0x702A
        RepairCommands.Register(table);                                     // 0x703E, 0x703F
        GachaCommands.Register(table);                                      // 0x7118, 0x7119
        BuyBackCommands.Register(table);                                    // 0x7168
        MakeStuffCommands.Register(table);                                  // 0x7155, 0x7157
        // GM commands, relays and the shard's requests (Phase 3).
        RelayCommands.Register(table);                                      // 0x702F, 0x7031, 0x711A, 0x7518, 0x751C
        Gm.GmCommands.Register(table);                                      // 0x7010
        // Combat (Phase 4): resurrection, stat points, target, skills and masteries, berserk, skill restore, auto invest.
        DeathCommands.Register(table);                                      // 0x7053
        CombatCommands.Register(table);                                     // 0x7050, 0x7051, 0x7402, 0x70A7, 0x70C4, 0x70A1, 0x70A2
        SkillWithdrawCommands.Register(table);                              // 0x7202, 0x7203
        // Social (Phase 5): party, party matching, training camp, guild, union, messenger, whisper block.
        PartyCommands.Register(table);                                      // 0x7060 .. 0x7063, 0x7069 .. 0x706F
        GuildCommands.Register(table);                                      // 0x70F0 .. 0x70FD, 0x70FF, 0x7103 .. 0x7114, 0x7250 .. 0x7259, 0x7501
        MessengerCommands.Register(table);                                  // 0x7302 .. 0x730D
        TrainingCampCommands.Register(table);                               // 0x7470 .. 0x7478, 0x747A .. 0x747F, 0x7483
        CallUserCommands.Register(table);                                   // 0x7519, 0x751A
        // COS and jobs (Phase 6).
        CosCommands.Register(table);                                        // 0x70C5 .. 0x70C7, 0x70CB, 0x7116, 0x7117, 0x7420
        TrijobCommands.Register(table);                                     // 0x70E1 .. 0x70E6
        TimedJobCommands.Register(table);                                   // 0x715F, 0x7160, 0x725A, 0x74BF
        // World features (Phase 7): world select, flag world, battle arena, siege, association, free battle.
        ArenaCommands.Register(table);                                      // 0x74B2, 0x74D3, 0x7516
        SiegeCommands.Register(table);                                      // 0x705E (the siege NPC jobs), 0x705D
        AssociationCommands.Register(table);                                // 0x74DF, 0x74E0
        // Quests (Phase 8).
        Register(table, "quests, Phase 8", 0x70D4, 0x70D8, 0x70D9, 0x70DB, 0x70EA, 0x7515);
    }

    private static void Register(PlayerCommandTable table, string feature, params ushort[] opcodes)
    {
        PlayerCommandHandler pending = table.Pending(feature);
        foreach (ushort wOpcode in opcodes)
            table.RegisterPlayer(wOpcode, pending);
    }

    /// <summary>CGObjPC::OnClientConfigRequest (0x7158, 0x518C20): the client configuration.</summary>
    private static void OnClientConfigRequest(Game game, PlayerCharacter player, Msg msg) => player.ClientConfig.OnRequest(msg);

    /// <summary>CGObjPC::OnNoOpReq (0x700F / 0x70C0, 0x9BF500): nothing is read.</summary>
    private static void OnNoOpRequest(Game game, PlayerCharacter player, Msg msg)
    {
    }

    /// <summary>CGObjPC::OnSkippedReq / OnSkippedReq70ED (0x70B6 / 0x70ED): the packet is skipped.</summary>
    private static void OnSkippedRequest(Game game, PlayerCharacter player, Msg msg) => msg.SkipRemaining();

    /// <summary>
    /// CGObjPC::OnShardLocaleCheckReq (0x700D, 0x516960): skipped when the shard has no locale (with
    /// one the packet stays unread, as in the original).
    /// </summary>
    private static void OnShardLocaleCheckRequest(Game game, PlayerCharacter player, Msg msg)
    {
        GameServices services = game.Services;
        if (!services.HasMain || services.Main.ShardInfo.Locale == 0)
            msg.SkipRemaining();
    }
}
