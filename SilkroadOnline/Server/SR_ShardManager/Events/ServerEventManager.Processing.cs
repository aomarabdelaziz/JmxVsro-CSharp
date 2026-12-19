using OpenVSRO.ServerCommon.Records;
using OpenVSRO.ServerCommon.Reference;
using OpenVSRO.ShardManager.Protocol;

namespace OpenVSRO.ShardManager.Events;

// The detecting notifications of the game servers (ServerEventProcessing.cpp: ProcessingEvent
// 0x67e8b0, ProcessingServerEventCompletion 0x67eae0) and the completion message.
public sealed partial class ServerEventManager
{
    /// <summary>
    /// CServerEventMgr::OnDetectingNotify (0x67d910, 0x3CF1): {DWORD target, BYTE type, DWORD JID
    /// [, DWORD count with type 2]}; a finished target is ignored.
    /// </summary>
    public void OnDetectingNotify(Msg msg)
    {
        if (!ServerEventMessages.ReadDetecting(msg, _finishedTargets, out ServerEventDetecting notify))
            return;
        ProcessingEvent(notify.Target, notify.Type, notify.UserJID, notify.Count);
    }

    /// <summary>
    /// ProcessingEvent (0x67e8b0): every event that detects the target and has the notified type
    /// (RefServerEvent b4C) counts <paramref name="dwCount"/>. An event that reaches its condition
    /// is completed for the user, logged (reward, then detecting), and its new completions are
    /// notified as type 2 of the event itself (recursively, user 0).
    /// </summary>
    public void ProcessingEvent(uint dwTarget, byte byType, uint dwUserJID, uint dwCount)
    {
        if (!_detectingTargets.TryGetValue(dwTarget, out List<uint>? ids))
            return;
        for (int i = 0; i < ids.Count; ++i)
        {
            uint dwServerEventID = ids[i];
            ServerEvent? serverEvent = FindServerEvent(dwServerEventID);
            if (serverEvent == null)
            {
                Log.Printf(LogFlags.FatalToFile, $"Not found ServerEvent[{(int)dwServerEventID}]. DetectingTargetID[{(int)dwTarget}]");
                Diagnostics.AssertFail("ProcessingEvent: event");
                continue;
            }
            InstanceServerEvent? record = serverEvent.Record;
            if (record == null)
            {
                Log.Printf(LogFlags.FatalToFile,
                    $"Instance data of ServerEvent[{(int)dwServerEventID}] is NULL..DetectingServerEvent[{(int)dwTarget}]. You must be debugging!! Right now!!");
                Diagnostics.AssertFail("ProcessingEvent: record");
                continue;
            }
            RefServerEvent? reference = serverEvent.Ref;
            if (reference == null)
            {
                Log.Printf(LogFlags.FatalToFile, $"ProcessingEvent()!!!! pRefServerEvent[{record.ID}] == NULL");
                Diagnostics.AssertFail("ProcessingEvent: reference");
                continue;
            }
            if (byType != reference.B4C)
                continue;
            uint dwCondition = (uint)record.AchievementCondition;
            if ((uint)serverEvent.AddCurrentValue((int)dwCount) < dwCondition)
                continue;
            int nSyncedCompletion = serverEvent.SyncedCompletion;
            if (!ProcessingServerEventCompletion(serverEvent, dwUserJID))
            {
                Log.Printf(LogFlags.FatalToFile, $"God...Failed to processing server event completion. ServerEventID[{serverEvent.GetID()}]");
                Diagnostics.AssertFail("ProcessingEvent: completion");
                continue;
            }
            if (!serverEvent.LogReward(dwUserJID))
                Log.Printf(LogFlags.FatalToFile, $"Failed to append completion ServerEvent[{serverEvent.GetID()}] Log");
            if (!serverEvent.LogDetecting())
                Log.Printf(LogFlags.FatalToFile, $"Failed to append start ServerEvent[{serverEvent.GetID()}] Log");
            int nCompletion = serverEvent.GetCompletionValue();
            ProcessingEvent((uint)serverEvent.GetID(), 2, 0, unchecked((uint)(nCompletion - nSyncedCompletion)));
        }
    }

    /// <summary>
    /// ProcessingServerEventCompletion (0x67eae0): the full rounds go to the completion count; the
    /// next condition follows the number of users online unless the reference keeps it fixed
    /// (b4D); the record is updated; the completion goes out now or, with a reward target (b50),
    /// as a delayed job with the reward.
    /// </summary>
    private bool ProcessingServerEventCompletion(ServerEvent serverEvent, uint dwUserJID)
    {
        serverEvent.ApplyCompletionCount();
        RefServerEvent? reference = serverEvent.Ref;
        if (reference == null)
        {
            Log.Printf(LogFlags.FatalToFile, $"ProcessingServerEventCompletion()!!! pRefServerEvent[{serverEvent.GetID()}] == NULL");
            Diagnostics.AssertFail("ProcessingServerEventCompletion");
            return false;
        }
        if (reference.B4D == 0 && serverEvent.SetRequiredValue(services.Users.Count) == -1)
        {
            Log.Printf(LogFlags.FatalToFile, $"Failed to CalculateAchievementCondition()!!. ServerEventID[{serverEvent.GetID()}]");
            return false;
        }
        if (!serverEvent.RequestUpdate())
        {
            Log.Printf(LogFlags.FatalToFile, $"Failed to update ServerEvent[{serverEvent.GetID()}]");
            return false;
        }
        if (reference.B50 != 0)
        {
            if (!AppendDelayJobForCompletionAndReward(serverEvent, dwUserJID))
            {
                Log.Printf(LogFlags.FatalToFile, $"Failed to AppendDelayJobForCompletionAndReward()!!. ServerEventID[{serverEvent.GetID()}]");
                return false;
            }
        }
        else if (!NotifyCompletionMsg(serverEvent))
        {
            Log.Printf(LogFlags.FatalToFile, $"Failed to NotifyCompletionMsg()!!. ServerEventID[{serverEvent.GetID()}]");
            return false;
        }
        return true;
    }

    /// <summary>CServerEventMgr::NotifyCompletionMsg (0x67ef10): the completion of the event (with the next condition for a progress event); false (assert) without reference.</summary>
    public bool NotifyCompletionMsg(ServerEvent serverEvent)
    {
        RefServerEvent? reference = serverEvent.Ref;
        if (reference == null)
        {
            Diagnostics.AssertFail("NotifyCompletionMsg");
            return false;
        }
        int nID = serverEvent.GetID();
        int nCondition = reference.B58 == 1 && reference.B4D == 0 ? serverEvent.GetAchievementCondition() : 0;
        Broadcast(ServerEventMessages.Completion(nID, reference.B58, reference.B4D, nCondition));
        return true;
    }
}
