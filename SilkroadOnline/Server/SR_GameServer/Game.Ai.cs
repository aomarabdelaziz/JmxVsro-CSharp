using JmxVsro.BSNet;
using JmxVsro.GameServer.Ai.Tactics;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer;

// The commands of the NPCs' tactics: the pump of CGame::UpdateObjects and the character's handler
// table as an NPC runs it (GObjChar.cpp CGObjChar::PumpCmds, GObjChar_2.cpp DispatchMsg).
public sealed partial class Game
{
    /// <summary>
    /// CGObjChar::PumpCmds of an NPC: every command its tactics queued. While a database job holds
    /// the NPC (state byte 4, never for an NPC here) the command goes to OnCmd (a nullsub for an
    /// NPC); otherwise the message filter decides (a refused command goes to OnCmd too) and the
    /// handler of the opcode runs (<see cref="DispatchNpcCommand"/>). The rest of a command is
    /// checked. An exception skips the command and the NPC leaves (life state 3).
    /// </summary>
    public void PumpNpcCommands(NpcObject npc)
    {
        if (npc.Tactics is not { } source)
            return;
        Msg? msg = null;
        try
        {
            while (source.TryPopCommand(out msg))
            {
                if (npc.AsyncQueryPending)
                    msg.SkipRemaining();
                else if (MessageFilter.Pass(msg.Opcode, npc.FilterState))
                    DispatchNpcCommand(npc, msg);
                else
                    msg.SkipRemaining();
                ServerProcessBase.CheckMsgFullyConsumed(msg);
                msg = null;
                if (npc.Tactics != source)
                    return;
            }
        }
        catch (Exception)
        {
            msg?.SkipRemaining();
            npc.SetLifeState(3);
            AI.CommandsPending = true;    // the rest of the queue is taken in the next pass
        }
    }

    /// <summary>
    /// CGObjChar::DispatchMsg (vf376) of an NPC: the handler of the opcode's slot (0x7021 move,
    /// 0x7022 to a place, 0x7023 stop, 0x7024 turn, 0x704F motion, 0x7070 skill, 0x7091 / 0x3091
    /// emotion); an opcode with bit 0x800 or another slot is unhandled: "Unhandled Game SR_MSG:
    /// 0x%x [data size: %d]" and the NPC leaves (3).
    /// </summary>
    /// <remarks>
    /// 0x7074 is CGObjChar::OnAutoCommandRequest (slot 385, 0x4B21E0): the actor takes the request,
    /// the rest of the packet is skipped (the suspect user check is a player's). The storage 0x7034
    /// is a pet's pick up. Not ported for an NPC: the chat 0x7025 (CGObjChar::OnChatRequest, slot
    /// 382): the original casts the NPC to CGObjPC (CheckChatLimit, the party, the guild) and reads
    /// a player's fields, so it has no defined behaviour for an NPC, and no command source of the
    /// original pushes it to one; it stays unhandled here.
    /// </remarks>
    private void DispatchNpcCommand(NpcObject npc, Msg msg)
    {
        ushort wOpcode = msg.Opcode;
        int nSlot = wOpcode & 0x7FF;
        if ((wOpcode & 0xFFF) == nSlot)
        {
            switch (nSlot)
            {
                case 0x021:
                    npc.OnMoveRequest(this, msg);
                    return;
                case 0x022:
                    npc.OnMoveToPlaceRequest(this, msg);
                    return;
                case 0x023:
                    npc.OnStopRequest(msg);
                    return;
                case 0x024:
                    npc.OnTurnRequest(msg);
                    return;
                case 0x04F:
                    npc.ChangeMotion(msg.ReadByte());
                    return;
                case 0x070:
                    SkillEngine.OnRequest(npc, msg);
                    return;
                case 0x091:
                    npc.OnEmotionRequest(msg);
                    return;
                case 0x074:
                    npc.AutoCommands.OnRequest(this, msg);
                    msg.SkipRemaining();
                    return;
                case 0x034:
                    // CGObjChar::StorageOperation (slot 386): the pet's pick up; asserted for another NPC.
                    if (npc is Objects.Cos.PetObject pet)
                    {
                        pet.StorageOperation(this, msg);
                    }
                    else
                    {
                        Diagnostics.AssertFail("CGObjChar::StorageOperation");
                        msg.SkipRemaining();
                    }
                    return;
            }
        }
        Diagnostics.Log(LogFlags.Notify, $"Unhandled Game SR_MSG: 0x{wOpcode:x} [data size: {msg.PayloadSize & 0x7FFF}]");
        msg.SkipRemaining();
        npc.SetLifeState(3);
    }

    /// <summary>
    /// The tactics part of CGameWorld::SpawnObject: the NPC learns its default skills, a tactics is
    /// allocated (CGameAI::AllocTactics), bound (<see cref="AiTactics.Init"/>, the home at the place)
    /// and made the command source, which starts it. False (the tactics destroyed) when Init fails.
    /// </summary>
    private bool AttachTactics(NpcObject npc, Ai.Nest? nest, ServerCommon.Reference.RefTactics tactics, NavMesh.NavPlace place, float fRange = 0f)
    {
        npc.LearnDefaultSkills(Skills, _services.RefData);
        AiTactics source = AI.AllocTactics();
        npc.Nest = nest;
        if (!source.Init(npc, tactics, place, fRange) || !npc.SetCommandSource(source))
        {
            npc.Nest = null;
            npc.Tactics = null;
            source.Destroy();
            return false;
        }
        return true;
    }
}
