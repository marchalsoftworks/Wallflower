namespace IIgsWallpaperStudio;

internal static partial class CreativeFilters
{
    // The two grids use different limited palettes. Extra hues keep unrelated
    // photographs usable even when the reference has a narrow color range.
    private static readonly int[] MonarchRetro =
    [
        0x060404, 0x76380E, 0xFF7500, 0xFFA52B, 0xFFEB85, 0x447411,
        0x93C43B, 0x126050, 0x169FCC, 0x284088, 0x96428F, 0xD72525,
        0x777373, 0xBBBBBB, 0xFFFFFF
    ];
    private static readonly int[] PopRetro =
    [
        0x000000, 0x081E2C, 0xFF007B, 0x00C8F4, 0xFF9800, 0x82F700,
        0xAE13F5, 0x62BC88, 0xFFEC00, 0xEE163D, 0x2048C9, 0x008077,
        0x795139, 0x999999, 0xFFFFFF
    ];
    private static readonly int[] MonarchGame = GamePalette.Concat(MonarchRetro)
        .Concat(new[] { 0x281C24, 0x483338, 0xA62B09, 0xE54B06, 0xFFBD54, 0xFFF1DA, 0x335D10, 0x629023 }).ToArray();
    private static readonly int[] PopGame = GamePalette.Concat(PopRetro)
        .Concat(new[] { 0x940054, 0xFF52AF, 0x76F5FF, 0xBFFF6A, 0xFFDD68, 0xD65AFF, 0x163951 }).ToArray();

    private static byte[] PixelStyle(byte[] source, int width, int height, bool pop, bool fine)
    {
        int grid = fine ? (pop ? 256 : 320) : (pop ? 132 : 108);
        int[] colors = fine ? (pop ? PopGame : MonarchGame) : (pop ? PopRetro : MonarchRetro);
        double scale = Math.Min(1, (double)grid / Math.Max(width, height));
        int w = Math.Max(1, (int)Math.Round(width * scale));
        int h = Math.Max(1, (int)Math.Round(height * scale));
        var pixels = Smooth(Downsample(source, width, height, w, h), w, h, 1, fine ? 20 : 39);
        var output = new byte[pixels.Length];
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            int i = (y * w + x) * 4;
            double tone = Luma(pixels, i);
            double edge = Edge(pixels, w, h, x, y);
            double ink = Math.Clamp((edge - 24) / 75, 0, 1) * (fine ? .58 : .87);
            double checker = fine ? (((x + y) & 1) == 0 ? 13 : -13) : 0;
            double GradePixel(double value) =>
                (tone + (value - tone) * (pop ? 1.25 : 1.09)) * (1 - ink) + checker;
            double b = GradePixel(pixels[i]);
            double g = GradePixel(pixels[i + 1]);
            double r = GradePixel(pixels[i + 2]);
            double best = double.MaxValue;
            int chosen = 0;
            foreach (int color in colors)
            {
                double db = b - (color & 255);
                double dg = g - ((color >> 8) & 255);
                double dr = r - (color >> 16);
                double distance = db * db + 1.3 * dg * dg + dr * dr;
                if (distance >= best) continue;
                best = distance;
                chosen = color;
            }
            output[i] = (byte)chosen;
            output[i + 1] = (byte)(chosen >> 8);
            output[i + 2] = (byte)(chosen >> 16);
            output[i + 3] = 255;
        }
        return Upsample(output, w, h, width, height, true);
    }

    private static byte[] GraphicLineDrawing(byte[] source, int width, int height, bool pop)
    {
        // Working at desktop scale gives the strokes enough width to survive APF resampling.
        double scale = Math.Min(1, (pop ? 350d : 490d) / Math.Max(width, height));
        int inkWidth = Math.Max(1, (int)Math.Round(width * scale));
        int inkHeight = Math.Max(1, (int)Math.Round(height * scale));
        var reduced = Downsample(source, width, height, inkWidth, inkHeight);
        var cleaned = Smooth(reduced, inkWidth, inkHeight, pop ? 2 : 1, pop ? 84 : 56);
        var ink = InkDrawing.Apply(cleaned, inkWidth, inkHeight, emphasizeContours: true);
        return Upsample(ink, inkWidth, inkHeight, width, height, false);
    }

    private static byte[] ReferenceStyle(byte[] source, int w, int h, int filter, bool pop)
    {
        if (filter is 1 or 2) return PixelStyle(source, w, h, pop, filter == 1);
        if (filter == 8) return GraphicLineDrawing(source, w, h, pop);
        if (filter == 9) return Mosaic.Apply(source, w, h, profile: pop ? 3 : 2);

        var smooth = filter switch
        {
            4 => Smooth(Smooth(source, w, h, 2, 78), w, h, 2, 49),
            6 => source,
            _ => Smooth(source, w, h, 1, 52)
        };
        var output = new byte[source.Length];
        var grain = new Random(21);
        for (int i = 0; i < source.Length; i += 4)
        {
            double tone = Luma(smooth, i);
            double detail = Luma(source, i) - tone;
            int x = i / 4 % w, y = i / 4 / w;
            double edge = filter == 4 ? Edge(smooth, w, h, x, y) : 0;
            double paper = filter == 6 && pop ? grain.Next(-7, 8) : 0;
            for (int c = 0; c < 3; c++)
            {
                double v = smooth[i + c];
                double chroma = v - tone;
                double original = source[i + c];
                double value = filter switch
                {
                    3 when pop => 128 + 1.09 * (tone - 128) + 1.33 * chroma,
                    3 => 128 + 1.05 * (tone - 128) + 1.14 * chroma + 1.85 * (original - v),
                    4 when pop => edge > 46 ? 9 : 24 * Math.Round((tone + 1.18 * chroma) / 24),
                    4 => .6 * v + .4 * Math.Round(v / 32) * 32 + .42 * detail
                         + .1 * chroma - Math.Min(37, edge * .36) + (c - 1) * 5,
                    5 when pop => 32 * Math.Round((tone + .14 * (smooth[i] - tone)) / 32),
                    5 => .72 * tone + .28 * smooth[i + 2] + 1.54 * detail,
                    6 when pop => 46 + .78 * tone + .46 * chroma + (c - 1) * 12 + paper,
                    6 => 18 + .84 * tone + .59 * chroma + (c - 1) * (10 + .14 * tone),
                    7 when pop => 255 - tone - 1.13 * chroma,
                    7 => 255 - original - .52 * (original - v) - .08 * chroma,
                    _ => throw new ArgumentOutOfRangeException(nameof(filter))
                };
                output[i + c] = Byte(value);
            }
            output[i + 3] = source[i + 3];
        }
        return output;
    }
}
