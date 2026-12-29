using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Parties;

namespace JmxVsro.GameServer.Social.Parties;

/// <summary>
/// A member of a game server party (sPartyMember, Party.cpp; 0x68 bytes): the party it is in and
/// its info (<see cref="PartyMemberInfo"/>, shared with the shard manager).
/// </summary>
public sealed class PartyMember
{
    /// <summary>+00 m_dw00: the party (CParty*).</summary>
    public Party? Party { get; private set; }
    /// <summary>+04 m_Info: the info the shard manager and the clients get.</summary>
    public PartyMemberInfo Info { get; } = new();
    /// <summary>The JID of the member (its info's m_dwID).</summary>
    public uint JID => Info.ID;

    /// <summary>
    /// sPartyMember::FillFromPC (sub_5BAE80): the whole info from the player: JID, the character
    /// name in job state 4 else the nick name (an empty name asserts and logs "Party Matching Data
    /// was in trouble!!"), the job state as party type, the guild name, RefObjID, level, the HP /
    /// MP tenths (truncated), region, the truncated position, the world / layer and the top
    /// masteries.
    /// </summary>
    /// <remarks>The angle field holds the world / layer DWORD (slot 5), as in the original.</remarks>
    public static PartyMember FromPlayer(PlayerCharacter pc)
    {
        PartyMember member = new();
        member.FillFromPC(pc);
        return member;
    }

    /// <inheritdoc cref="FromPlayer"/>
    public void FillFromPC(PlayerCharacter pc)
    {
        Info.ID = pc.JID;
        if (pc.JobState == 4)
        {
            Info.Name = pc.Name;
            if (Info.Name.Length == 0)
            {
                Diagnostics.AssertFail("sPartyMember::FillFromPC: no character name");
                Diagnostics.Log(LogFlags.FatalToFile, "Party Matching Data was in trouble!! (CharName)");
            }
        }
        else
        {
            Info.Name = pc.NickName;
            if (Info.Name.Length == 0)
            {
                Diagnostics.AssertFail("sPartyMember::FillFromPC: no nick name");
                Diagnostics.Log(LogFlags.FatalToFile, $"Party Matching Data was in trouble!! (NickName) CharName - {pc.Name}");
            }
        }
        Info.PartyType = pc.JobState;
        Info.GuildName = pc.GuildName;
        Info.RefObjID = pc.Ref is { } refObj ? unchecked((uint)refObj.ID) : 0;
        Info.Level = pc.Level;
        int nHP = (int)(pc.CurHP / (double)pc.MaxHP * 10.0);
        int nMP = (int)(pc.CurMP / (double)pc.MaxMP * 10.0);
        Info.HPMP = (byte)((nHP & 0x0F) | (nMP << 4));
        WritePlace(pc);
        pc.Skills.GetTopMasteries(out uint dwFirst, out uint dwSecond);
        Info.Mastery1 = dwFirst;
        Info.Mastery2 = dwSecond;
    }

    // The region, the truncated position and the world / layer DWORD of the player.
    private void WritePlace(PlayerCharacter pc)
    {
        Info.Region = unchecked((short)pc.Place.Region.Value);
        Info.X = unchecked((uint)(int)pc.Place.Position.X);
        Info.Y = unchecked((uint)(int)pc.Place.Position.Y);
        Info.Z = unchecked((uint)(int)pc.Place.Position.Z);
        Info.Angle = PlayerParty.WorldKey(pc);
    }

    /// <summary>sPartyMember::ReadInfo (sub_5BB0B0): the info parts of the message; their mask.</summary>
    public PartyMemberFields ReadInfo(Msg msg) => Info.Read(msg);

    /// <summary>
    /// sPartyMember::SetParty (sub_5BAE20): the member is in the party, and its player (when
    /// online) gets it (CGObjPC::SetParty).
    /// </summary>
    public void SetParty(Game game, Party party)
    {
        Party = party;
        game.FindPlayerByJID(JID)?.SetParty(party);
    }

    /// <summary>
    /// sPartyMember::UpdateInfo (sub_5BB0C0): the parts of the info the flags ask for, from the
    /// player (8 level, 2 HP / MP tenths, 1 region / position / world, 0x10 guild name, 0x20 top
    /// masteries, 0x40 name / RefObjID). Returns the write mask of the parts (HP / MP only when a
    /// tenth changed).
    /// </summary>
    /// <remarks>
    /// The HP tenth is 1 - (int)(ratio * -10) (so a part of a tenth rounds up) and 0 at no HP; the
    /// MP tenth is truncated. Both are compared with the old ones.
    /// </remarks>
    public PartyMemberFields UpdateInfo(PlayerCharacter pc, byte byFlags)
    {
        PartyMemberFields mask = PartyMemberFields.None;
        if ((byFlags & 0x08) != 0)
        {
            mask = PartyMemberFields.Level;
            Info.Level = pc.Level;
        }
        if ((byFlags & 0x02) != 0)
        {
            int nOldHP = Info.HPMP & 0x0F;
            int nHP = 0;
            if (pc.CurHP != 0)
            {
                float fRatio = (float)(pc.CurHP / (double)pc.MaxHP);
                nHP = 1 - (int)(fRatio * -10.0);
            }
            if (nOldHP != nHP)
                mask |= PartyMemberFields.HPMP;
            int nOldMP = Info.HPMP >> 4;
            float fMPRatio = (float)(pc.CurMP / (double)pc.MaxMP);
            int nMP = (int)(fMPRatio * 10.0);
            if (nOldMP != nMP)
                mask |= PartyMemberFields.HPMP;
            if ((mask & PartyMemberFields.HPMP) != 0)
                Info.HPMP = (byte)((nMP << 4) | (nHP & 0x0F));
        }
        if ((byFlags & 0x01) != 0)
        {
            mask |= PartyMemberFields.Position;
            WritePlace(pc);
        }
        if ((byFlags & 0x10) != 0)
        {
            mask |= PartyMemberFields.Guild;
            Info.GuildName = pc.GuildName;
        }
        if ((byFlags & 0x20) != 0)
        {
            mask |= PartyMemberFields.Mastery;
            pc.Skills.GetTopMasteries(out uint dwFirst, out uint dwSecond);
            Info.Mastery1 = dwFirst;
            Info.Mastery2 = dwSecond;
        }
        if ((byFlags & 0x40) != 0)
        {
            mask |= PartyMemberFields.Name;
            Info.Name = pc.Name;
            Info.RefObjID = pc.Ref is { } refObj ? unchecked((uint)refObj.ID) : 0;
        }
        return mask;
    }

    /// <summary>
    /// sPartyMember::Clear (sub_5BAE40): no party, the info cleared (the guild name stays). Called
    /// before <see cref="Release"/>, so the player of the cleared ID 0 keeps his party.
    /// </summary>
    public void Clear()
    {
        Party = null;
        Info.Clear();
    }

    /// <summary>
    /// sPartyMember::~sPartyMember (sub_5BAD90): the player of the member's ID (when online) leaves
    /// the party (CGObjPC::SetParty(NULL)) and loses its matching ID; then no party.
    /// </summary>
    /// <remarks>
    /// The port calls it wherever the original deletes a member (a member that leaves, a dismissed
    /// party, a refused member, the members a failed creation job still owns, and the temporary
    /// member of a join job), so the player's party state follows the original there too.
    /// </remarks>
    public void Release(Game game)
    {
        if (Info.ID != 0 && game.FindPlayerByJID(Info.ID) is { } pc)
        {
            pc.SetParty(null);
            pc.PartyMatchingID = 0;
        }
        Party = null;
    }
}
