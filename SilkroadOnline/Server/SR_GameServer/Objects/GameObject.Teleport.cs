using JmxVsro.GameServer.World.Siege;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Objects;

/// <summary>
/// The custom teleport capability of an object (CGObj slots 77 / 295 / 296, the spawn description
/// +0xDC) and the fortress of an NPC or structure (CGObj +m_dwFortressID, GObj.cpp: InitFortressID,
/// GetFortressTaxRate, GetFortressTax, AddFortressTax).
/// </summary>
public abstract partial class GameObject
{
    /// <summary>The interaction of a custom teleport (28).</summary>
    public const byte InteractionCustomTeleport = 0x1C;

    /// <summary>+0DC m_SpawnInfo: the description of the custom teleport (slot 227 writes it).</summary>
    public SpawnInfo SpawnInfo { get; } = new();

    /// <summary>m_dwFortressID: the fortress of an NPC or structure (AssocFile1_128 names it), 0 without one.</summary>
    public uint FortressID { get; private set; }

    /// <summary>CGObj::HasFortressID: the object belongs to a fortress.</summary>
    public bool HasFortressID => FortressID != 0;

    /// <summary>
    /// sub_486140 (CGObj::InitFortressID): a plain NPC or a structure whose AssocFile[3] is not
    /// "xxx" (the case ignored) takes the FortressID of that code name
    /// (CReferenceData::FindFortressID). Always true (the original asserts without a reference object).
    /// </summary>
    protected bool InitFortressID(ReferenceData refData)
    {
        if (Ref == null)
        {
            Util.Diagnostics.AssertFail("CGObj::InitFortressID: no reference object");
            return false;
        }
        if (IsNpcNpc || IsStruct)
        {
            string strName = Ref.AssocFile.Count > 3 ? Ref.AssocFile[3] : string.Empty;
            if (!string.Equals(strName, "xxx", StringComparison.OrdinalIgnoreCase))
                FortressID = SiegeFortressManager.FindFortressID(refData, strName);
        }
        return true;
    }

    /// <summary>
    /// CGObj::GetFortressTaxRate (0x4862A0): the TaxRatio of the fortress's record; a positive rate
    /// is 0 for the owner guild and the guilds of its alliance. 0 without a fortress.
    /// </summary>
    public ushort GetFortressTaxRate(Game game, uint dwGuildID)
    {
        if (FortressID == 0)
            return 0;
        ushort wRate = 0;
        if (game.Siege.FindFortress(FortressID) is { } fortress)
        {
            if (fortress.Record == null)
                Util.Diagnostics.AssertFail("CGObj::GetFortressTaxRate: no record");
            wRate = fortress.TaxRatio;
            if (unchecked((short)wRate) > 0)
            {
                if (fortress.GetOwnerGuild(game) is { } owner && dwGuildID == owner.GetID())
                    wRate = 0;
                else if (fortress.IsAllianceGuild(game, dwGuildID))
                    wRate = 0;
            }
        }
        return wRate;
    }

    /// <summary>CGObj::GetFortressTax (0x486390): the rate (as a signed WORD) / 100 of the amount.</summary>
    public long GetFortressTax(Game game, uint dwGuildID, long nAmount)
    {
        short nRate = unchecked((short)GetFortressTaxRate(game, dwGuildID));
        return (long)(nRate / 100.0 * nAmount);
    }

    /// <summary>CGObj::AddFortressTax (0x486330): a positive amount goes to the fortress's tax income, then Save(0).</summary>
    public void AddFortressTax(Game game, long nAmount)
    {
        if (nAmount <= 0 || FortressID == 0)
            return;
        if (game.Siege.FindFortress(FortressID) is not { } fortress)
            return;
        fortress.AddTaxIncome(nAmount);
        fortress.Save(game, 0);
    }

    /// <summary>
    /// CGObj::vf77 (0x4863C0, AttachCustomTeleportCapability): only structures and plain NPCs take a
    /// (valid) description; it adds the interaction 28 and calls slot 295. 1 when attached, else 0.
    /// </summary>
    public int AttachCustomTeleport(SpawnInfo info)
    {
        if (!IsStruct && !IsNpcNpc)
            return 0;
        if (!SpawnInfo.Assign(info))
            return 0;
        if (!HasInteraction(InteractionCustomTeleport))
            AddInteraction(InteractionCustomTeleport);
        OnCustomTeleportChanged();
        return 1;
    }

    /// <summary>CGObj::vf296 (0x486430, DetachCustomTeleportCapability): a set description and the interaction 28 go, then slot 295.</summary>
    public void DetachCustomTeleport()
    {
        if (!SpawnInfo.IsSet)
            return;
        SpawnInfo.Reset();
        RemoveInteraction(InteractionCustomTeleport);
        OnCustomTeleportChanged();
    }

    /// <summary>CGObj::vf295 (OnCustomTeleportChanged): nothing in the base.</summary>
    protected virtual void OnCustomTeleportChanged()
    {
    }

    /// <summary>
    /// CGObj::vf227 (0x484F70, WriteAvailableInteractions) of an object that is not a character (a
    /// structure): the count of the interactions as a BYTE, the kinds, then the spawn description
    /// with interaction 28.
    /// </summary>
    public void WriteObjectInteractions(Msg msg)
    {
        msg.WriteByte(unchecked((byte)Interactions.Count));
        foreach (byte byKind in Interactions)
            msg.WriteByte(byKind);
        if (HasInteraction(InteractionCustomTeleport))
            SpawnInfo.Write(msg);
    }
}
