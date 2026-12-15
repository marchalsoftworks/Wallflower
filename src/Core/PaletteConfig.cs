namespace IIgsWallpaperStudio;
internal static class PaletteConfig
{
    // Reference swatches supplied by the user. Converted to IIgs 4-bit/channel values.
    internal static readonly (byte R, byte G, byte B)[] Fixed = new (byte, byte, byte)[]
    {
        (0xD,0x2,0x4),(0x1,0x1,0xA),(0x2,0x8,0x3),(0x9,0x6,0x0),
        (0xD,0x4,0xE),(0x3,0x4,0xF),(0x0,0xD,0x0),(0xF,0x7,0x0),
        (0xF,0xA,0x9),(0x7,0xB,0xF),(0x6,0xF,0xA),(0xF,0xF,0x0),
        (0x0,0x0,0x0),(0x6,0x6,0x6),(0xB,0xB,0xB),(0xF,0xF,0xF)
    };
    // Exact 16 APF color entries extracted from the user's known-working
    // desktop.image#c00002 (MAIN palette, little-endian 0RGB words).
    internal static readonly (byte R, byte G, byte B)[] Working = new (byte,byte,byte)[]
    {
        (0,0,0),(15,0,0),(0,15,0),(15,15,15),
        (0,0,0),(0,0,15),(15,15,0),(15,15,15),
        (0,0,0),(15,0,0),(0,15,0),(15,15,15),
        (0,0,0),(0,0,15),(15,15,0),(15,15,15)
    };
    internal static byte To4(byte b) => (byte)Math.Clamp((int)Math.Round(b / 17.0),0,15);
    internal static int Distance(int r,int g,int b,(byte R,byte G,byte B) p)
    { int dr=r-p.R*17,dg=g-p.G*17,db=b-p.B*17;return dr*dr+dg*dg+db*db; }
}
