using System.Text;

namespace OpenVSRO.SMC.UI;

// The colour codes of the console's texts: "^<digit>" switches to colour <digit> of a 10-entry
// table (Gdi_TextOutColoredf); any other '^' is text.
public static class ColorText
{
    // The table of the original (COLORREF 0x00BBGGRR converted).
    public static readonly Color[] Colors =
    [
        Color.FromArgb(0x00, 0x00, 0x00),
        Color.FromArgb(0xB4, 0x00, 0xB4),
        Color.FromArgb(0xFF, 0x00, 0x00),
        Color.FromArgb(0x80, 0x80, 0x80),
        Color.FromArgb(0x00, 0x00, 0xFF),
        Color.FromArgb(0xFF, 0xFF, 0xFF),
        Color.FromArgb(0xFF, 0x00, 0xFF),
        Color.FromArgb(0xFF, 0xFF, 0x00),
        Color.FromArgb(0x00, 0x80, 0x00),
        Color.FromArgb(0x86, 0x80, 0x05),
    ];

    // The runs of the text: (colour index, text).
    public static List<(int Color, string Text)> Split(string text, int nStartColor = 0)
    {
        List<(int, string)> runs = [];
        StringBuilder run = new();
        int nColor = nStartColor % 10;
        for (int i = 0; i < text.Length; ++i)
        {
            if (text[i] == '^' && i + 1 < text.Length && text[i + 1] is >= '0' and <= '9')
            {
                if (run.Length != 0)
                {
                    runs.Add((nColor, run.ToString()));
                    run.Clear();
                }
                nColor = text[i + 1] - '0';
                ++i;
                continue;
            }
            run.Append(text[i]);
        }
        if (run.Length != 0)
            runs.Add((nColor, run.ToString()));
        return runs;
    }

    // The text without its colour codes (Clipboard_SetTextStripColorCodes).
    public static string Strip(string text) => string.Concat(Split(text).Select(r => r.Text));

    // Draws the text in its colours from the point.
    public static void Draw(Graphics g, Font font, string text, Point pt, int nStartColor = 0)
    {
        int x = pt.X;
        const TextFormatFlags flags = TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
        foreach ((int nColor, string run) in Split(text, nStartColor))
        {
            TextRenderer.DrawText(g, run, font, new Point(x, pt.Y), Colors[nColor], flags);
            x += TextRenderer.MeasureText(g, run, font, new Size(int.MaxValue, int.MaxValue), flags).Width;
        }
    }
}
