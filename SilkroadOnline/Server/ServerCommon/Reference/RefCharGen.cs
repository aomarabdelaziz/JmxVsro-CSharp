using OpenVSRO.ServerCommon.Util;

namespace OpenVSRO.ServerCommon.Reference;

/// <summary>
/// CRefCharGen (_RefCharGen, vftable 0x78d29c; slot 0x37): the objects a new character may be
/// created with, per race (3) and gender (2), and the set of every object of the table.
/// </summary>
public sealed class RefCharGen
{
    /// <summary>One gender of a race (CRefCharGenGender).</summary>
    public sealed class Gender
    {
        internal readonly List<uint> CharObjIDList = [];
        internal readonly List<uint> ItemObjIDList = [];

        /// <summary>vecCharObjID: the player characters.</summary>
        public IReadOnlyList<uint> CharObjIDs => CharObjIDList;
        /// <summary>vecItemObjID: the items.</summary>
        public IReadOnlyList<uint> ItemObjIDs => ItemObjIDList;
    }

    /// <summary>One race (CRefCharGenRace): two genders.</summary>
    public sealed class Race
    {
        internal readonly Gender[] GenderArray = [new Gender(), new Gender()];

        /// <summary>vecGender.</summary>
        public IReadOnlyList<Gender> Genders => GenderArray;
    }

    private readonly ReferenceData _data;
    private readonly Race[] _races = [new Race(), new Race(), new Race()];
    private readonly HashSet<int> _objIDs = [];

    internal RefCharGen(ReferenceData data) => _data = data;

    /// <summary>m_vecRace: the three races.</summary>
    public IReadOnlyList<Race> Races => _races;

    /// <summary>m_setObjID: every object of the table.</summary>
    public IReadOnlySet<int> ObjIDs => _objIDs;

    /// <summary>CRefCharGen::AddItemToRaceList (0x48d670): a character or an equipment item; anything else or a duplicate asserts.</summary>
    private void AddItemToRaceList(Gender gender, int nRefObjID)
    {
        RefObjCommon? obj = _data.FindRefObj(nRefObjID);
        if (obj == null)
        {
            ServerCommonDiagnostics.AssertFail("CRefCharGen::AddItemToRaceList unknown " + nRefObjID);
            return;
        }
        ushort w = obj.TypeID;
        List<uint>? list = null;
        if ((w & 2) != 0)
        {
            if ((w & 0x1C) == 4)
                list = gender.CharObjIDList;
        }
        else if ((w & 0x1C) == 0xC && (w & 0x60) == 0x20)
        {
            list = gender.ItemObjIDList;
        }
        if (list == null || list.Contains((uint)nRefObjID))
        {
            ServerCommonDiagnostics.AssertFail("CRefCharGen::AddItemToRaceList " + nRefObjID);
            return;
        }
        list.Add((uint)nRefObjID);
    }

    /// <summary>CRefCharGen::AddItemByRace (0x48e900): gender 0 / 1, or 2 for both; another asserts.</summary>
    private void AddItemByRace(byte btGender, Race race, int nRefObjID)
    {
        if (btGender < 2)
        {
            AddItemToRaceList(race.GenderArray[btGender], nRefObjID);
        }
        else if (btGender == 2)
        {
            for (int i = 0; i < race.GenderArray.Length; ++i)
                AddItemToRaceList(race.GenderArray[i], nRefObjID);
        }
        else
        {
            ServerCommonDiagnostics.AssertFail("CRefCharGen::AddItemByRace gender " + btGender);
        }
    }

    /// <summary>
    /// CRefCharGen::AddEntry (0x48d790): the object into the lists of its race (Country 0..2, 3 for
    /// all) and gender; an unknown object is logged and skipped.
    /// </summary>
    private void AddEntry(int nRefObjID)
    {
        RefObjCommon? obj = _data.FindRefObj(nRefObjID);
        if (obj == null)
        {
            ServerCommonDiagnostics.LogPrintf(0x2000001,
                $"[CRefCharGen::AddEntry] There is no Refobj like this or Service is 0 (ObjID : {nRefObjID})");
            return;
        }
        ushort w = obj.TypeID;
        byte btCountry = obj.Country;
        byte btGender = 0xFF;
        // GS 0x6A29A0 / SM 0x48d790: an object that is neither a player character nor a gendered
        // item asserts twice; a gender of 0xFF once.
        bool bKnown = false;
        if ((w & 2) != 0)
        {
            if ((w & 0x1C) == 4)
            {
                btGender = (obj as RefObjChar)?.CharGender ?? 0;
                bKnown = true;
            }
        }
        else if ((w & 0x1C) == 0xC && (w & 0x60) == 0x20)
        {
            btGender = (obj as RefObjItem)?.ReqGender ?? 0;
            bKnown = true;
        }
        if (!bKnown)
            ServerCommonDiagnostics.AssertFail("CRefCharGen::AddEntry type " + nRefObjID);
        if (!bKnown || btGender == 0xFF)
            ServerCommonDiagnostics.AssertFail("CRefCharGen::AddEntry gender " + nRefObjID);
        if (btCountry < 3)
        {
            AddItemByRace(btGender, _races[btCountry], nRefObjID);
        }
        else if (btCountry == 3)
        {
            for (int i = 0; i < 3; ++i)
                AddItemByRace(btGender, _races[i], nRefObjID);
        }
        _objIDs.Add(nRefObjID);
    }

    /// <summary>CRefCharGen::ReadRow (0x4a4190): Service, RefObjID; always true.</summary>
    internal bool ReadRow(ref RefRowReader row)
    {
        uint dwService = row.ReadUInt32();
        int nRefObjID = row.ReadInt32();
        if (dwService != 0)
            AddEntry(nRefObjID);
        return true;
    }

    /// <summary>CRefCharGen::IsAllowedItem (0x48d990): the item is in the table and fits race and gender.</summary>
    public bool IsAllowedItem(int nItemID, byte btRace, byte btGender)
    {
        if (!_objIDs.Contains(nItemID))
            return false;
        RefObjCommon? obj = _data.FindRefObj(nItemID);
        if (obj == null || !RefTypeID.Is(obj.TypeID, 0, 3, 1))
        {
            ServerCommonDiagnostics.AssertFail("CRefCharGen::IsAllowedItem " + nItemID);
            return false;
        }
        if (obj.Country != btRace && obj.Country != 3)
            return false;
        byte btReqGender = (obj as RefObjItem)?.ReqGender ?? 0;
        return btReqGender == btGender || btReqGender == 2;
    }

    /// <summary>
    /// CRefCharGen::ValidateNewCharacter (0x48d8d0): a player character (1/1/1) and up to 4 start
    /// items (0 for none) that the table allows for its race and gender.
    /// </summary>
    public bool ValidateNewCharacter(int nRefObjID, ReadOnlySpan<int> anItemID)
    {
        if (nRefObjID == 0)
            return false;
        RefObjCommon? obj = _data.FindRefObj(nRefObjID);
        if (obj == null || !RefTypeID.Is(obj.TypeID, 1, 1, 1))
            return false;
        byte btRace = obj.Country;
        byte btGender = (obj as RefObjChar)?.CharGender ?? 0;
        for (int i = 0; i < 4 && i < anItemID.Length; ++i)
        {
            if (anItemID[i] != 0 && !IsAllowedItem(anItemID[i], btRace, btGender))
                return false;
        }
        return true;
    }
}
