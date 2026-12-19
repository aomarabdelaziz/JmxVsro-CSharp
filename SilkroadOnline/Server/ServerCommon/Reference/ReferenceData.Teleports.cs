using OpenVSRO.BSLib.DB;
using OpenVSRO.ServerCommon.Db;
using OpenVSRO.ServerCommon.Util;

namespace OpenVSRO.ServerCommon.Reference;

// Slots 0x12 (_RefTeleport) and 0x13 (_RefTeleLink): RefDataTeleport.cpp.
public sealed partial class ReferenceData
{
    private readonly Dictionary<uint, RefTeleport> _teleports = [];
    private readonly SortedDictionary<string, RefTeleport> _teleportsByCodeName = new(StringComparer.Ordinal);

    /// <summary>m_mapTeleport (slot 0x12): the teleports in service by ID.</summary>
    public IReadOnlyDictionary<uint, RefTeleport> Teleports => _teleports;

    /// <summary>m_mapTeleportByCodeName: the teleports by CodeName128 (case-sensitive).</summary>
    public IReadOnlyDictionary<string, RefTeleport> TeleportsByCodeName => _teleportsByCodeName;

    /// <summary>The teleport of an ID, null when unknown.</summary>
    public RefTeleport? FindTeleport(uint dwID) => _teleports.GetValueOrDefault(dwID);

    /// <summary>CReferenceData::FindTeleportByCodeName (GS 0x6BF080): null when unknown.</summary>
    public RefTeleport? FindTeleportByCodeName(string strCodeName) => _teleportsByCodeName.GetValueOrDefault(strCodeName);

    /// <summary>
    /// RefData_BuildRefTeleport (0x4cf1f0, slot 0x12): the teleports by ID (RefData_AddRowRefTeleport
    /// 0x4d22a0: out of service dropped, a duplicate fails), then IndexTeleportByCodeName.
    /// </summary>
    private bool BuildTeleport(RefTableEntry table)
    {
        bool bResult = BuildLoaded(table, record =>
        {
            RefTeleport teleport = new();
            RefRowReader row = new(record);
            uint dwKey = teleport.Read(ref row, this);
            if (dwKey == 0)
                return true;
            if (_teleports.ContainsKey(dwKey))
            {
                ServerCommonDiagnostics.AssertFail("RefData_AddRowRefTeleport duplicate " + dwKey);
                return false;
            }
            _teleports.Add(dwKey, teleport);
            return true;
        });
        if (!bResult)
            return false;
        IndexTeleportByCodeName();
        return true;
    }

    /// <summary>
    /// CRefInstanceGenerator::IndexTeleportByCodeName (0x4ada10): in ID order; a code name that is
    /// already there asserts and keeps the first.
    /// </summary>
    private void IndexTeleportByCodeName()
    {
        List<uint> keys = [.. _teleports.Keys];
        keys.Sort();
        foreach (uint dwID in keys)
        {
            RefTeleport teleport = _teleports[dwID];
            if (!_teleportsByCodeName.TryAdd(teleport.CodeName128, teleport))
            {
                ServerCommonDiagnostics.AssertFail(
                    "RefInstanceGenerator.cpp(2526): m_RefTeleportByCodeName.end() == m_RefTeleportByCodeName.find(pRefTeleport->m_strCodeName)");
            }
        }
    }

    /// <summary>
    /// RefData_BuildRefTeleLink (0x4cf260, slot 0x13; CRefInstanceGenerator::LoadTeleLink 0x4a41f0):
    /// every link in service is added to its owner teleport; an unknown owner asserts, is logged and
    /// the link dropped.
    /// </summary>
    private bool BuildTeleLink(RefTableEntry table) => BuildLoaded(table, LoadTeleLink);

    private bool LoadTeleLink(DBRecord record)
    {
        RefTeleLink link = new();
        RefRowReader row = new(record);
        uint dwOwnerTeleport = link.Read(ref row, this);
        if (dwOwnerTeleport == 0)
            return true;
        RefTeleport? teleport = FindTeleport(dwOwnerTeleport);
        if (teleport == null)
        {
            ServerCommonDiagnostics.AssertFail("LoadTeleLink unknown owner " + dwOwnerTeleport);
            ServerCommonDiagnostics.LogPrintf(0x2000000, $"TeleLink of an unknown owner teleport [{dwOwnerTeleport}]");
            return true;
        }
        teleport.AddLink(link);
        return true;
    }
}
