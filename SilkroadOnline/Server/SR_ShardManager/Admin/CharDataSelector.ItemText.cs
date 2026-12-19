using System.Text;
using OpenVSRO.ServerCommon.Records;
using OpenVSRO.ServerCommon.Reference;

namespace OpenVSRO.ShardManager.Admin;

/// <summary>The console text of an equipment item (Item_FormatDescription 0x469240).</summary>
public sealed partial class CharDataSelectorQuery
{
    /// <summary>The descriptor of a magic option ID and its MLevel (RefData_FindMagicOption); null for an unknown option.</summary>
    public delegate RefMagicOptFunc? MagicOptionFinder(ushort wID, out uint dwMLevel);

    // The "<name> +<value>" options by the Param1 code of the _RefMagicOpt rows ({0}: the value).
    private static readonly Dictionary<uint, string> s_magicOptionText = new()
    {
        [0x6572] = "er +{0}%",
        [0x6275] = "anti-burn +{0}%",
        [0x6573] = "anti-eshock +{0}%",
        [0x667A] = "anti-frostbite +{0}%",
        [0x6870] = "hp +{0}",
        [0x6872] = "hr +{0}%",
        [0x7A62] = "anti-zombie +{0}%",
        [0x6D70] = "mp +{0}",
        [0x7073] = "anti-toxin +{0}%",
        [0x627269] = "block rate +{0}",
        [0x6D7061] = "Ava mp +{0}",
        [0x687061] = "Ava hp +{0}",
        [0x637269] = "critical +{0}",
        [0x657261] = "Ava er +{0}%",
        [0x687261] = "Ava hr +{0}%",
        [0x61737472] = "astr +{0}",
        [0x64617261] = "Ava dara +{0}%",
        [0x6D707267] = "Ava mprg +{0}%",
        [0x68706D70] = "regen hpmp +{0}%",
        [0x64757275] = "duru +{0}%",
        [0x64727561] = "Ava daru +{0}%",
        [0x64757261] = "flaw -{0}%",
        [0x6576626C] = "evbl +{0}%",
        [0x65766372] = "evcr +{0}%",
        [0x696E7461] = "Ava int +{0}",
        [0x68707267] = "Ava hprg +{0}%",
        [0x6D646961] = "Ava mdia +{0}%",
        [0x72666569] = "resist fear +{0}%",
        [0x72646969] = "resist disease +{0}%",
        [0x72637369] = "resist csmp +{0}%",
        [0x72737469] = "resist stun +{0}%",
        [0x72736C69] = "resist sleep +{0}%",
        [0x73747261] = "Ava str +{0}",
    };

    private const uint MagicOptionStr = 0x737472;
    private const uint MagicOptionInt = 0x696E74;
    private const uint MagicOptionUnreparable = 0x6E726570;
    private const uint MagicOptionReinforce = 0x7265696E;
    private const uint MagicOptionBlessApe = 0x617065;
    private const uint MagicOptionBlessAtha = 0x61746861;
    private const uint MagicOptionBlessRep = 0x726570;
    private const uint MagicOptionBlessLuck = 0x6C75636B;
    private const uint MagicOptionBlessSolid = 0x736F6C69;

    /// <summary>
    /// The DWORD at +0x10 of a descriptor (Param3 of a range; the value of a single value; 0 for
    /// the six values, whose +0x10 is a vector pointer in the original).
    /// </summary>
    private static uint DescDword10(RefMagicOptFunc desc) => desc switch
    {
        RefMagicOptSingleRange range => range.Min,
        RefMagicOptSingleValue value => value.Value,
        _ => 0,
    };

    /// <summary>The DWORD at +0x14 of a descriptor (Param4 of a range; 0 for the others, which the original reads past or into a vector).</summary>
    private static uint DescDword14(RefMagicOptFunc desc) => desc is RefMagicOptSingleRange range ? range.Max : 0;

    /// <summary>FormatBless: the bless options (rate from +0x14 of the descriptor).</summary>
    private static string FormatBless(RefMagicOptFunc desc, int nValue)
    {
        int nRate = (int)DescDword14(desc);
        return desc.Code switch
        {
            MagicOptionBlessAtha => $"atha({nRate}%): {nValue}",
            MagicOptionBlessApe => $"ape({nRate}%): {nValue}",
            MagicOptionBlessRep => $"rep: {nValue - 1}",
            MagicOptionBlessLuck => $"luck({nRate}%): {nValue}",
            MagicOptionBlessSolid => $"solid({nRate}%): {nValue}",
            _ => $"unknown bless[{(int)desc.Code}]",
        };
    }

    /// <summary>
    /// FormatMagicOption: the text of one magic option (descriptor, MLevel, value); empty for an
    /// unknown option or code.
    /// </summary>
    public static string FormatMagicOption(RefMagicOptFunc? desc, uint dwMLevel, int nValue)
    {
        if (desc == null)
            return string.Empty;
        uint dwCode = desc.Code;
        if (s_magicOptionText.TryGetValue(dwCode, out string? format))
            return string.Format(format, nValue);
        switch (dwCode)
        {
            case MagicOptionStr:
                // Without a value the magic level is shown.
                return $"str +{(nValue != 0 ? nValue : (int)dwMLevel)}";
            case MagicOptionInt:
                return $"int +{(nValue != 0 ? nValue : (int)dwMLevel)}";
            case MagicOptionUnreparable:
                return "unreparable";
            case MagicOptionReinforce:
                return $"reinforce +{(int)DescDword10(desc)}%";
            case MagicOptionBlessApe:
            case MagicOptionBlessAtha:
            case MagicOptionBlessRep:
            case MagicOptionBlessLuck:
            case MagicOptionBlessSolid:
                return FormatBless(desc, nValue);
            default:
                return string.Empty;
        }
    }

    /// <summary>Item_FormatDescription (0x469240) with the reference data of the shard.</summary>
    public static string FormatItemDescription(InstanceItem item, ReferenceData refData) =>
        FormatItemDescription(item, refData.FindRefObj(item.RefItemID),
            (ushort wID, out uint dwMLevel) => refData.MagicOpt.FindMagicOption(wID, out dwMLevel));

    /// <summary>
    /// Item_FormatDescription (0x469240): the console text of an equipment item (item, TID2 1;
    /// else empty): "[M] " / "[F] " by ReqGender, "[OptLvl: +n] ", "[Var: n] " and the magic
    /// options "[a, b, ...]" (a parameter: low WORD the option ID, high DWORD the value).
    /// </summary>
    public static string FormatItemDescription(InstanceItem item, RefObjCommon? obj, MagicOptionFinder findMagicOption)
    {
        if (obj == null || !RefTypeID.Is(obj.TypeID, 0, 3, 1))
            return string.Empty;

        StringBuilder sb = new();
        byte byGender = obj is RefObjItem refItem ? refItem.ReqGender : (byte)0xFF;
        if (byGender == 1)
            sb.Append("[M] ");
        else if (byGender == 0)
            sb.Append("[F] ");
        if (item.OptLevel != 0)
            sb.Append($"[OptLvl: +{item.OptLevel}] ");
        if (item.Variance != 0)
            sb.Append($"[Var: {item.Variance}] ");
        if (item.MagParamNum != 0)
        {
            StringBuilder magic = new("[");
            for (int i = 0; i < item.MagParamNum && i < InstanceItem.MagParamCount; ++i)
            {
                long qwParam = item.GetMagParam(i);
                RefMagicOptFunc? desc = findMagicOption((ushort)qwParam, out uint dwMLevel);
                string text = FormatMagicOption(desc, dwMLevel, (int)(qwParam >> 32));
                if (text.Length == 0)
                    continue;
                if (magic.Length > 1)
                    magic.Append(", ");
                magic.Append(text);
            }
            magic.Append(']');
            sb.Append(magic);
        }
        return sb.ToString();
    }
}
