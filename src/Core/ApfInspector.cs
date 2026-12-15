using System;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace IIgsWallpaperStudio;

internal static class ApfInspector
{
    // Read MAIN APF pictures and reconstruct RGB from the *stored* two-bit indices.
    internal static (BitmapSource Preview, string Report) Inspect(byte[] data)
    {
        using var ms = new MemoryStream(data);
        using var br = new BinaryReader(ms);
        if (data.Length < 50) throw new InvalidDataException("File too short for APF.");
        uint blockSize = br.ReadUInt32();
        int nameLength = br.ReadByte();
        if (nameLength > 32 || ms.Position + nameLength > data.Length) throw new InvalidDataException("Invalid APF block name.");
        string name = Encoding.ASCII.GetString(br.ReadBytes(nameLength));
        if (name != "MAIN") throw new InvalidDataException("Only MAIN APF blocks are supported by this diagnostic.");
        ushort master = br.ReadUInt16();
        int width = br.ReadUInt16();
        int paletteCount = br.ReadUInt16();
        if ((width != 320 && width != 640) || paletteCount < 1 || paletteCount > 16)
            throw new InvalidDataException("Unsupported dimensions or palette count.");
        ushort[] palette = new ushort[16];
        for (int p = 0; p < paletteCount; p++)
        {
            for (int i = 0; i < 16; i++)
            {
                ushort value = br.ReadUInt16();
                if (p == 0) palette[i] = value;
            }
        }
        int height = br.ReadUInt16();
        if (height < 1 || height > 2000) throw new InvalidDataException("Invalid row count.");
        var directory = new (ushort Length, ushort Mode)[height];
        for (int y = 0; y < height; y++) directory[y] = (br.ReadUInt16(), br.ReadUInt16());
        var bgra = new byte[checked(width * height * 4)];
        var counts = new long[16];
        var positionCounts = new long[4, 4];
        for (int y = 0; y < height; y++)
        {
            var (length, mode) = directory[y];
            if (length > ms.Length - ms.Position) throw new InvalidDataException($"Truncated row {y}.");
            byte[] row = Decode(br.ReadBytes(length), 160);
            bool is640 = (mode & 0x80) != 0;
            if (is640 != (width == 640)) throw new InvalidDataException($"Mixed mode on row {y}; this diagnostic expects uniform mode.");
            for (int x = 0; x < width; x++)
            {
                int localIndex = is640 ? (row[x / 4] >> (6 - 2 * (x & 3))) & 3 :
                    (x % 2 == 0 ? row[x / 2] >> 4 : row[x / 2] & 15);
                int paletteIndex = is640 ? PixelMapping.PaletteIndex640(x, localIndex) : localIndex;
                counts[paletteIndex]++;
                if (is640) positionCounts[x & 3, localIndex]++;
                ushort color = palette[paletteIndex];
                int i = (y * width + x) * 4;
                bgra[i] = (byte)((color & 15) * 17);
                bgra[i + 1] = (byte)(((color >> 4) & 15) * 17);
                bgra[i + 2] = (byte)(((color >> 8) & 15) * 17);
                bgra[i + 3] = 255;
            }
        }
        if (ms.Position != ms.Length) throw new InvalidDataException($"Trailing {ms.Length - ms.Position} bytes.");
        var wb = new WriteableBitmap(width, height, 96, 96, PixelFormats.Bgra32, null);
        wb.WritePixels(new Int32Rect(0, 0, width, height), bgra, width * 4, 0);
        wb.Freeze();
        var sb = new StringBuilder();
        sb.AppendLine("IIGS Wallpaper Studio 1.4 — APF binary inspection");
        sb.AppendLine($"Bytes: {data.Length}; MAIN block size: {blockSize}; matches file: {blockSize == data.Length}");
        sb.AppendLine($"MasterSCB: ${master:X4}; width: {width}; height: {height}; palette tables: {paletteCount}");
        sb.AppendLine("Palette index | RGB 12-bit | pixels used");
        for (int i = 0; i < 16; i++) sb.AppendLine($"{i,2} | ${palette[i]:X3} | {counts[i]}");
        if (width == 640)
        {
            sb.AppendLine("Column position | hardware palette indices | local index counts 0,1,2,3");
            for (int x = 0; x < 4; x++)
                sb.AppendLine($"{x} | indices {PixelMapping.PaletteIndex640(x,0)}, {PixelMapping.PaletteIndex640(x,1)}, {PixelMapping.PaletteIndex640(x,2)}, {PixelMapping.PaletteIndex640(x,3)} | {positionCounts[x,0]}, {positionCounts[x,1]}, {positionCounts[x,2]}, {positionCounts[x,3]}");
        }
        sb.AppendLine("Preview reconstructed from the APF bytes using the application's 640-mode mapping; this does not prove DeskMaker uses the same palette.");
        return (wb, sb.ToString());
    }

    private static byte[] Decode(byte[] packed, int expected)
    {
        var result = new byte[expected];
        int src = 0, dst = 0;
        while (src < packed.Length)
        {
            int control = packed[src++], op = control >> 6, count = (control & 63) + 1;
            int needed = op == 0 ? count : op == 2 ? 4 : 1;
            int produced = op >= 2 ? count * 4 : count;
            if (src + needed > packed.Length || dst + produced > expected) throw new InvalidDataException("Invalid PackBytes packet.");
            if (op == 0) { Array.Copy(packed, src, result, dst, count); src += count; dst += count; }
            else if (op == 1 || op == 3) { byte value = packed[src++]; for (int i = 0; i < produced; i++) result[dst++] = value; }
            else { for (int i = 0; i < count; i++) for (int k = 0; k < 4; k++) result[dst++] = packed[src + k]; src += 4; }
        }
        if (dst != expected) throw new InvalidDataException($"Scanline expands to {dst}, expected {expected} bytes.");
        return result;
    }
}
