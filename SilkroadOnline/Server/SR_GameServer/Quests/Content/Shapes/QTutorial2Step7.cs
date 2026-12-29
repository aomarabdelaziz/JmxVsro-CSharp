using JmxVsro.GameServer.Objects;

namespace JmxVsro.GameServer.Quests.Content.Shapes;

/// <summary>
/// CQTutorial2Step7 (QTUTORIAL2_CH_7.h, C134 / C137): the tutorial end quests CQTUTORIAL2_CH_7 and
/// CQTUTORIAL2_EU_7, whose slots 22 (sub_882650) and 70 (sub_888620) are one body each: the talk
/// only shows the progress page, the quest marks no NPC.
/// </summary>
public abstract class QTutorial2Step7 : TutorialQuest
{
    /// <summary>The quest of the code name.</summary>
    protected QTutorial2Step7(string codeName) : base(codeName)
    {
    }

    /// <summary>
    /// Slot 22 (sub_882650; the NPC, the event, the answer kind, the player): no mission talk, no
    /// script; kind 0 shows the progress text with OK (the handler of the NPC's index, the count
    /// when it is none of the list), the other kinds close the menu and refresh the spots. 0 when
    /// the quest is not ready (the original leaves the caller's eax).
    /// </summary>
    /// <remarks>The original reads the menu context and the quest data without using them.</remarks>
    public override int OnEvent01(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (Ready == 0 || other is not PlayerCharacter pc)
            return 0;
        int nNPC = FindNPCIndex(obj);
        if (nKind != 0)
        {
            pc.TerminateMenu(game);
            return UpdateSpots(game, pc, obj);
        }
        return ShowQuestMenu(pc, TalkProgress, 0, 1, NpcHandlerAt(nNPC));
    }

    /// <summary>
    /// Slot 70 (sub_888620): a ready quest only removes its spots (UnregisterSpotByQuest's result);
    /// 0 when not ready (the original: the caller's eax).
    /// </summary>
    public override int UpdateSpots(Game game, PlayerCharacter pc, GameObject? npc)
    {
        if (Ready == 0)
            return 0;
        return pc.UnregisterSpotByQuest(ID) ? 1 : 0;
    }
}
