using System.Globalization;
using System.Text;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Items;

public partial class InventoryItem
{
    /// <summary>The parts of <see cref="GetText"/>.</summary>
    [Flags]
    public enum TextParts : byte
    {
        /// <summary>"[ObjName128]".</summary>
        Name = 1,
        /// <summary>"[DBID: .., RefID: ..]".</summary>
        IDs = 2,
        /// <summary>The amount, count, durability or COS.</summary>
        Count = 4,
        /// <summary>The gender, plus, variance and magic parameters of equipment (the values of a 3/3/14/2 item).</summary>
        Detail = 8,
    }

    /// <summary>
    /// CGItem::GetText (sub_4909F0): the item log text of the parts <paramref name="parts"/>,
    /// joined without separator; empty without a reference object.
    /// </summary>
    public string GetText(ReferenceData refData, TextParts parts)
    {
        RefObjItem? r = RefItem;
        if (Record.RefObj == null)
            return string.Empty;
        CultureInfo ci = CultureInfo.InvariantCulture;
        StringBuilder sb = new();
        if ((parts & TextParts.Name) != 0)
            sb.Append('[').Append(Record.RefObj.ObjName128).Append(']');
        if ((parts & TextParts.IDs) != 0)
            sb.Append(ci, $"[DBID: {Record.ID64}, RefID: {Record.RefItemID}]");
        if ((parts & TextParts.Count) != 0)
        {
            if (IsExpendable)
            {
                if (IsGold)
                    sb.Append(ci, $" [Amount: {Record.Data}]");
                else
                    sb.Append(ci, $" [Count:{Record.Data}]");
            }
            else if (IsEquip)
                sb.Append(ci, $" [Dur: {Record.Data}/{Stats?.MaxDurability ?? 0}]");
            else if (this is CosSummonerItem)
                sb.Append(ci, $" [Assigned COS: {Record.Data}]");
            else
                sb.Append(" [?]");
        }

        if (IsEquip && (parts & TextParts.Detail) != 0)
        {
            byte? byGender = r?.ReqGender;
            if (byGender == 1)
                sb.Append("[M] ");
            else if (byGender == 0)
                sb.Append("[F] ");
            byte byOptLevel = GetOptLevel(refData, true, 0);
            if (byOptLevel != 0)
                sb.Append(ci, $"[Opt: +{byOptLevel}] ");
            if (Record.Variance != 0)
                sb.Append(ci, $"[Var: {Record.Variance}] ");
            if (Record.MagParamNum != 0)
                sb.Append(ItemMagicText.Build(Record, refData, bGetText: true));
        }
        else if (RefTypeID.Is(TypeID, 0, 3, 3, 14, 2) && (parts & TextParts.Detail) != 0)
        {
            // The two first parameters as DWORDs, the others as 64-bit values (",%I64d" in the C++ source).
            byte byNum = Record.MagParamNum;
            sb.Append(ci, $"^^{unchecked((int)(uint)Record.GetMagParam(0))}^^");
            sb.Append(ci, $" ^^{unchecked((int)(uint)Record.GetMagParam(1))}^^");
            for (int i = 2; i < byNum; ++i)
                sb.Append(ci, $",{Record.GetMagParam(i)}");
        }
        return sb.ToString();
    }
}
