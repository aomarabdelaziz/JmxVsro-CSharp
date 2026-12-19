using OpenVSRO.BSLib.DB;
using OpenVSRO.ServerCommon.Records;
using OpenVSRO.ServerCommon.Reference;
using OpenVSRO.ShardManager.Characters;
using OpenVSRO.ShardManager.Jobs;
using OpenVSRO.ShardManager.Protocol;
using OpenVSRO.ShardManager.Util;

namespace OpenVSRO.ShardManager.Users;

// The characters of the account (UserCharacter.cpp): loading, creating, deleting and selecting
// one for the game world.
public sealed partial class User
{
    private const int MaxCharactersPerUser = 4;

    /// <summary>
    /// CUser_LoadCharacterByID (0x429b10): a character with the records of the CharID, null for
    /// CharID 0 or when it does not load.
    /// </summary>
    private Character? LoadCharacterByID(uint dwCharID)
    {
        if (dwCharID == 0)
            return null;
        Character character = new(_services);
        if (character.DBLoad(dwCharID))
            return character;
        character.ReleaseDBRecords();
        return null;
    }

    /// <summary>
    /// CUser::LoadCharacters (0x429950): the login info and every character of the _User rows;
    /// false when a row has no CharID or a character does not load.
    /// </summary>
    public bool LoadCharacters(IReadOnlyList<InstanceUser?> charIds, UserLoginInfo info)
    {
        LoginInfo.CopyFrom(info);
        foreach (InstanceUser? record in charIds)
        {
            if (record == null)
            {
                Log.Printf(LogFlags.Fatal, $"char id record loaded but has null char id! [JID: {info.JID}]");
                return false;
            }
            Character? character = LoadCharacterByID((uint)record.CharID);
            if (character == null)
            {
                Log.Printf(LogFlags.Fatal, $"failed to load character! [JID: {info.JID}, CharID: {record.CharID}]");
                return false;
            }
            Characters.Add(character);
        }
        LoginTime = SmallDateTime.Now();
        SetState(UserStates.Lobby);
        return true;
    }

    /// <summary>CUser::CreateCharacter (0x429b70): the new character of the pending create data.</summary>
    public bool CreateCharacter()
    {
        if (CharCount >= MaxCharactersPerUser)
            return false;
        int nCharID = CharacterCreation.DBAddNewChar(_services, this);
        if (nCharID <= 0)
        {
            Log.Printf(LogFlags.Fatal, $"Failed To create new character! [jid: {LoginInfo.JID}, error code: {nCharID}]");
            return false;
        }
        Character character = new(_services);
        if (!character.DBLoad((uint)nCharID))
        {
            character.ReleaseDBRecords();
            return false;
        }
        ShardDbQueries.AddLogChar(_services.Db, nCharID, (int)LoginInfo.JID, character.Name, 1, (int)LoginInfo.Dw018);
        Characters.Add(character);
        return true;
    }

    /// <summary>CUser::FindCharacterByName (0x42a2f0): null for an empty name.</summary>
    public Character? FindCharacterByName(string? name)
    {
        if (string.IsNullOrEmpty(name))
            return null;
        foreach (Character character in Characters)
        {
            if (ShardText.NamesEqual(character.Name, name))
                return character;
        }
        return null;
    }

    /// <summary>CUser::WriteCharList (0x42a3c0): the count and every character's lobby entry.</summary>
    public void WriteCharList(Msg msg)
    {
        msg.WriteByte((byte)CharCount);
        foreach (Character character in Characters)
            character.WriteLobbyInfo(msg);
    }

    /// <summary>CUser::RemoveCharacterByID (0x42a460): the removed (deleted) character's name; null when not found.</summary>
    public string? RemoveCharacterByID(uint dwCharID)
    {
        int nIndex = Characters.FindIndex(c => c.CharID == dwCharID);
        if (nIndex < 0)
            return null;
        Character character = Characters[nIndex];
        if (!character.IsDeleted)
            Diagnostics.AssertFail("CUser::RemoveCharacterByID: not deleted");
        string name = character.Name;
        character.ReleaseDBRecords();
        Characters.RemoveAt(nIndex);
        return name;
    }

    /// <summary>CUser::CancelCharDeletion (0x42a560).</summary>
    public void CancelCharDeletion(uint dwCharID)
    {
        foreach (Character character in Characters)
        {
            if (character.CharID != dwCharID)
                continue;
            if (!character.IsDeleted)
                Diagnostics.AssertFail("CUser::CancelCharDeletion: not deleted");
            character.SetDeleteState(0);
            return;
        }
    }

    /// <summary>CUser::ReleaseAllCharacters (0x42a5d0).</summary>
    public void ReleaseAllCharacters()
    {
        foreach (Character character in Characters)
            character.ReleaseDBRecords();
        Characters.Clear();
    }

    /// <summary>
    /// CUser::DeleteCharTemporal (0x42a6a0): _DeleteCharTemporal (shard DB connection 0); a
    /// result of 0 or less fails. The character is marked deleted and logged (event 2).
    /// </summary>
    public bool DeleteCharTemporal(string name)
    {
        Character? character = FindCharacterByName(name);
        if (character == null || character.IsDeleted)
            return false;
        string sql = $"{{?=CALL _DeleteCharTemporal ({(int)LoginInfo.JID}, {character.Record!.CharID})}}";
        if ((Database.ExecDirectWithReturnValue(_services.Db.Session, 0, sql, true, false, out long nValue) & ~1) != 0)
            return false;
        int nResult = (int)nValue;
        if (nResult <= 0)
        {
            Log.Printf(LogFlags.FatalToFile, $"Failed to DELETE CHARACTER TEMPORARY [JID: {LoginInfo.JID}, CharID: {character.Record.CharID}, ErrorCode: {nResult}]");
            return false;
        }
        ShardDbQueries.AddLogChar(_services.Db, character.Record.CharID, (int)LoginInfo.JID, character.Name, 2, (int)LoginInfo.Dw018);
        character.SetDeleteState(1);
        return true;
    }

    /// <summary>
    /// CUser::SelectCharacter (0x42a7d0): the character of the 0x7802 enter (mode 1: the name,
    /// guild, camp and position of the character) or the context of a world switch (modes 2, 3:
    /// read from <paramref name="extra"/>); the context is appended to <paramref name="extra"/>
    /// and the game server of its region bound. The characters are released on success.
    /// </summary>
    public bool SelectCharacter(string? name, Msg extra, byte byMode, out ushort wResult)
    {
        wResult = ShardResults.Ok;
        ReferenceData refData = _services.RefData;
        if (byMode == 1)
        {
            Character? character = FindCharacterByName(name);
            if (character == null)
            {
                wResult = ShardResults.SelectNoCharacter;
                return false;
            }
            // A character or a guild renamed by a shard integration ('@') has to be renamed first.
            if (ShardText.ContainsAtSign(character.Name))
            {
                wResult = ShardResults.SelectNoCharacter;
                return false;
            }
            InstancePC rec = character.Record!;
            Guilds.Guild? guild = _services.Guilds.FindGuildT((uint)rec.GuildID);
            if (guild != null && guild.IsMemberMaster((uint)rec.CharID))
            {
                string guildName = string.Empty;
                guild.GetName(ref guildName);
                if (ShardText.ContainsAtSign(guildName))
                {
                    wResult = ShardResults.SelectNoCharacter;
                    return false;
                }
            }
            RefObjID = (uint)rec.RefObjID;
            RefObjCommon? refObj = refData.FindRefObj(rec.RefObjID);
            if (refObj == null)
                Diagnostics.AssertFail("CUser::SelectCharacter: no RefObj");
            Country = refObj?.Country ?? 0;
            if (LoginInfo.GameServerSession != 0)
                Diagnostics.AssertFail("CUser::SelectCharacter: game server bound");
            if (LoginInfo.CharName.Length != 0)
                Diagnostics.AssertFail("CUser::SelectCharacter: name set");
            LoginInfo.CharID = (uint)rec.CharID;
            LoginInfo.CharName = character.Name;
            GuildID = (uint)rec.GuildID;
            TrainingCampID = character.GetTrainingCampID();
            GameWorld.Reset();
            GameWorld.WorldID = 1;
            GameWorld.LayerID = 1;
            GameWorld.RegionID = (ushort)rec.LatestRegion;
            GameWorld.X = rec.PosX;
            GameWorld.Y = rec.PosY;
            GameWorld.Z = rec.PosZ;
            ushort wWorldID = (ushort)rec.WorldID;
            // The world row is used without a check in the original (a missing row crashes it);
            // here a missing row counts as Type 0.
            RefGameWorld? world = refData.FindGameWorld(wWorldID);
            if (world == null)
                Diagnostics.AssertFail("CUser::SelectCharacter: no world row");
            if (world == null || world.Type == 0)
            {
                GameWorld.WorldID = (ushort)rec.WorldID;
                GameWorld.LayerID = 1;
            }
            else if (character.WorldPos != null && _services.GameWorlds.IsCharInLayer(character.WorldPos))
            {
                GameWorld.SetFromCharPos(character.WorldPos);
            }
        }
        else if (byMode is 2 or 3)
        {
            GameWorld.Read(extra);
        }
        else
        {
            Diagnostics.AssertFail("CUser::SelectCharacter: mode");
            return false;
        }
        GameWorld.Write(extra);

        RefRegion? region = refData.FindRegion(GameWorld.RegionID);
        if (region == null || region.AssocServer == 0)
        {
            Log.Printf(LogFlags.Warning, $"REGION[{GameWorld.RegionID}] has NO managing GAMESERVER!!!");
            wResult = ShardResults.SelectNoServer;
            return false;
        }
        ushort wServerID = _services.Main.GameServers.GetIdByIndex((byte)region.AssocServer);
        if (wServerID == 0xFFFF)
        {
            Log.Printf(LogFlags.FatalToFile, $"Index[{region.AssocServer}] GameServer is not set.. RegionID[{GameWorld.RegionID}]");
            wResult = ShardResults.SelectServer;
            return false;
        }
        if (!LoginInfo.BindServerBody(wServerID, ShardMainProcess.GetBodySession))
        {
            Log.Printf(LogFlags.Fatal, "Failed to set UserContext Assoc-ServerID!!");
            wResult = ShardResults.SelectServer;
            return false;
        }
        ReleaseAllCharacters();
        return true;
    }
}
