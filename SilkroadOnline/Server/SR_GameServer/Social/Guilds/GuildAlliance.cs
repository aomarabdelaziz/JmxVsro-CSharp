using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Guilds;

namespace JmxVsro.GameServer.Social.Guilds;

/// <summary>
/// The game server's members of CAlliance (AssociationReputationMgr.cpp, "Alliance.cpp"): the
/// guilds of the eight slots are looked up in the guild manager.
/// </summary>
public sealed class GuildAlliance : Alliance
{
    /// <summary>ALLIANCE_SLOT_COUNT.</summary>
    public const int SlotCount = 8;

    private static Guild? FindAllyGuild(Game game, uint dwGuildID) => game.Guilds.FindGuild(dwGuildID) as Guild;

    /// <summary>The guild ID of a slot (Ally[i]).</summary>
    public uint Ally(int nSlot) => unchecked((uint)GetSlot(nSlot));

    /// <summary>
    /// CAlliance::SetGuild (sub_5B8C70): the guild goes to the slot; a used slot asserts and logs
    /// "Anohter Alliance guild is set in that index!! ..." (0x1000000).
    /// </summary>
    public void SetGuild(uint dwGuildID, byte bySlot)
    {
        if (Record!.GetAlly(bySlot) != 0)
        {
            Diagnostics.AssertFail("CAlliance::SetGuild: slot used");
            Diagnostics.Log(LogFlags.Warning, $"Anohter Alliance guild is set in that index!! AllianceID[{Record.ID}] GuildID[{(int)dwGuildID}] Index[{bySlot}]");
            return;
        }
        Record.SetAlly(bySlot, unchecked((int)dwGuildID));
    }

    /// <summary>CAlliance::NotifyGuildInfo (sub_5B9000): every other loaded guild of the alliance hears of the guild's info.</summary>
    public void NotifyGuildInfo(Game game, Guild? guild, byte byMask)
    {
        if (guild == null)
            return;
        uint dwOwnID = guild.GetID();
        for (int i = 0; i < SlotCount; ++i)
        {
            uint dwGuildID = Ally(i);
            if (dwGuildID != 0 && dwOwnID != dwGuildID && FindAllyGuild(game, dwGuildID) is { } ally)
                ally.NotifyAllyInfo(game, guild, byMask);
        }
    }

    /// <summary>CAlliance::GetCurCrestRevChecked (sub_5B9350): no record asserts.</summary>
    public int GetCurCrestRevChecked()
    {
        if (Record == null)
        {
            Diagnostics.AssertFail("CAlliance::GetCurCrestRevChecked: no record");
            return 0;
        }
        return Record.CurCrestRev;
    }

    /// <summary>CAlliance::BroadcastMsg (sub_5B9190): a copy to the online members of every loaded guild.</summary>
    public void BroadcastMsg(Game game, Msg msg)
    {
        for (int i = 0; i < SlotCount; ++i)
        {
            uint dwGuildID = Ally(i);
            if (dwGuildID == 0 || FindAllyGuild(game, dwGuildID) is not { } guild)
                continue;
            guild.BroadcastToLocalMember(game, Guild.CopyMsg(msg), 0);
        }
        msg.SkipRemaining();
    }

    /// <summary>CAlliance::BroadcastToMemberRegions (sub_5B90E0): a copy to the regions of the members of every loaded guild.</summary>
    public void BroadcastToMemberRegions(Game game, Msg msg)
    {
        for (int i = 0; i < SlotCount; ++i)
        {
            uint dwGuildID = Ally(i);
            if (dwGuildID == 0 || FindAllyGuild(game, dwGuildID) is not { } guild)
                continue;
            guild.BroadcastToMemberRegions(Guild.CopyMsg(msg));
        }
        msg.SkipRemaining();
    }

    /// <summary>CAlliance::SetCurCrestRev (sub_5B92F0): 0 also clears the last revision.</summary>
    public void SetCurCrestRev(int nCrestRev)
    {
        if (Record == null)
        {
            Diagnostics.AssertFail("CAlliance::SetCurCrestRev: no record");
            return;
        }
        Record.CurCrestRev = nCrestRev;
        if (nCrestRev == 0)
            Record.LastCrestRev = 0;
    }

    /// <summary>CAlliance::WriteGuildNames (sub_5B9370): the guild count (BYTE), the name of each loaded guild.</summary>
    public void WriteGuildNames(Game game, Msg msg)
    {
        msg.WriteByte(CountGuilds());
        for (int i = 0; i < SlotCount; ++i)
        {
            uint dwGuildID = Ally(i);
            if (dwGuildID != 0 && FindAllyGuild(game, dwGuildID) is { } guild)
                msg.WriteString(guild.Name);
        }
    }

    /// <summary>CAlliance::SendChatToLocal (sub_5B9080): the chat to the online members of every loaded guild.</summary>
    public void SendChatToLocal(Game game, byte byType, string name, string text)
    {
        for (int i = 0; i < SlotCount; ++i)
        {
            uint dwGuildID = Ally(i);
            if (dwGuildID != 0 && FindAllyGuild(game, dwGuildID) is { } guild)
                guild.SendChatToLocal(game, text, name, byType);
        }
    }

    /// <summary>CAlliance::NotifyGuildJoined (sub_5B8F80): the other loaded guilds hear of the new one; null asserts.</summary>
    public void NotifyGuildJoined(Game game, Guild? guild)
    {
        if (guild == null)
        {
            Diagnostics.AssertFail("CAlliance::NotifyGuildJoined: no guild");
            return;
        }
        uint dwOwnID = guild.GetID();
        for (int i = 0; i < SlotCount; ++i)
        {
            uint dwGuildID = Ally(i);
            if (dwGuildID != 0 && dwGuildID != dwOwnID && FindAllyGuild(game, dwGuildID) is { } ally)
                ally.NotifyAllyJoined(game, guild);
        }
    }

    /// <summary>
    /// CAlliance::RemoveGuild (DB_Delete_allied, 0x5B8CF0): every loaded guild hears of the guild
    /// that left; its slot is emptied. A slot whose guild is not loaded asserts, logs "Delete
    /// allied guild error!! ..." (0x1000000) and stops (false).
    /// </summary>
    public bool RemoveGuild(Game game, uint dwGuildID, byte byReason)
    {
        for (byte i = 0; i < SlotCount; ++i)
        {
            uint dwSlotGuildID = Ally(i);
            if (dwSlotGuildID == 0)
                continue;
            if (FindAllyGuild(game, dwSlotGuildID) is not { } guild)
            {
                Diagnostics.AssertFail("CAlliance::RemoveGuild: guild not loaded");
                Diagnostics.Log(LogFlags.Warning, $"Delete allied guild error!! (guild is not alliance) Alliance[{Record!.ID}] Guild [{(int)dwGuildID}]");
                return false;
            }
            guild.OnAllianceGuildRemoved(game, dwGuildID, byReason);
            if (dwSlotGuildID == dwGuildID)
                Record!.SetAlly(i, 0);
        }
        return true;
    }

    /// <summary>CAlliance::Disband (sub_5B8DD0): every slot is emptied, its loaded guild leaves; the record goes.</summary>
    public void Disband(Game game)
    {
        if (Record == null)
            return;
        for (int i = 0; i < SlotCount; ++i)
        {
            uint dwGuildID = Ally(i);
            if (dwGuildID == 0)
                continue;
            Record.SetAlly(i, 0);
            if (FindAllyGuild(game, dwGuildID) is { } guild)
                guild.OnAllianceDisbanded(game);
        }
        ReleaseRecord();
    }

    /// <summary>CAlliance::NotifyGuildRenamed (sub_5B9280): the other loaded guilds hear of the new name.</summary>
    public void NotifyGuildRenamed(Game game, Guild guild)
    {
        uint dwOwnID = guild.GetID();
        for (int i = 0; i < SlotCount; ++i)
        {
            uint dwGuildID = Ally(i);
            if (dwGuildID != 0 && dwGuildID != dwOwnID && FindAllyGuild(game, dwGuildID) is { } ally)
                ally.NotifyAllyRenamed(game, guild);
        }
    }

    /// <summary>
    /// CAlliance::WriteToMsg (sub_5B8EB0): the ID, the current crest revision, the master guild,
    /// the guild count (BYTE) and the info (mask 0xFF) of each loaded guild.
    /// </summary>
    public void WriteToMsg(Game game, Msg msg)
    {
        msg.WriteInt32(Record!.ID);
        msg.WriteInt32(Record.CurCrestRev);
        msg.WriteUInt32(GetMasterGuildID());
        msg.WriteByte(CountGuilds());
        for (int i = 0; i < SlotCount; ++i)
        {
            uint dwGuildID = Ally(i);
            if (dwGuildID != 0 && FindAllyGuild(game, dwGuildID) is { } guild)
                guild.WriteInfo(msg, 0xFF);
        }
    }
}
