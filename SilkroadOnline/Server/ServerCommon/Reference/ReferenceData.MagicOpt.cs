using OpenVSRO.ServerCommon.Db;
using OpenVSRO.ServerCommon.Util;

namespace OpenVSRO.ServerCommon.Reference;

// Slots 7 (_RefMagicOpt) and 8 (_RefMagicOptAssign): ReferenceData.cpp.
public sealed partial class ReferenceData
{
    /// <summary>m_MagicOpt (CReferenceData+0x268): the magic option tables.</summary>
    public RefMagicOptTables MagicOpt { get; } = new();

    /// <summary>
    /// CRefInstanceGenerator::BuildMagicOpt (slot 7): a table of fewer than 0x44 rows is an old one
    /// (message box + fatal log) and fails the build; else RefMagicOptTables::BuildMagicOptTable.
    /// </summary>
    private bool BuildMagicOpt(RefTableEntry table)
    {
        if (table.Rows.Count < 0x44)
        {
            ServerCommonDiagnostics.MessageBox("ssiba crazy DOWOOL copy newest magic option table!!!!");
            ServerCommonDiagnostics.LogPrintf(0x2000000, "ssiba crazy DOWOOL copy newest magic option table!!!!");
            return false;
        }
        MagicOpt.BuildMagicOptTable(table.Rows, this);
        return true;
    }

    /// <summary>CRefInstanceGenerator::BuildMagicOptAssign (slot 8; not registered by the shard manager): always true.</summary>
    private bool BuildMagicOptAssign(RefTableEntry table)
    {
        MagicOpt.BuildMagicOptAssignTables(table.Rows);
        return true;
    }
}
