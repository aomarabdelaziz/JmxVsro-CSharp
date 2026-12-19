using OpenVSRO.BSLib.DB;
using OpenVSRO.ServerCommon.Db;
using OpenVSRO.ServerCommon.Util;

namespace OpenVSRO.ServerCommon.Reference;

// Slot 0x37 (_RefCharGen): RefDataObj.cpp.
public sealed partial class ReferenceData
{
    /// <summary>m_RefCharGen (CReferenceData+0x2C, slot 0x37): the objects of new characters.</summary>
    public RefCharGen CharGen { get; }

    /// <summary>CRefInstanceGenerator::BuildRefCharGenData (0x4cf0f0, slot 0x37): every row through CRefCharGen::ReadRow.</summary>
    private bool BuildRefCharGenData(RefTableEntry table)
    {
        if (table.Rows.Count == 0)
            return false;
        foreach (DBRecord record in table.Rows)
        {
            RefRowReader row = new(record);
            if (!CharGen.ReadRow(ref row))
            {
                ServerCommonDiagnostics.AssertFail("BuildRefCharGenData");
                return false;
            }
        }
        return true;
    }
}
