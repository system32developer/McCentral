using System.Text.RegularExpressions;

namespace McCentral.Core;

public record Span(string Text, uint? Color, bool Bold);

public static partial class Ansi
{
    // Minecraft's 16 colors, in § code order.
    static readonly uint[] Palette =
    [
        0xFF000000, 0xFF4A6CF7, 0xFF00AA00, 0xFF00AAAA, 0xFFCC3333, 0xFFAA00AA, 0xFFFFAA00, 0xFFAAAAAA,
        0xFF777777, 0xFF5555FF, 0xFF55FF55, 0xFF55FFFF, 0xFFFF5555, 0xFFFF55FF, 0xFFFFFF55, 0xFFFFFFFF,
    ];
    // ANSI 30-37 and 90-97 expressed as Minecraft palette indexes.
    static readonly int[] Normal = [8, 4, 2, 6, 1, 5, 3, 7];
    static readonly int[] Bright = [8, 12, 10, 14, 9, 13, 11, 15];

    [GeneratedRegex("\u001b\\[([0-9;]*)m|\u001b\\[[0-9;?]*[A-Za-ln-z]|§([0-9a-fk-or])", RegexOptions.IgnoreCase)]
    private static partial Regex Codes();

    public static List<Span> Parse(string line)
    {
        var spans = new List<Span>();
        uint? color = null;
        var bold = false;
        var start = 0;

        void Flush(int end)
        {
            if (end > start) spans.Add(new Span(line[start..end], color, bold));
        }

        foreach (Match match in Codes().Matches(line))
        {
            Flush(match.Index);
            start = match.Index + match.Length;
            if (match.Groups[2].Success)
            {
                var code = char.ToLowerInvariant(match.Groups[2].Value[0]);
                if (Uri.IsHexDigit(code)) (color, bold) = (Palette[Convert.ToInt32(code.ToString(), 16)], false);
                else if (code == 'l') bold = true;
                else if (code == 'r') (color, bold) = (null, false);
            }
            else if (match.Groups[1].Success)
            {
                var p = match.Groups[1].Value.Split(';').Select(v => int.TryParse(v, out var n) ? n : 0).ToArray();
                for (var i = 0; i < p.Length; i++)
                {
                    var n = p[i];
                    if (n == 0) (color, bold) = (null, false);
                    else if (n == 1) bold = true;
                    else if (n == 39) color = null;
                    else if (n is >= 30 and <= 37) color = Palette[Normal[n - 30]];
                    else if (n is >= 90 and <= 97) color = Palette[Bright[n - 90]];
                    else if (n == 38 && i + 4 < p.Length && p[i + 1] == 2)
                    {
                        color = 0xFF000000u | (uint)(p[i + 2] << 16 | p[i + 3] << 8 | p[i + 4]);
                        i += 4;
                    }
                    else if (n == 38 && i + 2 < p.Length && p[i + 1] == 5) color = Color256(p[i += 2]);
                }
            }
        }
        Flush(line.Length);
        return spans;
    }

    static uint Color256(int n)
    {
        if (n < 8) return Palette[Normal[n]];
        if (n < 16) return Palette[Bright[n - 8]];
        if (n >= 232) return 0xFF000000u | (uint)((8 + (n - 232) * 10) * 0x010101);
        n -= 16;
        static uint Level(int v) => (uint)(v == 0 ? 0 : 55 + v * 40);
        return 0xFF000000u | Level(n / 36) << 16 | Level(n / 6 % 6) << 8 | Level(n % 6);
    }
}
