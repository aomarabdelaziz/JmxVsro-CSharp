using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Objects;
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

    /// <summary>Slot 1 (vf01 0x933B90): the player uses the item.</summary>
    public override bool CheckRaise(Game game, PlayerCharacter pc, InventoryItem item)
    {
        QuestNotes.NotPorted("CSummonScrollEvent::CheckRaise (vf01 0x933B90)");
        return false;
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
    /// Slot 17 (vf17 0x933640): the set-up (slot 21), the item code names checked, the drop items
    /// registered (slot 25), the cumulative ratios, the summoned monsters registered (slot 26).
    /// </summary>
    public override int Initialize(Game game)
    {
        QuestNotes.NotPorted("CSummonScrollEvent::Initialize (vf17 0x933640)");
        return 0;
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

    /// <summary>Slot 26 (vf26 0x933980): the event registered at the reference object of the monster code name in the monster events (once).</summary>
    public virtual int RegisterAtMob(Game game, string codeName)
    {
        QuestNotes.NotPorted("CSummonScrollEvent::RegisterAtMob (vf26 0x933980)");
        return 0;
    }

    /// <summary>Slot 27 (vf27 0x9348B0): event 4.</summary>
    public virtual int OnEvent04(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        QuestNotes.NotPorted("CSummonScrollEvent::OnEvent04 (vf27 0x9348B0)");
        return 0;
    }

    /// <summary>Slot 28 (vf28 0x9348F0): event 6, a summoned monster died (the gold drops and a pay item).</summary>
    public virtual int OnEvent06(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        QuestNotes.NotPorted("CSummonScrollEvent::OnEvent06 (vf28 0x9348F0)");
        return 0;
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

    /// <summary>sub_934A70: the cumulative ratios of the pay items.</summary>
    public void BuildCumulativeRatios()
    {
        QuestNotes.NotPorted("CSummonScrollEvent::BuildCumulativeRatios (sub_934A70)");
    }

    /// <summary>sub_934AB0: a pay item index by a draw of 0 .. 100 against the cumulative ratios (the first one above the draw); 0 when none is.</summary>
    public int PickPayItemIndex(Game game)
    {
        QuestNotes.NotPorted("CSummonScrollEvent::PickPayItemIndex (sub_934AB0)");
        return 0;
    }

    /// <summary>sub_933EE0: event 11000: <paramref name="nCount"/> monsters MOB_EVE_STRONG_* of the player's level (30 .. 110; nothing below 30) around the player.</summary>
    public void SummonStrongMonsters(Game game, PlayerCharacter pc, int nCount)
    {
        QuestNotes.NotPorted("CSummonScrollEvent::SummonStrongMonsters (sub_933EE0)");
    }

    /// <summary>sub_934470: <paramref name="nCount"/> monsters of the first level band (up to 90) that holds the player's level (nothing below 10) around the player.</summary>
    public void SummonMonsters(Game game, PlayerCharacter pc, int nCount)
    {
        QuestNotes.NotPorted("CSummonScrollEvent::SummonMonsters (sub_934470)");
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
