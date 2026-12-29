using JmxVsro.BSNet;

namespace JmxVsro.GameServer.Objects;

// Slot 169 of CGObjNPC and CGObjPC (ChattingByProxy, GObjNPC.cpp): the chat said by proxy.
public abstract partial class CharacterObject
{
    /// <summary>The chat kind of a chat said by proxy (0x3026 kind 13, CGObjChar::SendProxyChat).</summary>
    public const byte ChatKindProxy = 13;

    /// <summary>
    /// CGObjNPC / CGObjPC::ChattingByProxy (slot 169; one body, CGObjChar::SendProxyChat
    /// sub_4C48D0, GObjNPC.cpp:282): a text that is not empty goes to the region as 0x3026
    /// {BYTE 13, DWORD the game ID, the text} (CGObj::SendToRegion). False (the original leaves
    /// eax; no caller reads it).
    /// </summary>
    /// <remarks>
    /// The two character classes of the port (<see cref="Npc.NpcObject"/> for CGObjNPC and its
    /// subclasses, <see cref="PlayerObject"/> for CGObjPC) share this body, as the binary folds
    /// them.
    /// </remarks>
    public override bool ChattingByProxy(string text)
    {
        if (text.Length != 0)
        {
            Msg msg = new(Protocol.GameOpcodes.ChatNotice);
            msg.WriteByte(ChatKindProxy).WriteUInt32(GameID).WriteString(text);
            SendToBlock(msg);
        }
        return false;
    }
}
