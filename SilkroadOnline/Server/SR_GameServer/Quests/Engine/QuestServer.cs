using System.Globalization;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Skills;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Reference;
using JmxVsro.ServerCommon.Shard;

namespace JmxVsro.GameServer.Quests.Engine;

/// <summary>
/// Quest::CGameServer (QuestGameServer.h/.cpp; vftable 0xAFA76C, 51 slots; the object 0xCE25C4,
/// g_pQuestGameServer): what the quest scripts call in the game server: the log, the quest timers,
/// objects and reference data by code name, the game time, string helpers and the quest manager.
/// </summary>
/// <remarks>
/// The slots keep their numbers in the documentation. Not ported yet (their callers are the script
/// functions and the content classes): 5 SpawnMonster, 7 / 8 the NPCs by code name, 18 and 47 .. 50
/// DelItems, 20 IsInRange, 26 RemoveAllItems, 27 GetPlaceByJID, 29 CreateInstanceWorld,
/// 30 GameWorldMgrSub5F75F0, 31 LeaveWorld, 32 CreateNPCByCodeName, 34 LogChar,
/// 42 SendNoticeToShard, 43 GetAIOfCodeName, 44 .. 46 the random rows.
/// </remarks>
public sealed class QuestServer
{
    private readonly Game _game;
    private readonly QuestManager _manager;
    private readonly List<QuestTimer> _timers = [];
    private ShardInfo? _localShardInfo;

    internal QuestServer(Game game, QuestManager manager)
    {
        _game = game;
        _manager = manager;
    }

    /// <summary>+04 m_listTimer: the quest timers, in the order they were added.</summary>
    public IReadOnlyList<QuestTimer> Timers => _timers;
    /// <summary>+10 m_nRand1: the first rand() of the last <see cref="CheckPercent"/>.</summary>
    public int Rand1 { get; private set; }
    /// <summary>+14 m_nRand2: the second rand().</summary>
    public int Rand2 { get; private set; }

    /// <summary>
    /// Slot 0 (0x57ADF0, UpdateTimers; CGame::UpdateSlow through CQuestManager::Update): every timer
    /// whose interval passed raises event 2 of its quest (OnQuestDataJob, kind 0, no objects) and
    /// starts again. 1.
    /// </summary>
    public int UpdateTimers()
    {
        // A raise may add a timer: the timers of the start are walked.
        foreach (QuestTimer timer in _timers.ToArray())
        {
            if (unchecked(GetTick() - timer.LastTick) > timer.Interval)
            {
                _manager.OnQuestDataJob(timer.QuestID, null, 0, null, 2, false);
                timer.LastTick = GetTick();
            }
        }
        return 1;
    }

    /// <summary>
    /// Slot 1 (0x57AC80): the text logged with the flags. The original formats into 1 KB (a longer
    /// text is cut to 1023 characters and asserted) and logs it through "%s".
    /// </summary>
    public int Log(uint dwFlags, string text)
    {
        if (text.Length >= 0x3FF)
        {
            if (text.Length > 0x3FF)
                Diagnostics.AssertFail("Quest::CGameServer::Log: length");
            text = text[..0x3FF];
        }
        Diagnostics.Log(dwFlags, text);
        return 0;
    }

    /// <summary>Slot 2 (0x57AD10): a timer of the quest with the interval (milliseconds), starting now.</summary>
    public void AddTimer(uint dwQuestID, uint dwInterval) =>
        _timers.Add(new QuestTimer(dwQuestID, dwInterval) { LastTick = GetTick() });

    /// <summary>Slot 3 (0x57AD80): every timer dropped.</summary>
    public void ClearTimers() => _timers.Clear();

    /// <summary>Slot 4 (j__rand 0x57AD70): rand() (0 .. 0x7FFF).</summary>
    public int Rand() => Random.Shared.Next(0x8000);

    /// <summary>Slot 6 (0x57AC70): CGame::FindObjectByID.</summary>
    public GameObject? FindObject(uint dwGameID) => _game.FindObject(dwGameID);

    /// <summary>Slot 9 (0x57B060): the ID of the reference object of the code name, 0 without one.</summary>
    public uint GetRefObjIDByCodeName(string codeName) =>
        _game.RefData.FindRefObjByCodeName(codeName) is { } refObj ? (uint)refObj.ID : 0;

    /// <summary>Slot 10 (GetTickCount 0x57B140): the game's tick count.</summary>
    public uint GetTick() => _game.TickCount;

    /// <summary>
    /// Slot 11 (0x57B150): CompareStringA (the user's locale, no flags) minus 2: -1, 0 when equal, 1.
    /// </summary>
    public static int CompareText(string text1, string text2) =>
        Math.Sign(CultureInfo.CurrentCulture.CompareInfo.Compare(text1, text2, CompareOptions.None));

    /// <summary>Slot 12 (0x57B1A0): the ID of the quest of the code name, 0 without one.</summary>
    public uint GetQuestIDByCodeName(string codeName) =>
        _manager.FindQuestByCodeName(codeName) is { } quest ? (uint)quest.ID : 0;

    /// <summary>Slot 13 (0x57B1D0): the NameString of the quest reference, "NULL" without one.</summary>
    public string GetQuestName(uint dwQuestID) => _game.RefData.FindQuest(dwQuestID)?.NameString ?? "NULL";

    /// <summary>
    /// Slot 14 (0x57B210): the level of the quest of the code name, 0 without one. The original
    /// leaves the level in the low byte over the reference's address; every caller takes the byte.
    /// </summary>
    public int GetQuestLevelByCodeName(string codeName) => _manager.FindQuestByCodeName(codeName)?.Level ?? 0;

    /// <summary>Slot 15 (0x57B180): 0 when the part is in the text (strstr), else -1.</summary>
    public static int FindText(string text, string part) => text.Contains(part, StringComparison.Ordinal) ? 0 : -1;

    /// <summary>Slot 16 (0x57BA70): the hour of the game time.</summary>
    public int GetGameHour() => _game.Time.Hour;

    /// <summary>
    /// Slot 17 (0x57BA90): the day of the game time. The original leaves the day in the low WORD
    /// over the game's address; every caller takes the WORD.
    /// </summary>
    public int GetGameDay() => _game.Time.Day;

    /// <summary>Slot 19: CQuestManager::RegisterQuest.</summary>
    public void RegisterQuest(uint dwQuestID, QuestObject quest) => _manager.RegisterQuest(dwQuestID, quest);

    /// <summary>Slot 21 (0x57BB70): CQuestManager::GetQuestMinLevel.</summary>
    public int GetQuestMinLevel(uint dwQuestID) => _manager.GetQuestMinLevel(dwQuestID);

    /// <summary>Slot 22: CQuestManager::Sub580150 (<see cref="QuestManager.AddValue"/>).</summary>
    public int QuestMgrSub580150(uint dwKey, uint dwValue) => _manager.AddValue(dwKey, dwValue);

    /// <summary>Slot 23: CQuestManager::Sub5801E0 (<see cref="QuestManager.GetValue"/>).</summary>
    public int QuestMgrSub5801E0(uint dwKey) => _manager.GetValue(dwKey);

    /// <summary>Slot 24: CQuestManager::Sub580240 with the arguments the other way round (value, flag).</summary>
    public void QuestMgrSub580240(uint dwValue, uint dwFlag) => _manager.SetValueFlag(dwFlag, dwValue);

    /// <summary>Slot 25: CQuestManager::Sub5802D0 (<see cref="QuestManager.IsValueFree"/>).</summary>
    public int QuestMgrSub5802D0(uint dwValue) => _manager.IsValueFree(dwValue);

    /// <summary>Slot 28 (0x57BD40): CGame::FindPCByJID.</summary>
    public PlayerCharacter? FindPCByJID(uint dwJID) => _game.FindPlayerByJID(dwJID);

    /// <summary>Slot 33 (0x57BD50): the event handler of the quest manager (+0x3C).</summary>
    public void SetQuestEventHandler(IQuestEventHandler? handler) => _manager.EventHandler = handler;

    /// <summary>Slot 35 (0x57BDE0): CFormulae::GetLevelBand with the levels the other way round.</summary>
    public static int GetLevelBand(byte byB, byte byA) => Formulae.GetLevelBand(byA, byB);

    /// <summary>Slot 36 (0x57BE00): CFormulae::GetLevelGrade with the levels the other way round.</summary>
    public static int GetLevelGrade(byte byB, byte byA) => Formulae.GetLevelGrade(byA, byB);

    /// <summary>Slot 37 (0x57BE20): CFormulae::GetExpLevelRate; 1.0 unless both are characters.</summary>
    public float GetExpLevelRate(GameObject receiver, GameObject source) =>
        receiver is CharacterObject a && source is CharacterObject b ? _game.Formulae.GetExpLevelRate(a, b) : 1.0f;

    /// <summary>Slot 38 (0x57AA20): g_fExpRatio.</summary>
    public float GetExpRatio() => _game.Config.ExpRatio;

    /// <summary>
    /// Slot 39 (0x57C230): the shard information of the main process (asserted without one; an
    /// empty one is returned then, the original dereferences NULL).
    /// </summary>
    public ShardInfo GetShardInfo()
    {
        if (_game.Services.HasMain)
            return _game.Services.Main.ShardInfo;
        Diagnostics.AssertFail("Quest::CGameServer::GetShardInfo: main process");
        return _localShardInfo ??= new ShardInfo();
    }

    /// <summary>
    /// Slot 40 (0x57BE70): two rand() (kept) make a value of 0 .. 0.999999; true when the percentage
    /// reaches it, false for a value under 0.000001.
    /// </summary>
    public bool CheckPercent(float fPercent)
    {
        Rand1 = Rand();
        Rand2 = Rand();
        uint dwValue = unchecked(((uint)(Rand2 << 15) | (uint)Rand1) % 1000000);
        float fValue = (float)(dwValue / 1000000.0);
        if (MathF.Abs(fValue) < 0.000001f)
            return false;
        return fPercent / 100.0 >= fValue;
    }

    /// <summary>Slot 41 (0x57BF00): true when there is a reference object of the code name.</summary>
    public bool IsRefObjCodeName(string codeName) => _game.RefData.FindRefObjByCodeName(codeName) != null;
}

/// <summary>Quest::sTimer (0x14 bytes, pooled in the original): one timer of a quest (<see cref="QuestServer.AddTimer"/>).</summary>
/// <param name="questID">+08 m_dwQuestID: the quest whose event 2 the timer raises.</param>
/// <param name="interval">+0C m_dwInterval: milliseconds.</param>
public sealed class QuestTimer(uint questID, uint interval)
{
    /// <summary>+08 m_dwQuestID.</summary>
    public uint QuestID { get; } = questID;
    /// <summary>+0C m_dwInterval.</summary>
    public uint Interval { get; } = interval;
    /// <summary>+10 m_dwLastTick.</summary>
    public uint LastTick { get; set; }
}
