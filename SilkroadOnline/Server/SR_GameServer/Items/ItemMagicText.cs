using System.Globalization;
using System.Text;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Items;

/// <summary>
/// The texts of the magic parameters of an item (the ITEM_MAGTEXT tables and MagText_Build of
/// GItem.cpp): the item log text (CGItem::GetText, sub_4909F0) and the bless text (sub_491BD0).
/// </summary>
public static class ItemMagicText
{
    /// <summary>What a text's %d values are (MAGTEXT_*).</summary>
    private enum Arg : byte
    {
        /// <summary>The parameter's value.</summary>
        Value,
        /// <summary>The value - 1.</summary>
        ValueMinus1,
        /// <summary>The value, or the option's MLevel when it is 0.</summary>
        ValueOrMLevel,
        /// <summary>The descriptor's DWORD +0x10.</summary>
        Desc10,
        /// <summary>The descriptor's DWORD +0x14, then the value.</summary>
        Desc14Value,
        /// <summary>No value.</summary>
        None,
    }

    /// <summary>One entry: the format is .NET composite ({0}, {1}) for the original's %d.</summary>
    private readonly record struct Entry(string Format, Arg Arg);

    /// <summary>s_aGetText (sub_4909F0).</summary>
    private static readonly Dictionary<uint, Entry> s_getText = new()
    {
        [0x7265696E] = new("reinforce +{0}%", Arg.Desc10),          // 'rein'
        [0x73747261] = new("AVT str +{0}", Arg.Value),              // 'stra'
        [0x7374726A] = new("3job str +{0}", Arg.Value),             // 'strj'
        [0x6E726570] = new("unreparable", Arg.None),                // 'nrep'
        [0x6D707267] = new("AVT mprg +{0}%", Arg.Value),            // 'mprg'
        [0x6D646961] = new("AVT mdia +{0}%", Arg.Value),            // 'mdia'
        [0x696E746A] = new("3job int +{0}", Arg.Value),             // 'intj'
        [0x6C756361] = new("AVT luck +{0}%", Arg.Value),            // 'luca'
        [0x696E7461] = new("AVT int +{0}", Arg.Value),              // 'inta'
        [0x68707267] = new("AVT hprg +{0}%", Arg.Value),            // 'hprg'
        [0x64727561] = new("AVT drua +{0}%", Arg.Value),            // 'drua'
        [0x00737472] = new("str +{0}", Arg.ValueOrMLevel),          // 'str'
        [0x64617261] = new("AVT dara +{0}%", Arg.Value),            // 'dara'
        [0x006D7061] = new("AVT mp +{0}", Arg.Value),               // 'mpa'
        [0x00696E74] = new("int +{0}", Arg.ValueOrMLevel),          // 'int'
        [0x00687261] = new("AVT hr +{0}%", Arg.Value),              // 'hra'
        [0x00657261] = new("AVT er +{0}%", Arg.Value),              // 'era'
        [0x00687061] = new("AVT hp +{0}", Arg.Value),               // 'hpa'
        [0x64757261] = new("dec-dura {0}%", Arg.Value),             // 'dura'
        [0x00726570] = new("rep: {0}", Arg.ValueMinus1),            // 'rep'
        [0x61737472] = new("astr +{0}", Arg.Value),                 // 'astr'
        [0x61746861] = new("atha: {0}", Arg.Value),                 // 'atha'
        [0x00637269] = new("critical +{0}", Arg.Value),             // 'cri'
        [0x00007A62] = new("anti-zombie +{0}%", Arg.Value),         // 'zb'
        [0x00617065] = new("ape: {0}", Arg.Value),                  // 'ape'
        [0x00627269] = new("block rate +{0}", Arg.Value),           // 'bri'
        [0x00007073] = new("anti-toxin +{0}%", Arg.Value),          // 'ps'
        [0x00006870] = new("hp +{0}%", Arg.Value),                  // 'hp'
        [0x00006872] = new("hr +{0}%", Arg.Value),                  // 'hr'
        [0x00006D70] = new("mp +{0}", Arg.Value),                   // 'mp'
        [0x0000667A] = new("anti-frost +{0}%", Arg.Value),          // 'fz'
        [0x00006275] = new("anti-burn +{0}%", Arg.Value),           // 'bu'
        [0x00006572] = new("er +{0}%", Arg.Value),                  // 'er'
        [0x00006573] = new("anti-eshock +{0}%", Arg.Value),         // 'es'
        [0x72646969] = new("resist disease +{0}%", Arg.Value),      // 'rdii'
        [0x696E7476] = new("avatar int +{0}", Arg.Value),           // 'intv'
        [0x6C75636B] = new("luck: {0}", Arg.Value),                 // 'luck'
        [0x72637369] = new("resist csmp +{0}%", Arg.Value),         // 'rcsi'
        [0x68706D70] = new("regen hpmp +{0}%", Arg.Value),          // 'hpmp'
        [0x64757275] = new("duru +{0}%", Arg.Value),                // 'duru'
        [0x6576626C] = new("evbl +{0}%", Arg.Value),                // 'evbl'
        [0x65766372] = new("evcr +{0}%", Arg.Value),                // 'evcr'
        [0x736F6C69] = new("solid: {0}", Arg.Value),                // 'soli'
        [0x72666569] = new("resist fear +{0}%", Arg.Value),         // 'rfei'
        [0x72736C69] = new("resist sleep +{0}%", Arg.Value),        // 'rsli'
        [0x72737469] = new("resist stun +{0}%", Arg.Value),         // 'rsti'
        [0x73747276] = new("avatar str +{0}", Arg.Value),           // 'strv'
        [0x756D6475] = new("NASRUN umpc +{0}%", Arg.Value),         // 'umdu'
    };

    /// <summary>s_aAppendText (sub_491BD0).</summary>
    private static readonly Dictionary<uint, Entry> s_appendText = new()
    {
        [0x72736C69] = new("resist sleep +{0}%", Arg.Value),        // 'rsli'
        [0x7265696E] = new("reinforce +{0}%", Arg.Desc10),          // 'rein'
        [0x72666569] = new("resist fear +{0}%", Arg.Value),         // 'rfei'
        [0x72646969] = new("resist disease +{0}%", Arg.Value),      // 'rdii'
        [0x6E726570] = new("unreparable", Arg.None),                // 'nrep'
        [0x72637369] = new("resist csmp +{0}%", Arg.Value),         // 'rcsi'
        [0x756D6475] = new("NASRUN umdc +{0}%", Arg.Value),         // 'umdu'
        [0x73747261] = new("Ava str +{0}", Arg.Value),              // 'stra'
        [0x72737469] = new("resist stun +{0}%", Arg.Value),         // 'rsti'
        [0x736F6C69] = new("solid({0}%): {1}", Arg.Desc14Value),    // 'soli'
        [0x6D707267] = new("Ava mprg +{0}%", Arg.Value),            // 'mprg'
        [0x68706D70] = new("regen hpmp +{0}%", Arg.Value),          // 'hpmp'
        [0x6576626C] = new("evbl +{0}%", Arg.Value),                // 'evbl'
        [0x65766372] = new("evcr +{0}%", Arg.Value),                // 'evcr'
        [0x64757275] = new("duru +{0}%", Arg.Value),                // 'duru'
        [0x64727561] = new("Ava daru +{0}%", Arg.Value),            // 'drua'
        [0x64757261] = new("flaw -{0}%", Arg.Value),                // 'dura'
        [0x6D646961] = new("Ava mdia +{0}%", Arg.Value),            // 'mdia'
        [0x6C75636B] = new("luck({0}%): {1}", Arg.Desc14Value),     // 'luck'
        [0x68707267] = new("Ava hprg +{0}%", Arg.Value),            // 'hprg'
        [0x696E7461] = new("Ava int +{0}", Arg.Value),              // 'inta'
        [0x64617261] = new("Ava dara +{0}%", Arg.Value),            // 'dara'
        [0x006D7061] = new("Ava mp +{0}", Arg.Value),               // 'mpa'
        [0x00687261] = new("Ava hr +{0}%", Arg.Value),              // 'hra'
        [0x00696E74] = new("int +{0}", Arg.ValueOrMLevel),          // 'int'
        [0x00687061] = new("Ava hp +{0}", Arg.Value),               // 'hpa'
        [0x00637269] = new("critical +{0}", Arg.Value),             // 'cri'
        [0x00657261] = new("Ava er +{0}%", Arg.Value),              // 'era'
        [0x61746861] = new("atha({0}%): {1}", Arg.Desc14Value),     // 'atha'
        [0x61737472] = new("astr +{0}", Arg.Value),                 // 'astr'
        [0x00726570] = new("rep: {0},", Arg.ValueMinus1),           // 'rep'
        [0x00737472] = new("str +{0}", Arg.ValueOrMLevel),          // 'str'
        [0x00627269] = new("block rate +{0}", Arg.Value),           // 'bri'
        [0x00006872] = new("hr +{0}%", Arg.Value),                  // 'hr'
        [0x0000667A] = new("anti-frostbite +{0}%", Arg.Value),      // 'fz'
        [0x00006870] = new("hp +{0}", Arg.Value),                   // 'hp'
        [0x00006573] = new("anti-eshock +{0}%", Arg.Value),         // 'es'
        [0x00006275] = new("anti-burn +{0}%", Arg.Value),           // 'bu'
        [0x00006572] = new("er +{0}%", Arg.Value),                  // 'er'
        [0x00007A62] = new("anti-zombie +{0}%", Arg.Value),         // 'zb'
        [0x00006D70] = new("mp +{0}", Arg.Value),                   // 'mp'
        [0x00007073] = new("anti-toxin +{0}%", Arg.Value),          // 'ps'
        [0x00617065] = new("ape({0}%): {1},", Arg.Desc14Value),     // 'ape'
    };

    /// <summary>
    /// MagText_Build: "[a, b, ...]" of the record's magic parameters. A parameter without an
    /// option is left out (no separator either, unless it is followed by one). With
    /// <paramref name="bGetText"/> the log texts (an unknown code asserts), otherwise the bless
    /// texts.
    /// </summary>
    public static string Build(InstanceItem record, ReferenceData refData, bool bGetText)
    {
        StringBuilder sb = new("[");
        int nNum = record.MagParamNum;
        for (int i = 0; i < nNum; ++i)
        {
            ulong nParam = (ulong)record.GetMagParam(i);
            uint dwValue = (uint)(nParam >> 32);
            RefMagicOptFunc? desc = refData.MagicOpt.FindMagicOption((ushort)nParam, out uint dwMLevel);
            if (desc == null)
                continue;
            uint dwCode = desc.Code;
            if (bGetText)
            {
                if (s_getText.TryGetValue(dwCode, out Entry entry))
                    sb.Append(Format(entry, desc, dwValue, dwMLevel));
                else
                {
                    sb.Append(CultureInfo.InvariantCulture, $"unknown magic opt!!![{unchecked((int)dwCode)}]");
                    Diagnostics.AssertFail("MagText_Build: unknown magic option");
                }
            }
            else if (s_appendText.TryGetValue(dwCode, out Entry entry))
                sb.Append(Format(entry, desc, dwValue, dwMLevel));
            else
                sb.Append(CultureInfo.InvariantCulture, $"unknown bless[{unchecked((int)dwCode)}]");
            if (i < nNum - 1)
                sb.Append(", ");
        }
        sb.Append(']');
        return sb.ToString();
    }

    /// <summary>MagText_Format: the entry's text with its values (the %d of the original: signed).</summary>
    private static string Format(Entry entry, RefMagicOptFunc desc, uint dwValue, uint dwMLevel)
    {
        int Signed(uint v) => unchecked((int)v);
        return entry.Arg switch
        {
            Arg.ValueMinus1 => string.Format(CultureInfo.InvariantCulture, entry.Format, Signed(dwValue - 1)),
            Arg.ValueOrMLevel => string.Format(CultureInfo.InvariantCulture, entry.Format, Signed(dwValue != 0 ? dwValue : dwMLevel)),
            Arg.Desc10 => string.Format(CultureInfo.InvariantCulture, entry.Format, Signed(desc.Dword10)),
            Arg.Desc14Value => string.Format(CultureInfo.InvariantCulture, entry.Format, Signed(desc.Dword14), Signed(dwValue)),
            Arg.None => entry.Format,
            _ => string.Format(CultureInfo.InvariantCulture, entry.Format, Signed(dwValue)),
        };
    }
}
