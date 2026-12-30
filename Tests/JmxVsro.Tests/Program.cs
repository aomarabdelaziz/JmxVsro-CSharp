using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using JmxVsro.BSNet;
using JmxVsro.BSNet.Files;
using JmxVsro.BSNet.Security;
using JmxVsro.GlobalManager;
using JmxVsro.GlobalManager.Users;
using JmxVsro.MachineManager;
using JmxVsro.ServerFramework;
using GW = JmxVsro.GatewayServer;
using AS = JmxVsro.AgentServer;

namespace JmxVsro.Tests;

internal static class Program
{
    private static int s_failed;

    private static int Main()
    {
        Run("BlowFish round trip", BlowFishRoundTrip);
        Run("Msg read/write", MsgReadWrite);
        Run("Server.cfg parse", ServerConfigParse);
        Run("Massive message split and reassembly", MassiveRoundTrip);
        Run("Private IPv4 ranges", PrivateIPv4);
        Run("Engine loopback: key exchange, messages, file transfer", EngineLoopback);
        Run("UDP ping echo", UdpPingEcho);
        Run("Framework: architecture model and routes", FrameworkTests.Architecture);
        Run("Framework: engine helpers", FrameworkTests.EngineHelpers);
        Run("Framework: configured public address", FrameworkTests.ConfiguredPublicAddress);
        Run("Framework: module instances (copies, Server.cfg block, BindIP)", FrameworkTests.ModuleInstances);
        Run("ShardManager: massive messages through the main loop", ShardManagerLoopTests.MassivePartsSurviveTheLoop);
        Run("GlobalManager helpers", GlobalManagerHelpers);
        Run("GlobalManager: options and validation", GlobalManagerTests.OptionsAndValidation);
        Run("GlobalManager: content users", GlobalManagerTests.ContentUsers);
        Run("GlobalManager: punishments", GlobalManagerTests.Punishments);
        Run("GlobalManager: silk queries", GlobalManagerTests.SilkQueries);
        Run("GlobalManager: SMC relay contexts", GlobalManagerSmcTests.RelayContexts);
        Run("GlobalManager: IP country table", GlobalManagerSmcTests.IPCountryTable);
        Run("MachineManager: processes and options", MachineManagerTests.ProcessesAndOptions);
        Run("MachineManager: answers and operation order", MachineManagerTests.AnswersAndOperationOrder);
        Run("MachineManager: PDH counters", MachineManagerTests.PerformanceCounters);
        Run("GatewayServer helpers", GatewayServerHelpers);
        Run("GatewayServer: captcha images (ImageTrans.dll)", GatewayCaptchaImages);
        Run("AgentServer: login tokens", AgentServerTests.LoginTokens);
        Run("AgentServer: users and traffic filter", AgentServerTests.UsersAndTrafficFilter);
        Run("AgentServer: protocol rules", AgentServerTests.ProtocolRules);
        Run("DownloadServer: options", DownloadServerTests.Options);
        Run("DownloadServer: session limiter", DownloadServerTests.SessionLimiter);
        Run("DownloadServer: patch messages", DownloadServerTests.PatchRelayMessages);
        Run("SMC helpers", SmcHelpers);
        Run("SMC plugin pages", SmcPluginPages);
        Run("Certification: config and connection strings", CertificationTests.ConfigAndConnectionStrings);
        Run("Certification: records and topology", CertificationTests.RecordsAndTopology);
        Run("Certification: massive messages and security", CertificationTests.MassiveAndSecurity);
        Run("Certification: billing and silk key", CertificationTests.BillingAndSilkKey);
        Run("Certification: loopback (None and Basic, billing over HTTP)", CertificationTests.Loopback);
        Run("Certification: status poll of the GlobalManager", CertificationPollTests.StatusPoll);
        Run("ServerCommon: SQL format", ServerCommonTests.CoreSqlFormat);
        Run("ServerCommon: automatic table description", ServerCommonTests.CoreAutoDescription);
        Run("ServerCommon: declared table description and updates", ServerCommonTests.CoreDeclaredDescription);
        Run("ServerCommon: shard DB registration", ServerCommonTests.CoreShardDbRegistration);
        Run("ServerCommon: RecordsDescriptions", ServerCommonTests.RecordsDescriptions);
        Run("ServerCommon: RecordsCharSql", ServerCommonTests.RecordsCharSql);
        Run("ServerCommon: RecordsItemSql", ServerCommonTests.RecordsItemSql);
        Run("ServerCommon: RecordsOtherSql", ServerCommonTests.RecordsOtherSql);
        Run("ServerCommon: RecordsSetters", ServerCommonTests.RecordsSetters);
        Run("ServerCommon: RecordsInitData", ServerCommonTests.RecordsInitData);
        Run("ServerCommon: RecordsCopyTo", ServerCommonTests.RecordsCopyTo);
        Run("ServerCommon: RecordsItemRentAndOptions", ServerCommonTests.RecordsItemRentAndOptions);
        Run("ServerCommon: RecordsByteStream", ServerCommonTests.RecordsByteStream);
        Run("ServerCommon: ReferenceTypeIDPacking", ServerCommonTests.ReferenceTypeIDPacking);
        Run("ServerCommon: ReferenceBuildAllTablesSkipsEmpty", ServerCommonTests.ReferenceBuildAllTablesSkipsEmpty);
        Run("ServerCommon: ReferenceClimates", ServerCommonTests.ReferenceClimates);
        Run("ServerCommon: ReferencePriceSuits", ServerCommonTests.ReferencePriceSuits);
        Run("ServerCommon: ReferenceRegionsAndAssocServers", ServerCommonTests.ReferenceRegionsAndAssocServers);
        Run("ServerCommon: ReferenceGameWorlds", ServerCommonTests.ReferenceGameWorlds);
        Run("ServerCommon: ReferenceServerEvents", ServerCommonTests.ReferenceServerEvents);
        Run("ServerCommon: ReferenceRentItems", ServerCommonTests.ReferenceRentItems);
        Run("ServerCommon: ReferenceObjects", ServerCommonTests.ReferenceObjects);
        Run("ServerCommon: ReferenceMagicOpt", ServerCommonTests.ReferenceMagicOpt);
        Run("ServerCommon: ReferenceGachaFreeParam", ServerCommonTests.ReferenceGachaFreeParam);
        Run("ServerCommon: ReferenceGachaSets", ServerCommonTests.ReferenceGachaSets);
        Run("ServerCommon: ReferenceHwanAndDefaultQuest", ServerCommonTests.ReferenceHwanAndDefaultQuest);
        Run("ServerCommon: GameServerShardDbLists", ServerCommonTests.GameServerShardDbLists);
        Run("GameServer: config rates", GameServerTests.ConfigRates);
        Run("GameServer: game clock", GameServerTests.GameClock);
        Run("GameServer: endless loop checker", GameServerTests.LoopChecker);
        Run("GameServer: game server positions", GameServerTests.ServerPositions);
        Run("GameServer: frame update", GameServerTests.FrameUpdate);
        Run("GameServer: shard information", GameServerTests.ShardInfoMessage);
        Run("GameServer: world kinds", GameServerTests.WorldKinds);
        Run("GameServer: world manager", GameServerTests.WorldManager);
        Run("GameServer: simple dungeon data", GameServerTests.SimpleDungeonDataRead);
        Run("GameServer: local map", GameServerTests.LocalMap);
        Run("GameServer: object IDs", GameServerTests.ObjectIds);
        Run("GameServer: agent multicast", GameServerTests.AgentMulticastSend);
        Run("GameServer: message block links", GameServerTests.MessageBlockLinks);
        Run("GameServer: message block visibility", GameServerTests.MessageBlockVisibility);
        Run("GameServer: message block layer 0 objects", GameServerTests.MessageBlockLayer0);
        Run("GameServer: game user info", GameServerTests.GameUserInfoRead);
        Run("GameServer: command dispatch", GameServerTests.CommandDispatch);
        Run("GameServer: lobby login", GameServerTests.LobbyLogin);
        Run("GameServer: lobby stale and agent", GameServerTests.LobbyStaleAndAgent);
        Run("GameServer: lobby save", GameServerTests.LobbySave);
        Run("GameServer: main login handlers", GameServerTests.MainLoginHandlers);
        Run("GameServer: login on local map", GameServerTests.LoginOnLocalMap);
        Run("GameServer: character load", GameServerTests.CharacterLoad);
        Run("GameServer: character load failures", GameServerTests.CharacterLoadFailures);
        Run("GameServer: packed time and move info", GameServerTests.PackedTimeAndMoveInfo);
        Run("GameServer: item storage load and write", GameServerTests.ItemStorageLoadAndWrite);
        Run("GameServer: player load and character data packet", GameServerTests.PlayerLoadAndCharDataPacket);
        Run("GameServer: player load failures", GameServerTests.PlayerLoadFailures);
        Run("GameServer: player spawn data", GameServerTests.PlayerSpawnData);
        Run("GameServer: player save statements", GameServerTests.PlayerSaveStatements);
        Run("GameServer: character data save job", GameServerTests.CharDataSaveJobRuns);
        Run("GameServer: player move state", GameServerTests.PlayerMoveState);
        Run("GameServer: character log writes", GameServerTests.CharLogWrites);
        Run("GameServer: character log texts", GameServerTests.CharLogTexts);
        Run("GameServer: console commands and the object dump", GameServerTests.ConsoleCommands);
        Run("GameServer: trijob state and association icon", GameServerTests.TrijobStateAndApIcon);
        Run("GameServer: player leave and release", GameServerTests.PlayerLeaveAndRelease);
        Run("GameServer: shutdown save statements", GameServerTests.ShutdownSaveStatements);
        Run("GameServer: unhandled message routing", GameServerTests.UnhandledMsgRouting);
        Run("GameServer: message filter", GameServerTests.MessageFilterRules);
        Run("GameServer: command tables", GameServerTests.CommandTableDispatch);
        Run("GameServer: command pump", GameServerTests.PlayerCommandPump);
        Run("GameServer: command pump exception", GameServerTests.PlayerCommandPumpException);
        Run("GameServer: player movement (local data)", GameServerTests.PlayerMovement);
        Run("GameServer: player chat (local data)", GameServerTests.PlayerChat);
        Run("GameServer: player logout (local data)", GameServerTests.PlayerLogout);
        Run("GameServer: player teleport (local data)", GameServerTests.PlayerTeleport);
        Run("GameServer: player storage moves (local data)", GameServerTests.PlayerStorage);
        Run("GameServer: player equipment (local data)", GameServerTests.PlayerEquipment);
        Run("GameServer: avatar items (local data)", GameServerTests.AvatarItems);
        Run("GameServer: the item records the server makes belong to the item table", GameServerTests.ItemRecordsOwnTable);
        Run("GameServer: player quests: load and the 0x3013 part", GameServerTests.PlayerQuestLoadAndStream);
        Run("GameServer: player quests: the updates 0x30D5 and the statuses", GameServerTests.PlayerQuestUpdates);
        Run("GameServer: player quests: the requests, the event guide, the data job", GameServerTests.PlayerQuestRequests);
        Run("GameServer: player quests: the script menus", GameServerTests.PlayerQuestMenus);
        Run("GameServer: quest classes: the dispatch of the quests, events and missions", GameServerTests.QuestClassDispatch);
        Run("GameServer: quest classes: the lookups and the base slots", GameServerTests.QuestClassLookups);
        Run("GameServer: quest script: the event bodies and the event handler", GameServerTests.QuestScriptEvents);
        Run("GameServer: quest content ContentA: the QEV / QSP / tutorial / China / Westchina / Khotan / trade classes", GameServerTests.QuestContentContentA);
        Run("GameServer: quest content: the registry and the set-up of every object", GameServerTests.QuestContentRegistry);
        Run("GameServer: basic quest: the mission kinds", GameServerTests.QuestBasicMissions);
        Run("GameServer: basic quest: the content templates", GameServerTests.QuestBasicTemplates);
        Run("GameServer: equipment stats and item text", GameServerTests.ItemStats);
        Run("GameServer: storage jobs that add and delete items (local data)", GameServerTests.StorageAddDelete);
        Run("GameServer: item use requests (local data)", GameServerTests.PlayerUseItem);
        Run("GameServer: item use of the scrolls (local data)", GameServerTests.PlayerUseScrolls);
        Run("GameServer: return scroll move (local data)", GameServerTests.PlayerUseReturnMove);
        Run("GameServer: item cool times", GameServerTests.ItemCoolTimeBlock);
        Run("GameServer: player exchange (local data)", GameServerTests.PlayerExchange);
        Run("GameServer: party invitation, shard notices and gold share (local data)", GameServerTests.PlayerPartyFlow);
        Run("GameServer: messenger notices, requests, jobs and memos (local data)", GameServerTests.PlayerMessengerFlow);
        Run("GameServer: whisper block list and its database job (local data)", GameServerTests.PlayerWhisperBlock);
        Run("GameServer: training camp and party call (local data)", GameServerTests.PlayerTrainingCamp);
        Run("GameServer: timed job framework (local data)", GameServerTests.TimedJobFramework);
        Run("GameServer: COS core (local data)", GameServerTests.CosCore);
        Run("GameServer: trade, thief and hunter jobs (local data)", GameServerTests.Trijob);
        Run("GameServer: pets (gold / silk pet, pet timed jobs, pet storage)", GameServerTests.Pets);
        Run("GameServer: mercenaries and summoned COS (local data)", GameServerTests.Mercenary);
        Run("GameServer: timed job keepers (local data)", GameServerTests.TimedJobKeepers);
        Run("GameServer: instance worlds, result codes and world record statements", GameServerTests.InstanceWorlds);
        Run("GameServer: instance layer jobs 0x3C15, wickets and public instances", GameServerTests.InstanceLayerJobs);
        Run("GameServer: event handlers, trigger helpers and layer events (Phase 7)", GameServerTests.TriggerEvents);
        Run("GameServer: server event middleman 0x34F2 (Phase 7)", GameServerTests.ServerEventMiddleman);
        Run("GameServer: event daemons (Phase 7)", GameServerTests.EventDaemons);
        Run("GameServer: event daemon spawns and the pandora box", GameServerTests.EventDaemonSpawns);
        Run("GameServer: battle arena and flag world managers, worlds and shard packets", GameServerTests.ArenaFlagWorlds);
        Run("GameServer: battle arena, flag world and free battle players (local data)", GameServerTests.ArenaFlagPlayers);
        Run("GameServer: Roc top world, its layer data and event handlers (local data)", GameServerTests.RocTopWorld);
        Run("GameServer: Roc front world, the Tahomet Roc and the gate (local data)", GameServerTests.RocFrontWorld);
        Run("GameServer: schedule jobs (0x34FE begin / update / end, the schedule log rows)", GameServerTests.ScheduleJobs);
        Run("GameServer: shard manager relays and notices (0x7C00, 0x3C01, 0x3122, 0xB11B, 0x3C90, 0x38E9, 0x3CC3, 0x3C04, 0xB808, 0x780B; local data)", GameServerTests.ShardMessages);
        Run("GameServer: fortress siege (local data)", GameServerTests.Siege);
        Run("GameServer: quest manager, quest server and timers (Phase 8)", GameServerTests.QuestEngine);
        Run("GameServer: quest engine slots: random rows, quest structures, chat by proxy, character states", GameServerTests.QuestEngineSlots);
        Run("GameServer: quest and event script lists (local data)", GameServerTests.QuestScriptLists);
        Run("GameServer: guild crests, election check, guild chest (local data)", GameServerTests.SocialGuildLeftovers);
        Run("GameServer: world objects, structures, teleports and event zones (local data)", GameServerTests.WorldObjects);
        Run("GameServer: AI navigation data of the dungeons", GameServerTests.AiNavData);
        Run("GameServer: pet positioner, summon skill kinds and monster link (local data)", GameServerTests.AiPositionerSummonAndMobLink);
        Run("GameServer: silk data of the billing pages", GameServerTests.BillingSilkData);
        Run("GameServer: player transform of an 'msch' buff (local data)", GameServerTests.PlayerTransform);
        Run("GameServer: skill damage returns (local data)", GameServerTests.SkillDamageReturns);
        Run("GameServer: skill resurrection question (local data)", GameServerTests.SkillResurrection);
        Run("GameServer: items phase 3, the repair maths", GameServerTests.ItemsPhase3Repair);
        Run("GameServer: items phase 3, repair, gacha, buy back and make-stuff requests (local data)", GameServerTests.ItemsPhase3Requests);
        Run("GameServer: the token stacks of a shop purchase (local data)", GameServerTests.PlayerTokens);
        Run("GameServer: item use effects of the leftover sweep (local data)", GameServerTests.ItemUse2);
        Run("GameServer: skill withdrawals 0x7202 / 0x7203 and the relays (local data)", GameServerTests.SkillWithdrawAndRelays);
        Run("GameServer: GM command requests 0x7010 (local data)", GameServerTests.GmCommandRequests);
        Run("GameServer: stat points, berserk, skill learning, masteries and potions (local data)", GameServerTests.CombatLeftovers);
        Run("GameServer: guild shard notices, chat, invitation and vote (local data)", GameServerTests.PlayerGuildFlow);
        Run("GameServer: exchange cancel paths (local data)", GameServerTests.ExchangeCancelPaths);
        Run("GameServer: player stall (local data)", GameServerTests.PlayerStall);
        Run("GameServer: enchanting, the reinforcement 0x7150 (local data)", GameServerTests.EnchantReinforcement);
        Run("GameServer: enchanting, the magic and attribute stones 0x7151 (local data)", GameServerTests.EnchantStones);
        Run("GameServer: enchanting, the sockets 0x716A (local data)", GameServerTests.EnchantSockets);
        Run("GameServer: enchanting, the avatar bless 0x74A9 and enchantment 0x74A7 (local data)", GameServerTests.EnchantAvatarBless);
        Run("GameServer: item mall purchases (local data)", GameServerTests.MallPurchase);
        Run("GameServer: item mall stock and rent (local data)", GameServerTests.MallStockAndRent);
        Run("GameServer: item quotation (0x74D4)", GameServerTests.ItemQuotation);
        Run("GameServer: parameter keeper", GameServerTests.ParamKeeperMath);
        Run("GameServer: player parameters", GameServerTests.PlayerParams);
        Run("GameServer: parameter modifiers in key order", GameServerTests.ParamModifierOrder);
        Run("GameServer: skill parameter parse", GameServerTests.SkillParamParse);
        Run("GameServer: skill table", GameServerTests.SkillTableBuild);
        Run("GameServer: equipment parameters (local data)", GameServerTests.EquipParams);
        Run("GameServer: HP / MP changes and regeneration (local data)", GameServerTests.Vitals);
        Run("GameServer: spawn kinds and random offsets", GameServerTests.SpawnKinds);
        Run("GameServer: NPC and monster spawn (local data)", GameServerTests.NpcSpawn);
        Run("GameServer: hives, nests and the special spawn table (local data)", GameServerTests.HivesAndNests);
        Run("GameServer: formulae (levels, grades, skill sums)", GameServerTests.FormulaeStatic);
        Run("GameServer: formulae (damage, experience; local data)", GameServerTests.FormulaeCombat);
        Run("GameServer: skill target block and action IDs", GameServerTests.SkillTargetsAndIds);
        Run("GameServer: skill checks (overlaps, kinds)", GameServerTests.SkillChecks);
        Run("GameServer: skill cast requests (0x7070; local data)", GameServerTests.SkillCastRequest);
        Run("GameServer: automatic commands and the navigator (0x7074; local data)", GameServerTests.SkillAutoCommands);
        Run("GameServer: the biased rolls of the skill block", GameServerTests.SkillRolls);
        Run("GameServer: skill hits and damage (local data)", GameServerTests.SkillHitDamage);
        Run("GameServer: skill area targets and teleport moves (local data)", GameServerTests.SkillAreaTargets);
        Run("GameServer: the PK partners of an attack (local data)", GameServerTests.SkillPKPartners);
        Run("GameServer: the ammunition of a skill (local data)", GameServerTests.SkillAmmunition);
        Run("GameServer: the experience and a level up (local data)", GameServerTests.ExperienceLevelUp);
        Run("GameServer: death and the kill experience (local data)", GameServerTests.DeathAndKillExperience);
        Run("GameServer: a player kill and the resurrection (local data)", GameServerTests.PlayerKillAndResurrection);
        Run("GameServer: the countdown of the PK partners (local data)", GameServerTests.PKPartnerCountdown);
        Run("GameServer: the NPC selection and talk (local data)", GameServerTests.NpcSelectAndTalk);
        Run("GameServer: the chest of a storage NPC (local data)", GameServerTests.NpcChest);
        Run("GameServer: the status resistances and the block flags of the buffs", GameServerTests.BuffStatusResist);
        Run("GameServer: a buff of the caster from the cast to its end (local data)", GameServerTests.BuffSelfLifecycle);
        Run("GameServer: the passive skills engaged (local data)", GameServerTests.BuffPassiveEngage);
        Run("GameServer: the abnormal states, status 24 and the pending clear (local data)", GameServerTests.BuffAbnormalStates);
        Run("GameServer: AI timers, directions and squad slots", GameServerTests.AiTimersAndDirections);
        Run("GameServer: AI spawn, idle, pump and leave (local data)", GameServerTests.AiSpawnIdleAndLeave);
        Run("GameServer: an NPC's navigator commands go to its tactics (local data)", GameServerTests.AiNpcPushCommand);
        Run("GameServer: AI scan, battle, skill and squads (local data)", GameServerTests.AiScanBattleAndSkill);
        Run("GameServer: AI call for help and moves (local data)", GameServerTests.AiCallForHelpAndMove);
        Run("GameServer: the monster drop generator (the gold draws)", GameServerTests.DropsGenerator);
        Run("GameServer: the ground items, drop and pick up (local data)", GameServerTests.DropsGroundItemsAndPickUp);
        Run("GameServer: the 0xB034 answer of a server-added item 0x0E (local data)", GameServerTests.StorageAddItemAnswer);
        Run("GameServer: the quest event hooks of the player (local data)", GameServerTests.QuestEventHooks);
        Run("GameServer: the automatic pick up (local data)", GameServerTests.DropsAutoPickUp);
        Run("GameServer: the drops of a dead monster (local data)", GameServerTests.DropsMonsterDeath);
        Run("GameServer: the slot of the death drop (local data)", GameServerTests.DropsDeathPenaltySlot);
        Run("GameServer: open market put on, sold and receipt (local data)", GameServerTests.OpenMarketPutonAndReceipt);
        Run("GameServer: open market search and purchase (local data)", GameServerTests.OpenMarketSearchAndPurchase);
        Run("GameServer: open market fees and expiry (local data)", GameServerTests.OpenMarketFeesAndExpiry);
        Run("GameServer: the quotation math and the association reputations", GameServerTests.ObjectsQuotationAndReputation);
        Run("GameServer: a town NPC's quotations, the association requests and the Roc top (local data)", GameServerTests.ObjectsTownNpcAndAssociation);
        Run("GameServer: the link blocks, the link recovery and 0xB0BE", GameServerTests.SkillLinkBlocks);
        Run("GameServer: the suspect user count and packet log", GameServerTests.SuspectUserLog);
        Run("GameServer: an 'efr3' skill object and its link (local data)", GameServerTests.SkillObjectAndLink);
        Run("GameServer: the linked storage of a storage item (magic cube)", GameServerTests.ItemsLinkedStorage);
        Run("GameServer: the item option block", GameServerTests.ItemsOptionBlock);
        Run("GameServer: fortress battle records and dungeon day (local data)", GameServerTests.SiegeBattleAndDungeon);
        Run("GameServer: siege quests and the dungeon leave notice (local data)", GameServerTests.SiegeQuests);
        Run("ServerCommon: CommonStringUtil", ServerCommonTests.CommonStringUtil);
        Run("ServerCommon: CommonGMLevels", ServerCommonTests.CommonGMLevels);
        Run("ServerCommon: CommonShardInfo", ServerCommonTests.CommonShardInfo);
        Run("ServerCommon: CommonGameWorld", ServerCommonTests.CommonGameWorld);
        Run("ServerCommon: CommonParty", ServerCommonTests.CommonParty);
        Run("ServerCommon: CommonGuildMessages", ServerCommonTests.CommonGuildMessages);
        Run("ServerCommon: CommonTrainingCamp", ServerCommonTests.CommonTrainingCamp);
        Run("ShardManager: login and lobby messages", ShardManagerTests.LoginMessages);
        Run("ShardManager: character name validation", ShardManagerTests.CharNameValidation);
        Run("ShardManager: timer scheduler", ShardManagerTests.TimerScheduler);
        Run("ShardManager: game server index", ShardManagerTests.GameServerIndexMapping);
        Run("ShardManager: packed date times", ShardManagerTests.PackedDateTimes);
        Run("ShardManager: users and transactions", ShardManagerTests.UsersAndTransactions);
        Run("ShardManager: climates and game worlds", ShardManagerTests.ClimatesAndWorlds);
        Run("ShardManager: suspected users and start configuration", ShardManagerTests.SuspectedUsersAndStart);
        Run("ShardManager: guild messages", ShardManagerGuildTests.MessageBuilders);
        Run("ShardManager: guild names and SQL texts", ShardManagerGuildTests.NamesAndSqlTexts);
        Run("ShardManager: guild war records and costs", ShardManagerGuildTests.WarRecordsAndCosts);
        Run("ShardManager: guild member requests", ShardManagerGuildTests.MemberRequests);
        Run("ShardManager: guild alliance requests", ShardManagerGuildTests.AllianceRequests);
        Run("ShardManager: guild war requests", ShardManagerGuildTests.WarRequests);
        Run("ShardManager: crests, siege authority and 0x385F", ShardManagerGuildTests.CrestsAndSiegeAuthority);
        Run("ShardManager: association reputation", ShardManagerGuildTests.AssociationReputation);
        Run("ShardManager: siege admin jobs", ShardManagerGuildTests.SiegeAdminJobs);
        Run("ShardManager: GP history, clear and dispatch", ShardManagerGuildTests.GPHistoryAndLoads);
        Run("ShardManager: party, messenger and vote messages", ShardManagerSocialTests.MessageBuilders);
        Run("ShardManager: messenger SQL texts", ShardManagerSocialTests.SqlTexts);
        Run("ShardManager: parties", ShardManagerSocialTests.Parties);
        Run("ShardManager: party matching board", ShardManagerSocialTests.MatchingBoard);
        Run("ShardManager: party matching join and summon", ShardManagerSocialTests.MatchJoin);
        Run("ShardManager: messenger", ShardManagerSocialTests.Messenger);
        Run("ShardManager: guild master votes", ShardManagerSocialTests.Votes);
        Run("ShardManager: training camp messages and SQL", ShardManagerCampArenaTests.CampMessagesAndSql);
        Run("ShardManager: training camp members", ShardManagerCampArenaTests.CampMembers);
        Run("ShardManager: training camp recruit board", ShardManagerCampArenaTests.CampRecruitBoard);
        Run("ShardManager: temple open times and gate jobs", ShardManagerCampArenaTests.TempleOpenTimes);
        Run("ShardManager: arena and flag world messages", ShardManagerCampArenaTests.ArenaMessages);
        Run("ShardManager: battle arena registration", ShardManagerCampArenaTests.ArenaRegistration);
        Run("ShardManager: battle arena check and start", ShardManagerCampArenaTests.ArenaCheckAndTeams);
        Run("ShardManager: flag world participants", ShardManagerCampArenaTests.FlagWorldParticipants);
        Run("ShardManager: arena and flag world schedule jobs", ShardManagerCampArenaTests.ArenaScheduleJobs);
        Run("ShardManager: schedule rules", ShardManagerScheduleTests.ScheduleRules);
        Run("ShardManager: schedule manager queue", ShardManagerScheduleTests.ScheduleManagerQueue);
        Run("ShardManager: schedule executor", ShardManagerScheduleTests.ScheduleExecutorJobs);
        Run("ShardManager: shard schedule jobs", ShardManagerScheduleTests.ShardScheduleJobs);
        Run("ShardManager: schedule admin queries", ShardManagerScheduleTests.ScheduleQueries);
        Run("ShardManager: server events", ShardManagerScheduleTests.ServerEvents);
        Run("ShardManager: char data selector requests", ShardManagerAdminTests.CharDataSelectorRequests);
        Run("ShardManager: char data selector statements", ShardManagerAdminTests.CharDataSelectorStatements);
        Run("ShardManager: char data selector writers", ShardManagerAdminTests.CharDataSelectorWriters);
        Run("ShardManager: char data editor requests", ShardManagerAdminTests.CharDataEditorRequests);
        Run("ShardManager: char data editor statements, SMC logs and answers", ShardManagerAdminTests.CharDataEditorSqlAndReplies);
        Run("ShardManager: log selector requests", ShardManagerAdminTests.LogSelectorRequests);
        Run("ShardManager: log selector statements and rows", ShardManagerAdminTests.LogSelectorQueries);
        Run("ShardManager: statistics, trijob ranking and user data jobs", ShardManagerAdminTests.StatementJobs);
        Run("ShardManager: shard maintainer deletion and 0x380E", ShardManagerAdminTests.MaintainerDeletion);
        Run("ShardManager: one-by-one processor queue", ShardManagerAdminTests.OneByOneQueue);
        Run("ShardManager: integration rename job", ShardManagerAdminTests.IntegrationRenameJob);
        Run("NavMesh: region IDs and rotation suffixes", NavMeshTests.RegionIdsAndRotationSuffix);
        Run("NavMesh: repeated zone IDs", NavMeshTests.RepeatedZoneIds);
        Run("NavMesh: geometry conventions", NavMeshTests.GeometryConventions);
        Run("NavMesh: mesh cache", NavMeshTests.MeshCacheLru);
        Run("NavMesh: tables and dungeon info (local data)", NavMeshTests.TablesAndDungeonInfo);
        Run("NavMesh: whole world load, cells and moves (local data)", NavMeshTests.WholeWorldLoadAndQueries);
        Run("NavMesh: release", NavMeshTests.ReleaseWorld);
        Run("Lua: values, numbers and tables", LuaTests.ValuesAndTables);
        Run("Lua: DoString call syntax", LuaTests.CallSyntax);
        Run("Lua: instructions, upvalues and host functions", LuaTests.Instructions);
        Run("Lua: error messages", LuaTests.ErrorMessages);
        Run("Lua: game scripts (local data)", LuaTests.GameScripts);
        Console.WriteLine(s_failed == 0 ? "all tests passed" : $"{s_failed} test(s) failed");
        return s_failed == 0 ? 0 : 1;
    }

    private static void Run(string name, Action test)
    {
        try
        {
            test();
            Console.WriteLine($"[pass] {name}");
        }
        catch (Exception e)
        {
            ++s_failed;
            Console.WriteLine($"[FAIL] {name}: {e}");
        }
    }

    private static void Check(bool condition, string what)
    {
        if (!condition)
            throw new Exception("check failed: " + what);
    }

    // -------------------------------------------------------------------------------------------

    private static void BlowFishRoundTrip()
    {
        BlowFish bf = new();
        bf.Initialize([1, 2, 3, 4, 5, 6, 7, 8]);
        byte[] plain = Encoding.ASCII.GetBytes("The quick brown fox jumps");
        byte[] cipher = new byte[BlowFish.AlignUp8(plain.Length)];
        int nLen = bf.Encrypt(plain, cipher);
        Check(nLen == 32, "padded length 32");
        Check(!cipher.AsSpan(0, plain.Length).SequenceEqual(plain), "data changed");
        bf.Decrypt(cipher);
        Check(cipher.AsSpan(0, plain.Length).SequenceEqual(plain), "decrypted data");
    }

    private static void MsgReadWrite()
    {
        Msg msg = new(0x6004);
        msg.WriteUInt32(0x11223344);
        msg.WriteUInt16(0xABCD);
        msg.WriteString("DownloadServer");
        msg.WriteByte(7);
        Check(msg.Opcode == 0x6004, "opcode");
        Check(msg.PayloadSize == 4 + 2 + 2 + 14 + 1, "payload size");
        Check(msg.ReadUInt32() == 0x11223344, "u32");
        Check(msg.ReadUInt16() == 0xABCD, "u16");
        Check(msg.ReadString() == "DownloadServer", "string");
        Check(msg.ReadByte() == 7, "byte");
        Check(msg.UnreadSize == 0, "fully read");
        bool bThrown = false;
        try
        {
            msg.ReadByte();
        }
        catch (MsgReadException)
        {
            bThrown = true;
        }
        Check(bThrown, "read past the end throws");
    }

    private static void ServerConfigParse()
    {
        const string cfg = """
            // comment
            Common
            {
                PublicIP "203.0.113.10"
            }
            GatewayServer
            {
                Certification "10.0.0.9",1111
            }
            DownloadServer
            {
                Certification "127.0.0.1",32000 /* block comment */
                ReportConnectionLog 1
                USER_LIMIT "250"
                MaxSendQueDepth 64
            }
            """;
        Check(ServerConfig.Parse(Encoding.ASCII.GetBytes(cfg), "DownloadServer"), "parse");
        Check(ServerGlobals.CertificationIP == "127.0.0.1", "certification ip");
        Check(ServerGlobals.CertificationPort == 32000, "certification port");
        Check(ServerGlobals.ReportConnectionLog, "ReportConnectionLog");
        Check(ServerGlobals.MaxSendQueDepth == 64, "MaxSendQueDepth");
        Check(ServerGlobals.FindExtraValue("USER_LIMIT") == "250", "USER_LIMIT");
        Check(ServerGlobals.FindExtraValue("PublicIP") == "203.0.113.10", "PublicIP");
        ServerGlobals.ReportConnectionLog = false;
        ServerGlobals.MaxSendQueDepth = -1;
        ServerGlobals.Extra.Clear();
    }

    private static void MassiveRoundTrip()
    {
        MassiveMsg out_ = new(MassiveMode.Write) { Opcode = 0x6305 };
        byte[] data = new byte[10000];
        new Random(5).NextBytes(data);
        out_.WriteUInt16(1234);
        out_.Write(data);
        // The parts as SendTo would send them, received in order.
        List<Msg> parts = out_.Parts.ToList();
        Check(parts.Count >= 3, "split into parts");

        MassiveMsg in_ = new(MassiveMode.Read);
        in_.SetRecvHeader(0x6305, (ushort)parts.Count);
        bool bDone = false;
        foreach (Msg part in parts)
        {
            Msg received = new(MassiveMsg.Opcode600D);
            received.WriteBytes(part.PayloadSpan);
            received.ReadByte();    // the part byte, as OnMsg_600D reads it
            bDone = in_.AddRecvPart(received);
        }
        Check(bDone, "complete after the last part");
        Check(in_.ReadUInt16() == 1234, "first field");
        Check(in_.ReadBytes(data.Length).AsSpan().SequenceEqual(data), "data");
        Check(in_.UnreadSize == 0, "fully read");
    }

    private static void PrivateIPv4()
    {
        static uint Ip(string s) => BitConverter.ToUInt32(IPAddress.Parse(s).GetAddressBytes());
        Check(PublicAddress.IsPrivateIPv4(Ip("10.1.2.3")), "10/8");
        Check(PublicAddress.IsPrivateIPv4(Ip("172.16.0.1")), "172.16/12 low");
        Check(PublicAddress.IsPrivateIPv4(Ip("172.31.255.1")), "172.16/12 high");
        Check(!PublicAddress.IsPrivateIPv4(Ip("172.32.0.1")), "172.32 public");
        Check(PublicAddress.IsPrivateIPv4(Ip("192.168.1.1")), "192.168/16");
        Check(!PublicAddress.IsPrivateIPv4(Ip("203.0.113.10")), "public");
        Check(PublicAddress.IsSharedIPv4(Ip("100.122.221.6")) && PublicAddress.IsSharedIPv4(Ip("100.64.0.1")) && PublicAddress.IsSharedIPv4(Ip("100.127.255.255")), "100.64/10 shared");
        Check(!PublicAddress.IsSharedIPv4(Ip("100.128.0.1")) && !PublicAddress.IsSharedIPv4(Ip("100.63.0.1")), "outside 100.64/10");
    }

    private static void UdpPingEcho()
    {
        ushort wPort;
        using (UdpClient probe = new(new IPEndPoint(IPAddress.Loopback, 0)))
            wPort = (ushort)((IPEndPoint)probe.Client.LocalEndPoint!).Port;
        using UdpPingServer server = new();
        Check(server.Open("127.0.0.1", wPort), "open");
        Check(server.Resume(), "resume");
        using UdpClient client = new();
        client.Client.ReceiveTimeout = 5000;
        byte[] req = new byte[UdpPingServer.PacketSize];
        req[0] = (byte)'R';
        req[1] = (byte)'E';
        req[2] = (byte)'Q';
        BitConverter.TryWriteBytes(req.AsSpan(8), 0x1122334455667788L);
        client.Send(req, new IPEndPoint(IPAddress.Loopback, wPort));
        IPEndPoint? from = null;
        byte[] ack = client.Receive(ref from);
        Check(ack.Length == UdpPingServer.PacketSize, "ack size");
        Check(ack[0] == 'A' && ack[1] == 'C' && ack[2] == 'K', "ack tag");
        Check(BitConverter.ToInt64(ack, 8) == 0x1122334455667788L, "timestamp echoed");

        // An oversized datagram and a non-ping are ignored (the service keeps answering); a short
        // request gets zeros for the timestamp bytes it did not have.
        IPEndPoint serverEndPoint = new(IPAddress.Loopback, wPort);
        client.Send(new byte[5000], serverEndPoint);
        client.Send("XYZ"u8.ToArray(), serverEndPoint);
        client.Send([(byte)'R', (byte)'E', (byte)'Q', 0, 0, 0, 0, 0, 0xAA, 0xBB], serverEndPoint);
        byte[] shortAck = client.Receive(ref from);
        Check(shortAck.Length == UdpPingServer.PacketSize && shortAck[8] == 0xAA && shortAck[9] == 0xBB
              && shortAck.AsSpan(10).IndexOfAnyExcept((byte)0) < 0, "short request: missing timestamp bytes are zero");
        Check(server.Answered == 2 && server.LastClient is IPEndPoint { Port: > 0 } && server.LastPing is not null, "counters");
        server.Stop();
        Check(!server.IsRunning, "stopped");
    }

    // -------------------------------------------------------------------------------------------
    // Engine loopback: the engine listens and connects to itself with security mode 3 (Blowfish,
    // count/CRC and key exchange, as DownloadServer), sends messages both ways and a file.

    private sealed class Collector : ServiceObject
    {
        public readonly BlockingCollection<Msg> Messages = [];

        public override void Run(ProcessTask task, int nIndex)
        {
            while (!task.IsStopping && task.Queue.Pop(out Msg? msg))
            {
                if (msg != null)
                    Messages.Add(msg);
            }
        }
    }

    private static Msg Wait(Collector c, Func<Msg, bool> match, string what)
    {
        DateTime end = DateTime.UtcNow.AddSeconds(10);
        List<Msg> skipped = [];
        try
        {
            while (DateTime.UtcNow < end)
            {
                if (c.Messages.TryTake(out Msg? msg, 200))
                {
                    if (match(msg))
                        return msg;
                    skipped.Add(msg);
                }
            }
        }
        finally
        {
            foreach (Msg msg in skipped)
                c.Messages.Add(msg);
        }
        throw new Exception("timed out waiting for " + what);
    }

    // A DWORD of the payload without moving the read position.
    private static uint Peek(Msg m, int nOffset) =>
        System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(m.PayloadSpan[nOffset..]);

    private static bool IsEvent(Msg m, ushort wEvent, uint dwSession)
    {
        if (m.Opcode != wEvent)
            return false;
        int nPos = m.ReadPos;
        uint dwId = m.ReadUInt32();
        m.ReadPos = nPos;
        return dwId == dwSession;
    }

    private static void EngineLoopback()
    {
        const uint TaskId = 0x01000000;
        ushort wPort;
        using (TcpListener probe = new(IPAddress.Loopback, 0))
        {
            probe.Start();
            wPort = (ushort)((IPEndPoint)probe.LocalEndpoint).Port;
        }

        string dir = Path.Combine(Path.GetTempPath(), "jmxvsro-selftest-" + Environment.ProcessId);
        Directory.CreateDirectory(dir);
        NetEngine engine = new();
        try
        {
            NetEngineConfig config = new()
            {
                Flags = NetEngineFlags.Server,
                AcceptCount = 4,
                SecurityMode = (SecurityMode)3,
                FileCacheLimit = 64 << 20,
            };
            config.Sockets[0].SessionTaskId = TaskId;
            config.Sockets[1].SessionTaskId = TaskId;
            Check(engine.Initialize(config), "engine initialize");
            Collector collector = new();
            Check(engine.RegisterProactor(TaskId, collector, null), "register task");
            Check(engine.StartProactorWorkers(TaskId, 1), "start task");
            Check(engine.StartProactorWorkers(NetEngineTask.Listen, 1), "start listen");
            Check(engine.StartProactorWorkers(NetEngineTask.IO, 1), "start io");
            Check(engine.Listen("127.0.0.1", wPort), "listen");

            uint dwClient = engine.Connect("127.0.0.1", wPort, null, TaskId, 0);
            Check(dwClient != 0, "connect");

            // The accepted session starts the handshake, as ServerProcessMain.OnSessionCreated.
            Msg accepted = Wait(collector, m => m.Opcode == SessionEvent.Connected && Peek(m, 0) != dwClient
                                                && Peek(m, 4) == 0, "accepted session");
            uint dwServer = accepted.ReadUInt32();
            HandshakeParam param = new() { Options = (SecurityOptions)6, CountSeed = 77, CrcSeed = 99 };
            for (int i = 0; i < 8; ++i)
                param.BlowFishKey[i] = (byte)(i * 31 + 1);
            Check(engine.StartHandshake(dwServer, param), "start handshake");

            Wait(collector, m => IsEvent(m, SessionEvent.Handshaked, dwServer), "server handshaked");
            Wait(collector, m => IsEvent(m, SessionEvent.Handshaked, dwClient), "client handshaked");

            // client → server, encrypted
            Msg hello = new(0x2001, true);
            hello.WriteString("DownloadServer");
            hello.WriteByte(1);
            Check(!SockError.IsError(engine.SendMsg(dwClient, hello)), "send to server");
            Msg got = Wait(collector, m => m.Opcode == 0x2001 && m.SessionId == dwServer, "0x2001 at the server");
            Check(got.ReadString() == "DownloadServer" && got.ReadByte() == 1, "0x2001 payload");

            // server → client, plain and larger than one Blowfish block
            Msg big = new(0xA004);
            for (int i = 0; i < 1000; ++i)
                big.WriteUInt32((uint)i * 2654435761u);
            Check(!SockError.IsError(engine.SendMsg(dwServer, big)), "send to client");
            Msg gotBig = Wait(collector, m => m.Opcode == 0xA004 && m.SessionId == dwClient, "0xA004 at the client");
            for (int i = 0; i < 1000; ++i)
                Check(gotBig.ReadUInt32() == (uint)i * 2654435761u, "0xA004 payload");

            // file server → client
            byte[] content = new byte[100_000];
            new Random(9).NextBytes(content);
            string src = Path.Combine(dir, "src.bin");
            string dst = Path.Combine(dir, "sub", "dst.bin");
            File.WriteAllBytes(src, content);
            Check(engine.BeginSessionFileTransfer(dwClient, dst, (uint)content.Length, 0, FileKind.Legacy), "begin receive");
            Check(engine.SendFile(dwServer, src, 0, FileKind.Legacy), "send file");
            Msg done = Wait(collector, m => IsEvent(m, SessionEvent.FileDone, dwClient), "file done at the client");
            done.ReadUInt32();
            engine.CloseSessionTransferFile(dwClient, done.ReadUInt32());
            engine.CloseAllFiles();
            Check(File.ReadAllBytes(dst).AsSpan().SequenceEqual(content), "received file content");

            // a large memory-mapped file both ways (the DownloadServer's kind): ~2000 blocks over
            // loopback, where sends complete at once (the recursive send pump overflowed here)
            byte[] large = new byte[8 << 20];
            new Random(11).NextBytes(large);
            string srcLarge = Path.Combine(dir, "large.bin");
            string dstLarge = Path.Combine(dir, "sub", "large-dst.bin");
            File.WriteAllBytes(srcLarge, large);
            Check(engine.BeginSessionFileTransfer(dwClient, dstLarge, (uint)large.Length, 0, FileKind.Mapped), "begin mapped receive");
            Check(engine.SendFile(dwServer, srcLarge, 0, FileKind.Mapped), "send mapped file");
            Msg doneLarge = Wait(collector, m => IsEvent(m, SessionEvent.FileDone, dwClient), "mapped file done at the client");
            doneLarge.ReadUInt32();
            engine.CloseSessionTransferFile(dwClient, doneLarge.ReadUInt32());
            engine.CloseAllFiles();
            Check(File.ReadAllBytes(dstLarge).AsSpan().SequenceEqual(large), "received mapped file content");

            // close: both sides get CLOSED
            engine.DisconnectSession(dwClient, CloseReason.IntentionalKill);
            Wait(collector, m => IsEvent(m, SessionEvent.Closed, dwClient), "client closed");
            Wait(collector, m => IsEvent(m, SessionEvent.Closed, dwServer), "server closed");
        }
        finally
        {
            engine.Shutdown();
            try
            {
                Directory.Delete(dir, true);
            }
            catch (IOException)
            {
            }
        }
    }

    // -------------------------------------------------------------------------------------------

    // Wildcard match of the online user query, SQL quoting, the SMC date format, the SMC account
    // record and the stored silk history text.
    private static void GlobalManagerHelpers()
    {
        Check(ContentUserRegistry.WildcardMatch("ab*", "abcdef"), "ab* matches abcdef");
        Check(ContentUserRegistry.WildcardMatch("a?c", "abc"), "a?c matches abc");
        Check(ContentUserRegistry.WildcardMatch("*", ""), "* matches empty");
        Check(!ContentUserRegistry.WildcardMatch("abc", "abd"), "abc does not match abd");
        Check(ContentUserRegistry.WildcardMatch("*x*z", "axyyz"), "*x*z matches axyyz");
        Check(!ContentUserRegistry.WildcardMatch("ab", "abc"), "ab does not match abc");

        Check(GmUtil.Sql("O'Brien") == "O''Brien", "quotes doubled");

        byte[] ts = new byte[16];
        BitConverter.TryWriteBytes(ts.AsSpan(0), (short)2026);
        BitConverter.TryWriteBytes(ts.AsSpan(2), (ushort)3);
        BitConverter.TryWriteBytes(ts.AsSpan(4), (ushort)7);
        BitConverter.TryWriteBytes(ts.AsSpan(6), (ushort)9);
        BitConverter.TryWriteBytes(ts.AsSpan(8), (ushort)5);
        BitConverter.TryWriteBytes(ts.AsSpan(10), (ushort)1);
        Check(JmxVsro.GlobalManager.Jobs.Smc.SmcReply.FormatDateTime(JmxVsro.GlobalManager.Jobs.Smc.SmcReply.ReadTimestamp(ts)) == "2026-03-07 09:05:01", "SMC date format");

        Msg msg = new(0x7401);
        byte[] raw = new byte[JmxVsro.GlobalManager.Smc.SmcAccountRecord.Size];
        BitConverter.TryWriteBytes(raw.AsSpan(0), 42u);
        Encoding.ASCII.GetBytes("admin").CopyTo(raw, 4);
        Encoding.ASCII.GetBytes("12345678901234567890123456789012").CopyTo(raw, 0x84);  // not terminated
        Encoding.ASCII.GetBytes("Name").CopyTo(raw, 0xA4);
        raw[0x1F4] = 7;
        msg.WriteBytes(raw);
        var rec = JmxVsro.GlobalManager.Smc.SmcAccountRecord.Read(msg);
        Check(rec.Id == 42 && rec.Account == "admin" && rec.Name == "Name" && rec.Flag1 == 7, "user record fields");
        Check(rec.Password.Length == 32, "unterminated password keeps 32 characters");

        byte[] encoded = Encoding.ASCII.GetBytes("select 1").Select(b => (byte)(b ^ 0x90)).ToArray();
        Check(JmxVsro.GlobalManager.Slave.SilkQueries.Decode(encoded) == "select 1", "silk history text decoded");
    }

    // The captcha process with the 64-bit ImageTrans.dll next to the exe: {WORD packed, WORD raw,
    // WORD width, WORD height, zlib stream} of a 1 bit image.
    private static void GatewayCaptchaImages()
    {
        GW.IBUVProcess process = new();
        try
        {
            Check(process.Initialize("ABCDEFGHJK123456789", new ProcessTask(1, process), 20, 0.05f, 6), "ImageTrans.dll loaded, reserve made");
            Check(process.QueuedImages == 20, "20 images");
            var images = (Queue<GW.IBUVData>)typeof(GW.IBUVProcess)
                .GetField("_images", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(process)!;
            foreach (GW.IBUVData data in images)
            {
                ushort Field(int at) => BitConverter.ToUInt16(data.Image, at);
                Check(data.Code.Length == 6 && Field(0) == data.ImageSize - 8 && Field(4) == 200 && Field(6) == 64, "image header");
                using System.IO.Compression.ZLibStream zlib = new(new MemoryStream(data.Image, 8, data.ImageSize - 8), System.IO.Compression.CompressionMode.Decompress);
                using MemoryStream raw = new();
                zlib.CopyTo(raw);
                Check(raw.Length == 200 * 64 / 8 && raw.ToArray().Sum(b => System.Numerics.BitOperations.PopCount(b)) > 100, "a drawn 200 x 64 image");
            }
        }
        finally
        {
            process.Close();
        }
    }

    // The GatewayServer data helpers, login records, captcha bookkeeping, certification parsing
    // and the login failure answers (no database, no ImageTrans.dll).
    private static void GatewayServerHelpers()
    {
        // Addresses (network order) and texts.
        Check(GW.GatewayData.InetAddr("192.168.1.121") == 0x7901A8C0, "inet_addr");
        Check(GW.GatewayData.InetAddr("not an ip") == 0xFFFFFFFF, "inet_addr of a bad address");
        Check(GW.GatewayData.IPv4ToString(0x7901A8C0) == "192.168.1.121", "IPv4ToString");
        Check(GW.GatewayData.ReplaceQuotesWithSpace("a'b\"c") == "a b c", "quotes replaced");
        Check(GW.GatewayData.EscapeSqlQuotes("o'neil") == "o''neil", "SQL quotes doubled");
        Check(GW.Protocol.GatewayReplies.UsePrivateAddress(GW.GatewayData.InetAddr("192.168.0.7")), "192.168.0.x uses the private address");
        Check(!GW.Protocol.GatewayReplies.UsePrivateAddress(GW.GatewayData.InetAddr("192.168.1.7")), "192.168.1.x uses the public address");
        Check(Math.Abs(GW.GatewayServerApp.Atof("0.05") - 0.05) < 1e-9 && GW.GatewayServerApp.Atof("x") == 0 &&
              GW.GatewayServerApp.Atof(" 1.5abc") == 1.5, "atof");

        // Privileged address ranges, including one that ends at 255.255.255.255.
        GW.PrivilegedIPManager ips = new();
        ips.AddRange(GW.GatewayData.InetAddr("10.0.0.254"), GW.GatewayData.InetAddr("10.0.1.1"));
        Check(ips.Count == 4 && ips.Contains(GW.GatewayData.InetAddr("10.0.0.255")) &&
              ips.Contains(GW.GatewayData.InetAddr("10.0.1.0")) && !ips.Contains(GW.GatewayData.InetAddr("10.0.1.2")),
              "privileged range");
        GW.PrivilegedIPManager top = new();
        top.AddRange(GW.GatewayData.InetAddr("255.255.255.254"), GW.GatewayData.InetAddr("255.255.255.255"));
        Check(top.Count == 2, "range up to 255.255.255.255 ends");

        // Login records and their context handles.
        GW.CertifyParam a = GW.CertifyParam.Alloc();
        GW.CertifyParam b = GW.CertifyParam.Alloc();
        Check(a.Handle != 0 && a.Handle != b.Handle, "distinct handles");
        Check(GW.CertifyParam.Find(a.Handle) == a, "handle finds its record");
        uint dwOld = a.Handle;
        a.Release();
        Check(GW.CertifyParam.Find(dwOld) == null && a.Handle == 0, "released record is not found");
        Check(GW.CertifyParam.Find(0) == null, "handle 0");
        b.Release();

        // Captcha failures per address.
        GW.IBUVIPBlockMgr block = new();
        long qwNow = 1000;
        block.Clock = () => qwNow;
        uint dwIP = GW.GatewayData.InetAddr("1.2.3.4");
        block.AddFailure(dwIP);
        Check(!block.IsBlocked(dwIP), "no tolerance: nothing counted");
        block.FailureIPTolerance = 2;
        block.AddFailure(dwIP);
        block.AddFailure(dwIP);
        Check(!block.IsBlocked(dwIP), "at the tolerance");
        block.AddFailure(dwIP);
        Check(block.IsBlocked(dwIP), "above the tolerance");
        block.FailureExpirySeconds = 60;
        qwNow += 60;
        Check(!block.IsBlocked(dwIP), "expired failures");
        block.AddFailure(dwIP);
        block.ClearFailures(dwIP);
        Check(!block.IsBlocked(dwIP), "failures cleared");

        GW.IBUVTemporalCertParamMgr pending = new();
        GW.CertifyParam p = GW.CertifyParam.Alloc();
        Check(pending.Register(7, p) && !pending.Register(7, p) && pending.FindBySession(7) == p, "pending captcha by session");
        pending.Remove(7);
        Check(pending.FindBySession(7) == null, "pending captcha removed");
        p.Release();

        // Image preparation and the internal image message.
        Check(GW.IBUVProcess.PrepareCount(0.05f, 20000, 0) == 1000 && GW.IBUVProcess.PrepareCount(0.05f, 20000, 19999) == 1,
              "images prepared per tick");
        GW.IBUVData data = new();
        data.ResetAndGenerateCode("AB", 6);
        Check(data.Code.Length == 6 && data.Code.All(c => c is 'A' or 'B') && data.Answer == data.Code, "captcha code");
        data.ImageSize = 3;
        data.Image[0] = 9;
        Msg imageMsg = new(GW.IBUVMsg.ImageAck);
        data.WriteToMsg(imageMsg);
        Check(imageMsg.ReadByte() == 0 && GW.IBUVMsg.ReadWideString(imageMsg) == data.Code && imageMsg.ReadUInt16() == 3 &&
              imageMsg.ReadByte() == 9, "image message");
        System.Text.Encoding cp1258 = new GW.IBUVProcess().CodePageEncoding;
        Check(GW.IBUVProcess.ConvertCharSet("ABC123", cp1258) == "ABC123", "character set in code page 1258");
        Check(GW.Protocol.GatewayReplies.DecodeCaptchaAnswer(Encoding.ASCII.GetBytes("Ab3\0xx"), cp1258) == "Ab3", "captcha answer decoded");

        // Certification helpers.
        Check(GW.CertifyDB.Md5Hex("abc") == "900150983cd24fb0d6963f7d28e17f72", "password MD5");
        Check(GW.CertifyDB.FindHandler(0) == null && GW.CertifyDB.FindHandler(27) == null && GW.CertifyDB.FindHandler(37) == null &&
              GW.CertifyDB.FindHandler(22) != null, "handler table");
        Check(GW.CertifyDB.CertifyUserSql("a'b", "00") == "exec _CertifyUser 'a''b','00',''", "_CertifyUser without a key");
        Check(GW.CertifyDB.SplitAtDelimiter("x\x05y\x05z", out string head, out string tail) && head == "x" && tail == "y\x05z" &&
              !GW.CertifyDB.SplitAtDelimiter("xyz", out _, out _), "split at 0x05");
        GW.CertifyFreeParam free = new();
        Check(GW.CertifyDB.ParseAgeCheck("u", "name\u0005f\u000517\u000542M\u0005rest", free) == GW.CertifyResult.Ok &&
              free.Name == "name" && free.Age == 17 && free.N20 == 42 && free.N24 == 'M', "age check answer");
        Check(GW.CertifyDB.ParseAgeCheck("u", "error: x", free) == GW.CertifyResult.Error, "age check error");

        // Login failure answers.
        GW.CertifyParam blocked = GW.CertifyParam.Alloc();
        blocked.BlockReason = "spam";
        blocked.BlockEnd[0] = 0x11;
        Msg fail = GW.UserCertifierJob.BuildLoginFailure(blocked, GW.CertifyResult.Blocked);
        Check(fail.ReadByte() == 2 && fail.ReadByte() == 2 && fail.ReadByte() == 1 && fail.ReadString() == "spam" &&
              fail.ReadByte() == 0x11 && fail.UnreadSize == 15, "blocked answer");
        fail = GW.UserCertifierJob.BuildLoginFailure(blocked, GW.CertifyResult.Error);
        Check(fail.ReadByte() == 2 && fail.ReadByte() == 6 && fail.UnreadSize == 0, "unstable server answer");
        blocked.Release();
        Msg find = GW.Protocol.GatewayReplies.FindUserFailure(4);
        Check(find.IsEncrypted && find.ReadByte() == 2 && find.ReadByte() == 2 && find.ReadByte() == 4, "find user error 4");
        Check(GW.ShardConditionManager.WritesFarmId(21) && !GW.ShardConditionManager.WritesFarmId(1), "farm ID in the shard list");
    }


    // -------------------------------------------------------------------------------------------
    // SMC (the service manager console)

    // The parts of a written massive message as the console receives them.
    private static MassiveMsg Received(MassiveMsg written)
    {
        List<Msg> parts = written.Parts.ToList();
        MassiveMsg read = new(MassiveMode.Read);
        read.SetRecvHeader(written.Opcode, (ushort)parts.Count);
        foreach (Msg part in parts)
        {
            Msg received = new(MassiveMsg.Opcode600D);
            received.WriteBytes(part.PayloadSpan);
            received.ReadByte();
            read.AddRecvPart(received);
        }
        return read;
    }

    private static void SmcHelpers()
    {
        // ServiceManager.cfg
        SMC.Core.SmcSetting setting = new();
        Check(setting.Parse(Encoding.ASCII.GetBytes(
                  "SMC\r\n{\r\n\tDivisionManager \"192.168.1.121\",15880\r\n\tApplyAutoStartService 1\r\n}\r\n" +
                  "ModulePatch\r\n{\r\n\tSrcPath \".\\Patch_Internal\"\r\n}\r\n")), "cfg parse");
        Check(setting.DivisionManagerIP == "192.168.1.121" && setting.DivisionManagerPort == 15880, "division manager");
        Check(setting.ApplyAutoStartService, "auto start");
        Check(setting.GetValue("ModulePatch", "SrcPath") == ".\\Patch_Internal", "other block");

        // a patch file in the log
        Check(SMC.Plugins.ModulePatch.LogName("sro_client.exe") == "sro_client^0.^2exe" && SMC.Plugins.ModulePatch.LogName("a.b.txt") == "a.b^0.^2txt"
              && SMC.Plugins.ModulePatch.LogName("README") == "README^0.^2", "patch file names in the log");

        // colour codes
        Check(SMC.UI.ColorText.Strip("^3Shard[^0x^3]^z") == "Shard[x]^z", "strip colour codes");
        List<(int Color, string Text)> runs = SMC.UI.ColorText.Split("a^4b");
        Check(runs.Count == 2 && runs[0] == (0, "a") && runs[1] == (4, "b"), "colour runs");

        // SQL timestamps
        SMC.Core.SqlTimestamp time = SMC.Core.SqlTimestamp.FromDateTime(new DateTime(2026, 3, 4, 5, 6, 7));
        Check(SMC.Core.SqlTimestamp.Read(time.ToBytes()) == time, "timestamp round trip");
        Check(time.ToString() == "2026-03-04 05:06:07", "timestamp text");

        // CAS helpers
        Check(SMC.Plugins.CasUtil.FormatMinutes(59) == "59" && SMC.Plugins.CasUtil.FormatMinutes(60) == "^160^0" &&
              SMC.Plugins.CasUtil.FormatMinutes(120) == "^2120^0", "delay colours");
        Check(SMC.Plugins.CasUtil.FormatDelay(time, SMC.Core.SqlTimestamp.FromDateTime(new DateTime(2026, 3, 4, 4, 0, 0))) == "0",
              "negative delay");
        Check(!SMC.Plugins.CasUtil.StringToNumber("12a", out _), "not numeric");
        Check(SMC.Plugins.CasUtil.StringToNumber("0", out uint dwZero) && dwZero == 0, "zero");
        Check(SMC.Plugins.CasUtil.StringToNumber("42", out uint dw42) && dw42 == 42, "number");
        Check(!SMC.Plugins.CasUtil.StringToNumber("00", out _), "00 is not a number (atol 0)");
        Check(SMC.Plugins.CasUtil.Fit("abcdef", 4) == "abc" && SMC.Plugins.CasUtil.Fit("ab", 4) == "ab", "field cut");
        Check(SMC.Plugins.CasUtil.CategoryName(5) == "Bot/Hack Program" && SMC.Plugins.CasUtil.CategoryName(9) == "Unknown",
              "category names");

        // a CAS item of a massive message
        MassiveMsg item = new(MassiveMode.Write) { Opcode = 0xB413 };
        item.WriteUInt32(77).WriteByte(4).Write(time.ToBytes());
        item.WriteUInt16(3).WriteUInt32(0).WriteString("Reporter").WriteString("Target").WriteString("acc")
            .WriteString(new string('s', 600)).WriteByte(1);
        item.Write(time.ToBytes());
        item.WriteString("gm").WriteString("memo").WriteString("answer").WriteByte(0).WriteString("chat");
        SMC.Plugins.CasItem cas = SMC.Plugins.CasItem.Read(Received(item));
        Check(cas.Serial == 77 && cas.Category == 4 && cas.ShardId == 3 && cas.Reporter == "Reporter" &&
              cas.Target == "Target" && cas.GM == "gm" && cas.ChatLog == "chat" && cas.Status == 1, "CAS item fields");
        Check(cas.Statement.Length == SMC.Plugins.CasItem.StatementLen - 1, "statement cut to its field");

        // the architecture of 0xB002 and the states of 0x2005
        SMC.Core.SmcArchitecture arch = new(setting);
        arch.SetCurrentDivision(1);
        CertModule module = new();
        module.Raw[0] = 1;
        Encoding.ASCII.GetBytes("GatewayServer").CopyTo(module.Raw, 1);
        CertDivision division = new();
        division.Raw[0] = 1;
        CertFarm farm = new();
        farm.Raw[0] = 1;
        farm.Raw[1] = 1;
        ServerBody body = new();
        body.Raw[0] = 7;
        body.Raw[2] = 1;
        body.Raw[10] = 1;
        MassiveMsg b002 = new(MassiveMode.Write) { Opcode = 0xB002 };
        foreach (PackedRecord[] list in new PackedRecord[][] { [module], [], [division], [farm], [], [], [], [body], [] })
        {
            foreach (PackedRecord record in list)
                b002.WriteByte(1).Write(record.Raw);
            b002.WriteByte(0);
        }
        Check(arch.Build(Received(b002)), "architecture build");
        Check(arch.FindServerBody(7)?.Module?.Name == "GatewayServer" && arch.CurrentDivision != null, "body links");
        Check(arch.GetDivisionStatus(1)?.AllRunning == false, "division not running");
        MassiveMsg status = new(MassiveMode.Write) { Opcode = 0x2005 };
        status.WriteByte(1).WriteByte(0).WriteByte(1).WriteUInt16(7).WriteUInt32(5).WriteByte(2);
        arch.OnServerStatus(Received(status));
        Check(arch.FindServerBody(7)?.State == 5 && arch.GetDivisionStatus(1)?.AllRunning == true, "body state");
    }

    // An architecture with a division body, a shard with a game server and a machine with its
    // MachineManager.
    private static SMC.Core.SmcArchitecture SmcTestArchitecture(SMC.Core.SmcSetting setting)
    {
        static T Rec<T>(params (int Offset, byte[] Bytes)[] fields) where T : PackedRecord, new()
        {
            T record = new();
            foreach ((int nOffset, byte[] bytes) in fields)
                bytes.CopyTo(record.Raw, nOffset);
            return record;
        }
        static byte[] B(params byte[] b) => b;
        static byte[] W(ushort w) => BitConverter.GetBytes(w);
        static byte[] S(string s) => Encoding.ASCII.GetBytes(s);

        PackedRecord[] modules =
            [Rec<CertModule>((0, B(1)), (1, S("GatewayServer"))), Rec<CertModule>((0, B(2)), (1, S("SR_GameServer"))),
             Rec<CertModule>((0, B(3)), (1, S("MachineManager")))];
        PackedRecord[] divisions = [Rec<CertDivision>((0, B(1)), (1, S("Div")))];
        PackedRecord[] farms = [Rec<CertFarm>((0, B(1)), (1, B(1)), (2, S("Farm")))];
        PackedRecord[] shards = [Rec<CertShard>((0, W(64)), (2, B(1)), (4, S("Shard1")), (548, W(1000)), (550, W(8)))];
        PackedRecord[] machines = [Rec<CertMachine>((0, B(1)), (4, B(1)), (5, S("M1")), (69, W(9)))];
        PackedRecord[] bodies =
            [Rec<ServerBody>((0, W(7)), (2, B(1)), (3, B(1)), (6, B(1)), (10, B(1))),
             Rec<ServerBody>((0, W(8)), (2, B(1)), (3, B(1)), (4, W(64)), (6, B(1)), (10, B(2)), (16, B(5))),
             Rec<ServerBody>((0, W(9)), (2, B(1)), (6, B(1)), (10, B(3)), (16, B(5)))];
        MassiveMsg b002 = new(MassiveMode.Write) { Opcode = 0xB002 };
        foreach (PackedRecord[] list in new PackedRecord[][] { modules, [], divisions, farms, [], shards, machines, bodies, [] })
        {
            foreach (PackedRecord record in list)
                b002.WriteByte(1).Write(record.Raw);
            b002.WriteByte(0);
        }
        SMC.Core.SmcArchitecture arch = new(setting);
        arch.SetCurrentDivision(1);
        Check(arch.Build(Received(b002)), "test architecture");
        return arch;
    }

    // Every built-in plugin page is created, laid out and painted (on an STA thread, without a
    // connection), then disposed.
    private static void SmcPluginPages()
    {
        SMC.Plugins.PluginRegistry.RegisterAll();
        string dir = Path.Combine(Path.GetTempPath(), $"smc_smoke_{Environment.ProcessId}");
        Directory.CreateDirectory(dir);
        // The plugins read SR_GameRefData of the current folder: a copy of the vSRO SMC folder's
        // (JMXVSRO_SMC_DIR or OPENVSRO_SMC_DIR, else D:\Silkroad\VSRO_TestIn\SMC) when there is one.
        string smcDir = Environment.GetEnvironmentVariable("JMXVSRO_SMC_DIR") ?? Environment.GetEnvironmentVariable("OPENVSRO_SMC_DIR") ?? @"D:\Silkroad\VSRO_TestIn\SMC";
        string refData = Path.Combine(smcDir, "SR_GameRefData");
        bool bRefData = Directory.Exists(refData);
        if (bRefData)
        {
            Directory.CreateDirectory(Path.Combine(dir, "SR_GameRefData"));
            foreach (string file in Directory.GetFiles(refData))
                File.Copy(file, Path.Combine(dir, "SR_GameRefData", Path.GetFileName(file)), true);
        }
        string oldCurrentDir = Environment.CurrentDirectory;
        Environment.CurrentDirectory = dir;
        SMC.Core.SmcSetting setting = new() { CurrentDir = dir };
        SMC.Core.SmcArchitecture arch = SmcTestArchitecture(setting);
        Check(arch.FindMachine(1)?.MachineManagerId == 9 && arch.FindServerBody(8)?.Shard?.Name == "Shard1", "test links");
        SMC.Core.SmcContext context = new(new SMC.Core.SmcNet(), arch, setting);
        List<string> done = [];
        Exception? error = null;
        Thread thread = new(() =>
        {
            try
            {
                foreach (SMC.Core.SmcPlugins.Entry entry in SMC.Core.SmcPlugins.Entries)
                {
                    SMC.Core.ISmcPlugin plugin;
                    try
                    {
                        plugin = entry.Create(context);
                    }
                    catch (InvalidOperationException) when (entry.FileName == "ModulePatch" && Environment.Is64BitProcess)
                    {
                        // VerData.dll is 32-bit: not in this (64-bit) process; the console skips
                        // the plugin then.
                        done.Add(entry.FileName + " (skipped: 32-bit VerData.dll)");
                        continue;
                    }
                    catch (InvalidOperationException e) when (!bRefData && e.Message.Contains("SR_GameRefData"))
                    {
                        done.Add($"{entry.FileName} (skipped: no {e.Message})");
                        continue;
                    }
                    using System.Windows.Forms.Form host = new() { ClientSize = new System.Drawing.Size(1280, 800) };
                    plugin.View.Dock = System.Windows.Forms.DockStyle.Fill;
                    host.Controls.Add(plugin.View);
                    host.CreateControl();
                    using System.Drawing.Bitmap bitmap = new(1280, 800);
                    host.DrawToBitmap(bitmap, new System.Drawing.Rectangle(0, 0, 1280, 800));
                    Check(plugin.Name.Length != 0, $"{entry.FileName} name");
                    done.Add(entry.FileName);
                }
            }
            catch (Exception e)
            {
                error = e;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        bool bJoined = thread.Join(120000);
        Environment.CurrentDirectory = oldCurrentDir;
        Check(bJoined, $"plugin pages in time (a message box?) after [{string.Join(", ", done)}]");
        if (error != null)
            throw new Exception($"plugin page failed after [{string.Join(", ", done)}]", error);
        Console.WriteLine($"       pages: {string.Join(", ", done)}");
        Check(done.Count == SMC.Core.SmcPlugins.Entries.Count, "every plugin");
        Check(File.Exists(Path.Combine(dir, "SMC_ServerControl.cfg")), "ServerControl layout saved");
        foreach (string file in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
            File.SetAttributes(file, FileAttributes.Normal);
        Directory.Delete(dir, true);
    }
}
