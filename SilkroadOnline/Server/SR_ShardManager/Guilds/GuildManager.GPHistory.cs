using OpenVSRO.BSLib.DB;
using OpenVSRO.ServerCommon.Db;
using OpenVSRO.ServerCommon.Records;
using OpenVSRO.ShardManager.Protocol;
using OpenVSRO.ShardManager.Users;

namespace OpenVSRO.ShardManager.Guilds;

// The gathered SP (GP) of the guilds and its history (Guild.cpp).
public sealed partial class GuildManager
{
    /// <summary>The GP history rows above which _DeleteGPHistory trims it.</summary>
    public const int GPHistoryTrimAbove = 100;

    /// <summary>
    /// Subtype 44, CGuildManager::OnUpdateGuildSP (0x43ac80): {request, guild, offset}: the GP
    /// moved and saved; 0x38F5 subtype 44 before the answer {1}. An unknown guild is logged.
    /// </summary>
    private void OnUpdateGuildSP(Msg msg)
    {
        uint dwSessionID = msg.SessionId;
        uint dwRequestID = msg.ReadUInt32();
        uint dwGuildID = msg.ReadUInt32();
        int nOffset = msg.ReadInt32();
        Guild? guild = FindGuildT(dwGuildID);
        if (guild == null)
        {
            Log.Printf(LogFlags.FatalToFile, $"Update Guild SP Failed!! GUILDID[{(int)dwGuildID}] Offset[{nOffset}] CurSP[-1]");
            SendAckResult(dwSessionID, dwRequestID, GuildResults.GuildNotFound);
            return;
        }
        ushort wResult = guild.OffsetGP(nOffset, true);
        if (wResult != GuildResults.Ok)
        {
            SendAckResult(dwSessionID, dwRequestID, wResult);
            return;
        }
        SendGPUpdated(dwGuildID, guild.Record!.GatheredSP);
        SendAckResult(dwSessionID, dwRequestID, GuildResults.Ok);
    }

    /// <summary>Subtype 45, CGuildManager::OnOffsetGP (0x43adc0): {guild, offset, BYTE save}, no answer; 0x38F5 subtype 44 on success.</summary>
    private void OnOffsetGP(Msg msg)
    {
        uint dwGuildID = msg.ReadUInt32();
        int nOffset = msg.ReadInt32();
        byte bySave = msg.ReadByte();
        Guild? guild = FindGuildT(dwGuildID);
        if (guild == null)
            return;
        if (guild.OffsetGP(nOffset, bySave != 0) == GuildResults.Ok)
            SendGPUpdated(dwGuildID, guild.Record!.GatheredSP);
    }

    /// <summary>
    /// Subtype 53, CGuildManager::OnOffsetGPAndLevel (0x43b160): {guild, JID, offset, BYTE
    /// reason, BYTE save}, no answer: GP spent by the game server: 0x38F5 subtype 44, the history
    /// row with the negated offset (subtype 53), the history trimmed (subtype 54). Failures assert.
    /// </summary>
    private void OnOffsetGPAndLevel(Msg msg)
    {
        uint dwGuildID = msg.ReadUInt32();
        uint dwJID = msg.ReadUInt32();
        int nOffset = msg.ReadInt32();
        byte byReason = msg.ReadByte();
        byte bySave = msg.ReadByte();
        Guild? guild = FindGuildT(dwGuildID);
        if (guild == null)
        {
            Diagnostics.AssertFail("CGuildManager::OnOffsetGPAndLevel: no guild");
            return;
        }
        if (guild.OffsetGP(nOffset, bySave != 0) != GuildResults.Ok)
        {
            Diagnostics.AssertFail("CGuildManager::OnOffsetGPAndLevel: offset");
            return;
        }
        SendGPUpdated(dwGuildID, guild.Record!.GatheredSP);
        if (DBAddGPHistory(dwGuildID, dwJID, -nOffset, byReason) != GuildResults.Ok)
        {
            Diagnostics.AssertFail("CGuildManager::OnOffsetGPAndLevel: history");
            return;
        }
        SendGuildInfo53(dwGuildID);
        TrimGPHistory(guild, dwGuildID);
    }

    /// <summary>The trim of the level-up and GP spending: above 100 rows <see cref="DBDeleteGPHistory"/>, then 0x38F5 subtype 54 with the count.</summary>
    private void TrimGPHistory(Guild guild, uint dwGuildID)
    {
        if (guild.GPHistory.Count > GPHistoryTrimAbove)
        {
            byte byCount = DBDeleteGPHistory(guild);
            if (byCount != 0)
                SendGPHistory54(dwGuildID, byCount);
        }
    }

    /// <summary>
    /// CGuildManager::DBAddGPHistory (0x43c5d0): a reason of 9 or above (0x4C0B), an unknown guild
    /// or user assert; the row of the user's character (<see cref="AddGPHistoryForCharacter"/>).
    /// </summary>
    public ushort DBAddGPHistory(uint dwGuildID, uint dwJID, int nGP, byte byReason)
    {
        if (byReason >= 9)
        {
            Diagnostics.AssertFail("CGuildManager::DBAddGPHistory: reason " + byReason);
            return GuildResults.GPHistoryReason;
        }
        Guild? guild = FindGuildT(dwGuildID);
        if (guild == null)
        {
            Diagnostics.AssertFail("CGuildManager::DBAddGPHistory: no guild");
            return GuildResults.GuildNotFound;
        }
        User? user = _services.Users.FindUserByJID(dwJID);
        if (user == null)
        {
            Diagnostics.AssertFail("CGuildManager::DBAddGPHistory: no user");
            return GuildResults.MemberNotFound;
        }
        return AddGPHistoryForCharacter(guild, user.CharID, nGP, byReason);
    }

    /// <summary>
    /// CGuildManager::AddGPHistoryForCharacter: _AddGPHistory with two output parameters (the
    /// result, SMALLINT, and the new row ID); the row is selected by its ID and put to the front
    /// of the guild's history. A failed statement is logged ("Failed WriteGPHistory!!!"); the
    /// other failures assert.
    /// </summary>
    public ushort AddGPHistoryForCharacter(Guild guild, uint dwCharID, int nGP, byte byReason)
    {
        string sql = GuildSql.AddGPHistory(guild.GetID(), dwCharID, nGP, byReason);
        List<DBParam> parameters =
        [
            new DBParam { Type = DBParamType.SmallInt, IOType = DBParamIO.Output },
            new DBParam { Type = DBParamType.Integer, IOType = DBParamIO.Output },
        ];
        int nExec = Sql.ExecDirectWithParams(sql, parameters);
        if ((nExec & ~1) != 0)
        {
            Log.Printf(LogFlags.FatalToFile, $"Failed WriteGPHistory!!! DB Query Error( {nExec} ): {sql}");
            return GuildResults.GPHistoryFailed;
        }
        if (parameters[0].Value < 1)
        {
            Diagnostics.AssertFail("CGuildManager::AddGPHistoryForCharacter: result " + parameters[0].Value);
            return GuildResults.GPHistoryFailed;
        }
        int nHistoryID = (int)parameters[1].Value;
        if (nHistoryID == 0)
        {
            Diagnostics.AssertFail("CGuildManager::AddGPHistoryForCharacter: no row ID");
            return GuildResults.GPHistoryFailed;
        }
        DBTable? table = Table(ShardTableSlot.GPHistory);
        if (table == null)
        {
            Diagnostics.AssertFail("CGuildManager::AddGPHistoryForCharacter: no table");
            return GuildResults.Failed;
        }
        List<InstanceGPHistory> list = [];
        if (table.SelectWhere(GuildSql.WhereID(nHistoryID), GuildSql.SelectConn, list, 0) == 0 || list.Count == 0)
        {
            table.FreeRecords(list);
            Diagnostics.AssertFail("CGuildManager::AddGPHistoryForCharacter: select");
            return GuildResults.Failed;
        }
        // Not in the original: further rows of the ID (there are none) go back to the table.
        for (int i = 1; i < list.Count; ++i)
            table.FreeRecord(list[i]);
        if (!guild.AddGPHistory(list[0], 1))
            return GuildResults.Failed;
        return GuildResults.Ok;
    }

    /// <summary>
    /// CGuildManager::DBDeleteGPHistory (0x43c910): _DeleteGPHistory; the number of rows deleted
    /// (0..255; others assert and give 0), popped from the guild's history.
    /// </summary>
    public byte DBDeleteGPHistory(Guild guild)
    {
        if (!Sql.ExecProcedure(GuildSql.DeleteGPHistory((int)guild.GetID()), out int nResult))
            return 0;
        if (nResult < 0 || nResult > 0xFF)
        {
            Diagnostics.AssertFail("CGuildManager::DBDeleteGPHistory: result " + nResult);
            return 0;
        }
        if ((byte)nResult != 0)
            guild.PopGPHistory((byte)nResult);
        return (byte)nResult;
    }

    /// <summary>CGuildManager::SendGuildInfo53: 0x38F5 subtype 53 with the newest GP history row of the guild; nothing for an unknown guild.</summary>
    public void SendGuildInfo53(uint dwGuildID)
    {
        Guild? guild = FindGuildT(dwGuildID);
        if (guild == null)
            return;
        Msg msg = GuildMessages.Notify(GuildNotifyTypes.GPHistory);
        guild.WriteLastGPHistory(msg);
        Broadcast(msg);
    }

    /// <summary>CGuildManager::SendGPHistory54: 0x38F5 subtype 54 {guild, BYTE count}; an unknown guild asserts, a count of 0 sends nothing.</summary>
    public void SendGPHistory54(uint dwGuildID, byte byCount)
    {
        if (FindGuild(dwGuildID) == null)
        {
            Diagnostics.AssertFail("CGuildManager::SendGPHistory54: no guild");
            return;
        }
        if (byCount == 0)
            return;
        Broadcast(GuildMessages.GPHistoryPopped(dwGuildID, byCount));
    }
}
