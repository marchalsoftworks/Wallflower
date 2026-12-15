namespace IIgsWallpaperStudio;
/// <summary>Apple IIgs 640-mode hardware mapping. Each byte has four 2-bit
/// pixels, left to right selecting palette groups 8-B, C-F, 0-3, 4-7.
/// Source: Apple IIgs Hardware Reference, Chapter 4, Table 4-21.</summary>
internal static class PixelMapping
{
    private static readonly int[] GroupBases = { 8, 12, 0, 4 };
    internal static int PaletteIndex640(int x, int pixelValue)
    {
        if ((uint)pixelValue > 3) throw new System.ArgumentOutOfRangeException(nameof(pixelValue));
        return GroupBases[x & 3] + pixelValue;
    }
    internal static int PaletteIndex(int width, int x, int pixelValue) =>
        width == 640 ? PaletteIndex640(x, pixelValue) : pixelValue;
}
