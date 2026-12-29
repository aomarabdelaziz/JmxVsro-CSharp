using JmxVsro.GameServer.Objects.Abnormal;
using JmxVsro.GameServer.Objects.Params;

namespace JmxVsro.GameServer.Objects;

// The abnormal states of a character (CGObjChar +m_AbnormalStatus, GCharAbnormalStatusMgr.cpp) and
// the CGObjChar parts they use (GObjChar.cpp: IsFrozenState, IsStatus14State, IsStatus6State,
// GetRestrictState, SendParam140).
public abstract partial class CharacterObject
{
    /// <summary>The parameter 140 of a character to its region: game ID, value (CGObjChar::SendParam140).</summary>
    public const ushort MsgParam140 = 0x3200;

    private AbnormalStatusManager? _abnormal;

    /// <summary>+m_AbnormalStatus: the abnormal states of the character.</summary>
    public AbnormalStatusManager Abnormal => _abnormal ??= new AbnormalStatusManager(this);

    /// <summary>CGObjChar::IsFrozenState: status 0 active.</summary>
    public bool IsFrozenState => _abnormal?.IsActive(0) == true;
    /// <summary>CGObjChar::IsStatus14State: status 14 (stun) active.</summary>
    public bool IsStatus14State => _abnormal?.IsActive(14) == true;
    /// <summary>CGObjChar::IsStatus6State: status 6 active.</summary>
    public bool IsStatus6State => _abnormal?.IsActive(6) == true;

    /// <summary>
    /// CGObjChar::GetRestrictState: the motion an abnormal state forces (10 frozen, 9 status 14, 19
    /// status 6), else <see cref="MotionStates.NoRestriction"/> (21).
    /// </summary>
    public byte RestrictState
    {
        get
        {
            if (IsFrozenState)
                return 10;
            if (IsStatus14State)
                return 9;
            return IsStatus6State ? (byte)19 : MotionStates.NoRestriction;
        }
    }

    /// <summary>CGObjChar::SendParam140 (slot 315): 0x3200 {game ID, parameter 140} to the region.</summary>
    public void SendParam140()
    {
        Msg msg = new(MsgParam140);
        msg.WriteUInt32(GameID).WriteSingle(GetParam(ParamID.Param140));
        SendToBlock(msg);
    }

    /// <summary>+A0C m_bySendAbnormal: the next vital change sends the abnormal states (a refreshed state).</summary>
    internal void SetSendAbnormal(bool bValue) => _sendAbnormal = bValue;

    /// <summary>The flags of a change for the next vital change (+A0E m_wDirty |= ...).</summary>
    internal void MarkVitalDirty(ushort wFlags) => VitalDirty |= wFlags;
}
