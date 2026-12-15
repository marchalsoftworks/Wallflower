using System.Windows.Media.Imaging;
using System.Windows.Media;
using System.IO;
using System.Text;

namespace IIgsWallpaperStudio;

/// <summary>Writes single-palette 320 or 640 mode Apple Preferred (C0/0002) MAIN pictures.</summary>
internal static class ApfEncoder
{
    public static byte[] Encode(BitmapSource source, bool fixedPalette = false, int grayscaleLevels = 0, bool workingPalette = false, bool positionPalette = false, (byte R, byte G, byte B)[]? calibrationPalette = null)
    {
        if ((source.PixelWidth != 320 && source.PixelWidth != 640) || source.PixelHeight != 200)
            throw new InvalidDataException("APF wallpaper export expects a 320 or 640 x 200 converted image.");

        var bmp = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
        bmp.Freeze();
        int width = source.PixelWidth;
        const int height = 200;
        int stride = width * 4;
        bool is640 = width == 640;
        int paletteSize = is640 ? 4 : 16;
        var pixels = new byte[stride * height];
        bmp.CopyPixels(pixels, stride, 0);

        // The preview is already palette-reduced. Reconstruct its used palette, then
        // quantize palette components to the IIgs 12-bit 0RGB representation.
        var used = new List<(byte R, byte G, byte B)>();
        var colorToIndex = new Dictionary<int, byte>();
        for (int i = 0; i < pixels.Length; i += 4)
        {
            int key = (pixels[i + 2] << 16) | (pixels[i + 1] << 8) | pixels[i];
            if (colorToIndex.ContainsKey(key)) continue;
            byte r4 = To4(pixels[i + 2]), g4 = To4(pixels[i + 1]), b4 = To4(pixels[i]);
            var color = ((byte)(r4 * 17), (byte)(g4 * 17), (byte)(b4 * 17));
            if (!used.Contains(color)) used.Add(color);
        }
        if (grayscaleLevels == 0 && !fixedPalette && !workingPalette && !positionPalette && calibrationPalette is null && used.Count > paletteSize) throw new InvalidDataException($"Converted preview unexpectedly contains more than {paletteSize} colors.");
        if (used.Count == 0) used.Add((0, 0, 0));
        while (used.Count < paletteSize) used.Add((0, 0, 0));

        // Map each preview pixel to the closest color in the hardware palette.
        var rgbToIndex = new Dictionary<int, byte>();
        for (int i = 0; i < used.Count; i++)
        {
            var c = used[i]; rgbToIndex[(c.R << 16) | (c.G << 8) | c.B] = (byte)i;
        }
        byte[] rawRows = new byte[height * 160];
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            int p = (y * width + x) * 4;
            byte r = (byte)(To4(pixels[p + 2]) * 17), g = (byte)(To4(pixels[p + 1]) * 17), b = (byte)(To4(pixels[p]) * 17);
            int idx;
            if (grayscaleLevels > 0)
            {
                int shade = (int)Math.Round((r+g+b)/3.0 / 255.0 * (grayscaleLevels-1));
                idx = is640 ? (int)Math.Round(shade * 3.0 / (grayscaleLevels-1)) : (int)Math.Round(shade * 15.0 / (grayscaleLevels-1));
            }
            else if (fixedPalette || workingPalette || positionPalette || calibrationPalette is not null)
            {
                int n=is640?4:16;
                int best=0,dist=int.MaxValue;
                for(int k=0;k<n;k++)
                {
                    int paletteIndex = is640 ? PixelMapping.PaletteIndex640(x,k) : k;
                    int d=PaletteConfig.Distance(r,g,b,calibrationPalette is not null ? calibrationPalette[paletteIndex] : workingPalette ? PaletteConfig.Working[paletteIndex] : PaletteConfig.Fixed[paletteIndex]);
                    if(d<dist){dist=d;best=k;}
                }
                idx=best;
                // best is the two-bit pixel value, not the 16-entry palette index.
            }
            else idx = Nearest(r, g, b, used);
            if (is640)
            {
                int target = y * 160 + (x / 4);
                rawRows[target] |= (byte)(idx << (6 - 2 * (x & 3)));
            }
            else
            {
                int target = y * 160 + (x / 2);
                if ((x & 1) == 0) rawRows[target] = (byte)(idx << 4);
                else rawRows[target] |= (byte)idx;
            }
        }

        using var main = new MemoryStream(); using var bw = new BinaryWriter(main);
        // MAIN payload: MasterSCB (320 mode), width, one palette, 16 x 0RGB entries,
        // row count, then 200 directory entries (packed size + SCB mode) and packed rows.
        bw.Write((ushort)(is640 ? 0x0080 : 0)); bw.Write((ushort)width); bw.Write((ushort)1);
        for (int i = 0; i < 16; i++)
        {
            // In 640 mode, the four pixel positions use palette groups
            // starting at entries 8, 12, 0, and 4 (not consecutive groups).
            // Put the same four colors in each group, preserving color index.
            if(grayscaleLevels > 0)
            {
                int slot = is640 ? i % 4 : i;
                int gray4 = is640 ? slot * 5 : slot;
                bw.Write((ushort)((gray4 << 8) | (gray4 << 4) | gray4));
            }
            else if(fixedPalette || workingPalette || positionPalette || calibrationPalette is not null)
            {
                var fc=calibrationPalette is not null ? calibrationPalette[i] : workingPalette ? PaletteConfig.Working[i] : PaletteConfig.Fixed[i];
                bw.Write((ushort)((fc.R<<8)|(fc.G<<4)|fc.B));
            }
            else
            {
                var c = used[is640 ? i % 4 : i];
                bw.Write((ushort)((To4(c.R) << 8) | (To4(c.G) << 4) | To4(c.B)));
            }
        }
        bw.Write((ushort)height);
        var packedLines = new List<byte[]>(height);
        for (int y = 0; y < height; y++) packedLines.Add(PackBytes(rawRows.AsSpan(y * 160, 160)));
        for (int y = 0; y < height; y++)
        {
            var decoded = UnpackBytes(packedLines[y], 160);
            if (!decoded.AsSpan().SequenceEqual(rawRows.AsSpan(y * 160, 160)))
                throw new InvalidDataException($"PackBytes round-trip failed on scanline {y}.");
        }
        foreach (var line in packedLines) { bw.Write((ushort)line.Length); bw.Write((ushort)(is640 ? 0x0080 : 0)); }
        foreach (var line in packedLines) bw.Write(line);
        bw.Flush();

        // A counted APF block: 4-byte length (inclusive), Pascal-style name, payload.
        byte[] payload = main.ToArray();
        using var output = new MemoryStream(); using var ow = new BinaryWriter(output);
        ow.Write((uint)(4 + 1 + 4 + payload.Length)); ow.Write((byte)4); ow.Write(Encoding.ASCII.GetBytes("MAIN")); ow.Write(payload); ow.Flush();
        var result = output.ToArray();
        Validate(result, width);
        return result;
    }

    // Diagnostic-only writer: bypasses RGB nearest-color conversion entirely.
    // Every 50-row band contains the literal 2-bit values 0, 1, 2, 3.
    public static byte[] EncodeRaw640Bands((byte R, byte G, byte B)[] palette)
    {
        if (palette.Length != 16) throw new ArgumentException("Expected 16 palette entries.");
        using var main = new MemoryStream();
        using var bw = new BinaryWriter(main);
        bw.Write((ushort)0x0080);
        bw.Write((ushort)640);
        bw.Write((ushort)1);
        foreach (var c in palette)
            bw.Write((ushort)((c.R << 8) | (c.G << 4) | c.B));
        bw.Write((ushort)200);
        var rows = new List<byte[]>(200);
        for (int y = 0; y < 200; y++)
        {
            byte v = (byte)(y / 50);
            byte repeated = (byte)((v << 6) | (v << 4) | (v << 2) | v);
            byte[] raw = new byte[160];
            Array.Fill(raw, repeated);
            byte[] packed = PackBytes(raw);
            if (!UnpackBytes(packed, 160).AsSpan().SequenceEqual(raw))
                throw new InvalidDataException("Raw diagnostic round-trip failed.");
            rows.Add(packed);
        }
        foreach (var row in rows) { bw.Write((ushort)row.Length); bw.Write((ushort)0x0080); }
        foreach (var row in rows) bw.Write(row);
        bw.Flush();
        byte[] payload = main.ToArray();
        using var output = new MemoryStream();
        using var ow = new BinaryWriter(output);
        ow.Write((uint)(9 + payload.Length));
        ow.Write((byte)4);
        ow.Write(Encoding.ASCII.GetBytes("MAIN"));
        ow.Write(payload);
        ow.Flush();
        byte[] result = output.ToArray();
        Validate(result, 640);
        return result;
    }

    // Version 1.8: literal byte patterns sampled from the known-working 4802-byte APF.
    // $66 means local 2-bit pixels 1,2,1,2; with the reference palette these
    // alternate red and yellow, creating the orange appearance on the GS.
    public static byte[] EncodeReferenceByteBands()
    {
        byte[] patterns = { 0x00, 0x44, 0x66, 0xFF };
        using var main = new MemoryStream();
        using var bw = new BinaryWriter(main);
        bw.Write((ushort)0x0080);
        bw.Write((ushort)640);
        bw.Write((ushort)1);
        foreach (var c in PaletteConfig.Working)
            bw.Write((ushort)((c.R << 8) | (c.G << 4) | c.B));
        bw.Write((ushort)200);
        var packedRows = new List<byte[]>(200);
        for (int y = 0; y < 200; y++)
        {
            byte[] raw = new byte[160];
            Array.Fill(raw, patterns[y / 50]);
            byte[] packed = PackBytes(raw);
            if (!UnpackBytes(packed, 160).AsSpan().SequenceEqual(raw))
                throw new InvalidDataException($"Reference pattern round-trip failed at row {y}.");
            packedRows.Add(packed);
        }
        foreach (byte[] row in packedRows)
        {
            bw.Write((ushort)row.Length);
            bw.Write((ushort)0x0080);
        }
        foreach (byte[] row in packedRows) bw.Write(row);
        bw.Flush();
        byte[] payload = main.ToArray();
        using var output = new MemoryStream();
        using var ow = new BinaryWriter(output);
        ow.Write((uint)(9 + payload.Length));
        ow.Write((byte)4);
        ow.Write(Encoding.ASCII.GetBytes("MAIN"));
        ow.Write(payload);
        ow.Flush();
        byte[] result = output.ToArray();
        Validate(result, 640);
        return result;
    }

    // 1.9: exhaustive 256-pattern atlas. Each cell is 40x12 pixels,
    // with a 1-pixel black border; the interior repeats the literal byte.
    // Rows are $0x through $Fx, columns are $x0 through $xF.
    public static byte[] EncodeByteAtlas()
    {
        const int width = 640, height = 200;
        using var main = new MemoryStream();
        using var bw = new BinaryWriter(main);
        bw.Write((ushort)0x0080);
        bw.Write((ushort)width);
        bw.Write((ushort)1);
        foreach (var c in PaletteConfig.Working)
            bw.Write((ushort)((c.R << 8) | (c.G << 4) | c.B));
        bw.Write((ushort)height);
        var rows = new List<byte[]>(height);
        for (int y = 0; y < height; y++)
        {
            byte[] raw = new byte[160];
            int tileRow = y / 12;
            for (int byteX = 0; byteX < 160; byteX++)
            {
                int tileCol = byteX / 10;
                bool border = y % 12 == 0 || byteX % 10 == 0 || tileRow >= 16;
                raw[byteX] = border ? (byte)0x00 : (byte)(tileRow * 16 + tileCol);
            }
            byte[] packed = PackBytes(raw);
            if (!UnpackBytes(packed, 160).AsSpan().SequenceEqual(raw))
                throw new InvalidDataException($"Atlas row {y} failed round-trip validation.");
            rows.Add(packed);
        }
        foreach (byte[] row in rows) { bw.Write((ushort)row.Length); bw.Write((ushort)0x0080); }
        foreach (byte[] row in rows) bw.Write(row);
        bw.Flush();
        byte[] payload = main.ToArray();
        using var output = new MemoryStream();
        using var ow = new BinaryWriter(output);
        ow.Write((uint)(9 + payload.Length));
        ow.Write((byte)4);
        ow.Write(Encoding.ASCII.GetBytes("MAIN"));
        ow.Write(payload);
        ow.Flush();
        byte[] result = output.ToArray();
        Validate(result, width);
        return result;
    }

    // Version 2.0: evaluate all 256 possible 640-mode packed bytes against
    // four source pixels, using the known-good wallpaper's 16-entry palette.
    // Error diffusion works on groups, so it cannot break the 4-phase mapping.
    public static byte[] EncodeAtlasPhoto(BitmapSource source, int dithering, double enhancement = 0, bool natural = false, double diffusion = 1, bool perceptual = false, bool adaptive = false, double influence = .2, double neutral = .6, double noise = .35, bool rainbow = false, bool refinement = false, bool balance = false, bool fusion = false, bool trueRainbow = false, bool restoration = false, bool fidelity = false, bool mosaic = false, bool harmony = false, bool reconstruction = false)
    {
        if (source.PixelWidth != 640 || source.PixelHeight != 200)
            throw new InvalidDataException("Atlas photo mode requires 640 x 200 input.");
        var bmp=new FormatConvertedBitmap(source,PixelFormats.Bgra32,null,0);
        bmp.Freeze();
        byte[] pixels=new byte[640*200*4]; bmp.CopyPixels(pixels,640*4,0);
        // Precompute every packed-byte candidate's 4 displayed RGB colors.
        double[,,] colors=new double[256,4,3];
        double[,] averages=new double[256,3];
        for(int v=0;v<256;v++) for(int phase=0;phase<4;phase++)
        {
            int k=(v>>(6-2*phase))&3;
            var c=PaletteConfig.Working[PixelMapping.PaletteIndex640(phase,k)];
            colors[v,phase,0]=c.R*17; colors[v,phase,1]=c.G*17; colors[v,phase,2]=c.B*17;
            for(int ch=0;ch<3;ch++) averages[v,ch]+=colors[v,phase,ch]/4;
        }
        // Candidate texture metrics, computed once per conversion.
        double[] texture=new double[256];
        for(int v=0;v<256;v++) for(int ph=0;ph<3;ph++)
        {
            double dr=colors[v,ph,0]-colors[v,ph+1,0], dg=colors[v,ph,1]-colors[v,ph+1,1], db=colors[v,ph,2]-colors[v,ph+1,2];
            double dy=.2126*dr+.7152*dg+.0722*db;
            texture[v]+=dy*dy+.15*((dr-dg)*(dr-dg)+(db-dg)*(db-dg));
        }
        double strength=Math.Clamp(enhancement,0,100)/100.0;
        double[,,] error=new double[200,160,3];
        var rows=new List<byte[]>(200);
        byte[] previous=new byte[160];
        // Store adjusted source means, independent of accumulated diffusion error.
        double[,,] targets=new double[200,160,3];
        var perceptualRows = perceptual ? PerceptualPhoto.Quantize(source,dithering,diffusion) : null;
        for(int y=0;y<200;y++)
        {
            byte[] raw=perceptualRows is null ? new byte[160] : perceptualRows[y];
            int dir=(adaptive || rainbow || mosaic || reconstruction) && y%2==1 ? -1 : 1;
            for(int n=0;perceptualRows is null && n<160;n++)
            {
                int gx=dir==1?n:159-n;
                double[,] desired=new double[4,3]; double[] mean=new double[3];
                for(int phase=0;phase<4;phase++)
                {
                    int pos=(y*640+gx*4+phase)*4;
                    desired[phase,0]=pixels[pos+2];desired[phase,1]=pixels[pos+1];desired[phase,2]=pixels[pos];
                    for(int ch=0;ch<3;ch++) mean[ch]+=desired[phase,ch]/4;
                }
                if(balance && !mosaic && !harmony)
                {
                    // Lift lower midtones, preserving black and white endpoints.
                    for(int ph=0;ph<4;ph++)
                    {
                        double l=(.2126*desired[ph,0]+.7152*desired[ph,1]+.0722*desired[ph,2])/255;
                        double lift=65*l*(1-l)*(1-l);
                        for(int ch=0;ch<3;ch++) { double old=desired[ph,ch]; desired[ph,ch]=Math.Min(255,old+lift); mean[ch]+=(desired[ph,ch]-old)/4; }
                    }
                }
                if(fusion || harmony) for(int ch=0;ch<3;ch++) targets[y,gx,ch]=mean[ch];
                double sourceChroma=Math.Max(mean[0],Math.Max(mean[1],mean[2]))-Math.Min(mean[0],Math.Min(mean[1],mean[2]));
                for(int ch=0;ch<3;ch++) mean[ch]=Math.Clamp(mean[ch]+(dithering==1?error[y,gx,ch]:natural && dithering==2 ? (((gx&1)*2+(y&1)*3)%4-1.5)*12*diffusion : 0),0,255);
                // At higher strength, prefer patterns with less within-group color variance.
                // The original 2.0 engine remains unchanged when strength is zero.
                int best=0; double bestCost=double.MaxValue;
                double chromaTarget=Math.Max(mean[0],Math.Max(mean[1],mean[2]))-Math.Min(mean[0],Math.Min(mean[1],mean[2]));
                double edge=0;
                if(refinement || mosaic || reconstruction) for(int ph=0;ph<3;ph++) for(int ch=0;ch<3;ch++) edge=Math.Max(edge,Math.Abs(desired[ph,ch]-desired[ph+1,ch]));
                double smooth=1-Math.Min(1,edge/80);
                // Neighborhood residuals are measured against original adjusted targets,
                // not the already error-diffused target (avoids counting error twice).
                double[] neighborResidual=new double[3];
                double neighborWeight=0;
                if(fusion && dithering!=0)
                {
                    for(int k=0;k<2;k++)
                    {
                        int ny=k==0?y-1:y, nx=k==0?gx:gx-dir;
                        if(ny<0 || nx<0 || nx>=160) continue;
                        double difference=0;
                        for(int ch=0;ch<3;ch++) difference+=Math.Abs(targets[y,gx,ch]-targets[ny,nx,ch]);
                        double w=Math.Max(0,1-difference/105.0)*(k==0?1:.65);
                        int pattern=k==0?previous[nx]:raw[nx];
                        for(int ch=0;ch<3;ch++) neighborResidual[ch]+=w*(targets[ny,nx,ch]-averages[pattern,ch]);
                        neighborWeight+=w;
                    }
                }
                for(int v=0;v<256;v++)
                {
                    double cost=0;
                    if(reconstruction)
                    {
                        // Match the perceived four-pixel average; use local detail only at edges.
                        double r=mean[0]-averages[v,0], g=mean[1]-averages[v,1], b=mean[2]-averages[v,2];
                        double l=.2126*r+.7152*g+.0722*b;
                        cost=3*l*l+(1.0+influence)*(r*r+g*g+b*b);
                        double ar=averages[v,0]-averages[v,1], ab=averages[v,2]-averages[v,1];
                        cost+=neutral*.25*Math.Max(0,1-sourceChroma/24)*(ar*ar+ab*ab);
                        for(int ph=0;ph<4;ph++)
                        {
                            double dl=.2126*(desired[ph,0]-colors[v,ph,0])+.7152*(desired[ph,1]-colors[v,ph,1])+.0722*(desired[ph,2]-colors[v,ph,2]);
                            cost+=(.025+.16*(1-smooth))*dl*dl;
                        }
                        cost+=noise*.003*texture[v];
                        if(cost<bestCost){bestCost=cost;best=v;}
                        continue;
                    }
                    if(harmony)
                    {
                        double r=mean[0]-averages[v,0], g=mean[1]-averages[v,1], b=mean[2]-averages[v,2];
                        double l=.2126*r+.7152*g+.0722*b;
                        double rg=r-g, bg=b-g;
                        cost=4*l*l+(1.1+1.8*influence)*(rg*rg+bg*bg);
                        double ar=averages[v,0]-averages[v,1], ab=averages[v,2]-averages[v,1];
                        cost+=neutral*Math.Max(0,1-sourceChroma/40)*(ar*ar+ab*ab);
                        for(int ph=0;ph<4;ph++)
                        {
                            double dr=desired[ph,0]-colors[v,ph,0], dg=desired[ph,1]-colors[v,ph,1], db=desired[ph,2]-colors[v,ph,2];
                            double dl=.2126*dr+.7152*dg+.0722*db;
                            cost+=(.10+.30*(1-smooth))*dl*dl+.035*(dr*dr+dg*dg+db*db);
                            if(y>0 && dithering!=0)
                            {
                                // Penalize persistent phase-specific chroma error, not pattern repetition itself.
                                int old=previous[gx];
                                double pr=colors[old,ph,0]-averages[old,0], pg=colors[old,ph,1]-averages[old,1], pb=colors[old,ph,2]-averages[old,2];
                                double cr=colors[v,ph,0]-averages[v,0], cg=colors[v,ph,1]-averages[v,1], cb=colors[v,ph,2]-averages[v,2];
                                double rr=cr-cg+pr-pg, bb=cb-cg+pb-pg;
                                double difference=0;
                                for(int ch=0;ch<3;ch++) difference+=Math.Abs(targets[y,gx,ch]-targets[y-1,gx,ch]);
                                cost+=(.025+.12*noise)*smooth*Math.Max(0,1-difference/100)*(rr*rr+bb*bb);
                            }
                        }
                        if(cost<bestCost){bestCost=cost;best=v;}
                        continue;
                    }
                    if(mosaic)
                    {
                        // Composite RGB fidelity, with independent opponent-color error.
                        double r=mean[0]-averages[v,0], g=mean[1]-averages[v,1], b=mean[2]-averages[v,2];
                        double l=.2126*r+.7152*g+.0722*b;
                        double rg=r-g, bg=b-g;
                        cost=4*l*l+(1.5+3*influence)*(rg*rg+bg*bg);
                        double nearNeutral=Math.Max(0,1-sourceChroma/32);
                        double ar=averages[v,0]-averages[v,1], ab=averages[v,2]-averages[v,1];
                        cost+=neutral*nearNeutral*(ar*ar+ab*ab);
                        // Match local luminance deviations, not individual pixel chroma.
                        double sourceL=0, candidateL=.2126*averages[v,0]+.7152*averages[v,1]+.0722*averages[v,2];
                        for(int ph=0;ph<4;ph++) sourceL+=(.2126*desired[ph,0]+.7152*desired[ph,1]+.0722*desired[ph,2])/4;
                        for(int ph=0;ph<4;ph++)
                        {
                            double a=.2126*desired[ph,0]+.7152*desired[ph,1]+.0722*desired[ph,2]-sourceL;
                            double c=.2126*colors[v,ph,0]+.7152*colors[v,ph,1]+.0722*colors[v,ph,2]-candidateL;
                            double delta=a-c;
                            cost+=(.015+.22*(1-smooth))*delta*delta;
                        }
                        cost+=noise*.025*smooth*texture[v];
                        if(dithering!=0 && y>0 && v==previous[gx] && v!=0 && v!=255) cost+=120*diffusion*smooth;
                        if(cost<bestCost){bestCost=cost;best=v;}
                        continue;
                    }
                    for(int ch=0;ch<3;ch++)
                    {
                        double d=mean[ch]-averages[v,ch];cost+=(trueRainbow ? 1.5 : 4)*d*d*(natural ? (ch==1?1.4:ch==0?1.0:0.8) : 1);
                        for(int phase=0;phase<4;phase++)
                        {
                            double local=desired[phase,ch]-colors[v,phase,ch];
                            cost+=local*local*(natural ? 0.06 : 0.20);
                            double spread=colors[v,phase,ch]-averages[v,ch];
                            cost+=strength*spread*spread*(natural ? 0.12 : 0.85);
                        }
                    }
                    if(rainbow)
                    {
                        // Match the average color, with extra weight on luminance and neutral shadows.
                        double dr=mean[0]-averages[v,0], dg=mean[1]-averages[v,1], db=mean[2]-averages[v,2];
                        double dy=.2126*dr+.7152*dg+.0722*db;
                        cost+=2*dy*dy;
                        double neutralWeight=Math.Max(0,1-chromaTarget/48);
                        for(int ph=0;ph<4;ph++)
                        {
                            double r=colors[v,ph,0],g=colors[v,ph,1],b=colors[v,ph,2];
                            double spread=Math.Max(r,Math.Max(g,b))-Math.Min(r,Math.Min(g,b));
                            cost+=neutralWeight*.12*spread*spread;
                        }
                        // Prefer alternating equivalent patterns on neighboring scanlines.
                        if(dithering!=0 && y>0 && v==previous[gx] && v!=0 && v!=255) cost+=900*diffusion;
                        if(dithering!=0 && n>0 && v==raw[gx-dir] && v!=0 && v!=255) cost+=250*diffusion;
                    }
                    if(refinement && !fusion)
                    {
                        double dr=mean[0]-averages[v,0],dg=mean[1]-averages[v,1],db=mean[2]-averages[v,2];
                        double dy=.2126*dr+.7152*dg+.0722*db;
                        cost+=4*dy*dy + .025*smooth*texture[v];
                        // Compare two-row perceived color to the corresponding source area.
                        if(y>0 && dithering!=0)
                        {
                            int above=previous[gx];
                            for(int ch=0;ch<3;ch++)
                            {
                                double target=0;
                                for(int ph=0;ph<4;ph++) target+=pixels[((y-1)*640+gx*4+ph)*4+2-ch]/4.0;
                                double delta=(mean[ch]+target-averages[v,ch]-averages[above,ch])*.5;
                                cost+=2*smooth*delta*delta;
                            }
                        }
                        // Keep high-frequency detail when a source edge is present.
                        for(int ph=0;ph<4;ph++)
                        {
                            double dyLocal=.2126*(desired[ph,0]-colors[v,ph,0])+.7152*(desired[ph,1]-colors[v,ph,1])+.0722*(desired[ph,2]-colors[v,ph,2]);
                            cost+=.25*(1-smooth)*dyLocal*dyLocal;
                        }
                    }
                    if(balance && !mosaic && !harmony)
                    {
                        double dr=mean[0]-averages[v,0], dg=mean[1]-averages[v,1], db=mean[2]-averages[v,2];
                        double dy=.2126*dr+.7152*dg+.0722*db;
                        double protection=Math.Max(0,1-sourceChroma/65);
                        cost+=2*dy*dy + .12*protection*((dr-dg)*(dr-dg)+(db-dg)*(db-dg));
                        // Penalize chromatic texture, not useful average color.
                        for(int ph=0;ph<4;ph++)
                        {
                            double r=colors[v,ph,0]-averages[v,0],g=colors[v,ph,1]-averages[v,1],b=colors[v,ph,2]-averages[v,2];
                            cost+=(.035+.12*protection)*smooth*((r-g)*(r-g)+(b-g)*(b-g));
                        }
                    }
                    if(fusion)
                    {
                        double dr=targets[y,gx,0]-averages[v,0], dg=targets[y,gx,1]-averages[v,1], db=targets[y,gx,2]-averages[v,2];
                        double dy=.2126*dr+.7152*dg+.0722*db;
                        cost+=3*dy*dy;
                        if(neighborWeight>0)
                        {
                            double r=(dr+neighborResidual[0])/(1+neighborWeight);
                            double g=(dg+neighborResidual[1])/(1+neighborWeight);
                            double b=(db+neighborResidual[2])/(1+neighborWeight);
                            double l=.2126*r+.7152*g+.0722*b;
                            cost+=diffusion*neighborWeight*(4*l*l+1.8*(r-g)*(r-g)+1.8*(b-g)*(b-g));
                        }
                        // Discourage aligned high-contrast pixel stripes only in smooth areas.
                        if(y>0 && dithering!=0 && v!=0 && v!=255)
                        {
                            int above=previous[gx];
                            double alignment=0;
                            for(int ph=0;ph<4;ph++)
                            {
                                double a=0,b=0;
                                for(int ch=0;ch<3;ch++)
                                {
                                    double w=ch==0?.2126:ch==1?.7152:.0722;
                                    a+=w*(colors[v,ph,ch]-averages[v,ch]);
                                    b+=w*(colors[above,ph,ch]-averages[above,ch]);
                                }
                                alignment+=a*b;
                            }
                            cost+=.035*smooth*diffusion*Math.Max(0,alignment);
                        }
                    }
                    if(trueRainbow)
                    {
                        // Match luminance and opponent chroma independently. Preserve warm
                        // chroma in shadows without imposing a warm cast on neutral sources.
                        double dr=mean[0]-averages[v,0], dg=mean[1]-averages[v,1], db=mean[2]-averages[v,2];
                        double l=.2126*dr+.7152*dg+.0722*db;
                        double u=db-l, w=dr-l;
                        double warm=Math.Clamp((targets[y,gx,0]-targets[y,gx,2])/65.0,0,1);
                        cost+=4*l*l+ (3+2*warm)*w*w+3*u*u;
                        // Penalize loss of source chroma rather than rewarding saturation blindly.
                        double targetWarm=targets[y,gx,0]-targets[y,gx,2];
                        double actualWarm=averages[v,0]-averages[v,2];
                        double lost=Math.Max(0,targetWarm-actualWarm);
                        cost+=(restoration ? 2.0 : 1.4)*warm*lost*lost;
                    }
                    if(fidelity)
                    {
                        // Match source opponent chroma without favoring gray in warm midtones.
                        double dr=mean[0]-averages[v,0], dg=mean[1]-averages[v,1], db=mean[2]-averages[v,2];
                        double chromaWeight=2+8*influence;
                        cost+=chromaWeight*((dr-dg)*(dr-dg)+(db-dg)*(db-dg));
                        double nearNeutral=Math.Max(0,1-sourceChroma/32);
                        double rg=averages[v,0]-averages[v,1], bg=averages[v,2]-averages[v,1];
                        cost+=neutral*4*nearNeutral*(rg*rg+bg*bg);
                        cost+=noise*.035*smooth*texture[v];
                    }
                    if(adaptive)
                    {
                        double tr=mean[0]/255,tg=mean[1]/255,tb=mean[2]/255;
                        double qr=averages[v,0]/255,qg=averages[v,1]/255,qb=averages[v,2]/255;
                        cost=(1-influence)*cost+influence*260100*PerceptualPhoto.Distance(tr,tg,tb,qr,qg,qb);
                        double chroma=Math.Max(tr,Math.Max(tg,tb))-Math.Min(tr,Math.Min(tg,tb));
                        for(int ph=0;ph<4;ph++) {
                            double r=colors[v,ph,0],g=colors[v,ph,1],b=colors[v,ph,2];
                            double spread=Math.Max(r,Math.Max(g,b))-Math.Min(r,Math.Min(g,b));
                            cost+=neutral*.08*(1-chroma)*spread*spread;
                            int next=(ph+1)%4;
                            for(int ch=0;ch<3;ch++){double delta=colors[v,ph,ch]-colors[v,next,ch];cost+=noise*.04*delta*delta;}
                        }
                    }
                    if(cost<bestCost){bestCost=cost;best=v;}
                }
                raw[gx]=(byte)best;
                if(dithering==1)
                {
                    for(int ch=0;ch<3;ch++)
                    {
                        double e=(mean[ch]-averages[best,ch])*(natural ? diffusion : 1.0-0.65*strength);
                        if(balance && !mosaic && !harmony)
                        {
                            double ey=(.2126*(mean[0]-averages[best,0])+.7152*(mean[1]-averages[best,1])+.0722*(mean[2]-averages[best,2]))*diffusion;
                            double damp=(trueRainbow ? .12 : .25)*Math.Max(0,1-sourceChroma/65);
                            e=Math.Clamp(ey+(e-ey)*(1-damp),-96,96);
                        }
                        if(gx+dir>=0 && gx+dir<160) error[y,gx+dir,ch]+=e*7/16;
                        if(y+1<200)
                        {
                            if(gx-dir>=0 && gx-dir<160)error[y+1,gx-dir,ch]+=e*3/16;
                            error[y+1,gx,ch]+=e*5/16;
                            if(gx+dir>=0 && gx+dir<160)error[y+1,gx+dir,ch]+=e/16;
                        }
                    }
                }
            }
            previous=raw;
            // Quality First: compare normal compression with literal-only packets.
            var compressed = PackBytes(raw);
            var packed = PackLiteral(raw);
            if (!UnpackBytes(compressed,160).AsSpan().SequenceEqual(UnpackBytes(packed,160)))
                throw new InvalidDataException($"Compression comparison failed on row {y}.");
            if(!UnpackBytes(packed,160).AsSpan().SequenceEqual(raw))
                throw new InvalidDataException($"Atlas photo row {y} failed validation.");
            rows.Add(packed);
        }
        using var main=new MemoryStream(); using var bw=new BinaryWriter(main);
        bw.Write((ushort)0x0080);bw.Write((ushort)640);bw.Write((ushort)1);
        foreach(var c in PaletteConfig.Working)bw.Write((ushort)((c.R<<8)|(c.G<<4)|c.B));
        bw.Write((ushort)200);
        foreach(var row in rows){bw.Write((ushort)row.Length);bw.Write((ushort)0x0080);}
        foreach(var row in rows)bw.Write(row);
        bw.Flush();byte[] payload=main.ToArray();
        using var output=new MemoryStream();using var ow=new BinaryWriter(output);
        ow.Write((uint)(9+payload.Length));ow.Write((byte)4);ow.Write(Encoding.ASCII.GetBytes("MAIN"));ow.Write(payload);ow.Flush();
        byte[] result=output.ToArray();Validate(result,640);
        if (result.Length < 31067 || result.Length > 100000) throw new InvalidDataException("Photo APF outside requested size range.");
        return result;
    }

    public static byte[] EncodeDeskMakerNative(BitmapSource source, int dithering, double diffusion, bool neutral = false, double vintage = 0)
    {
        var rawRows=DeskMakerNative.Quantize(source,dithering,diffusion,neutral,vintage);
        var rows=new List<byte[]>(200);
        foreach(var raw in rawRows)
        {
            var packed=PackLiteral(raw);
            if(!UnpackBytes(packed,160).AsSpan().SequenceEqual(raw) || !UnpackBytes(PackBytes(raw),160).AsSpan().SequenceEqual(raw))
                throw new InvalidDataException("DeskMaker Native lossless round-trip failed.");
            rows.Add(packed);
        }
        using var main=new MemoryStream();using var bw=new BinaryWriter(main);
        bw.Write((ushort)0x0080);bw.Write((ushort)640);bw.Write((ushort)1);
        foreach(ushort word in DeskMakerNative.PaletteWords)bw.Write(word);
        bw.Write((ushort)200);
        foreach(var row in rows){bw.Write((ushort)row.Length);bw.Write((ushort)0x0080);}
        foreach(var row in rows)bw.Write(row);
        bw.Flush();byte[] payload=main.ToArray();
        using var output=new MemoryStream();using var ow=new BinaryWriter(output);
        ow.Write((uint)(9+payload.Length));ow.Write((byte)4);ow.Write(Encoding.ASCII.GetBytes("MAIN"));ow.Write(payload);ow.Flush();
        byte[] result=output.ToArray();Validate(result,640);
        if(result.Length<31067 || result.Length>100000)throw new InvalidDataException("Photo APF outside requested size range.");
        return result;
    }

    private static byte To4(byte value) => (byte)Math.Clamp((int)Math.Round(value / 17.0), 0, 15);
    private static int Nearest(byte r, byte g, byte b, List<(byte R, byte G, byte B)> palette)
    { int best = 0, dist = int.MaxValue; for (int i = 0; i < palette.Count; i++) { var c = palette[i]; int d=(r-c.R)*(r-c.R)+(g-c.G)*(g-c.G)+(b-c.B)*(b-c.B); if(d<dist){dist=d;best=i;} } return best; }

    // IIgs PackBytes: top two bits select the operation; bottom six bits
    // specify count minus one. 00 = literal, 01 = repeat one byte,
    // 10 = repeat a 4-byte pattern, 11 = repeat one byte four times.
    // Literal and simple-repeat packets are sufficient for correct output.
    private static byte[] PackLiteral(ReadOnlySpan<byte> input)
    {
        var output = new List<byte>();
        for (int i = 0; i < input.Length; i += 64)
        {
            int count = Math.Min(64, input.Length - i);
            output.Add((byte)(count - 1));
            for (int j = 0; j < count; j++) output.Add(input[i + j]);
        }
        return output.ToArray();
    }

    private static byte[] PackBytes(ReadOnlySpan<byte> input)
    {
        var output = new List<byte>();
        int i = 0;
        while (i < input.Length)
        {
            int run = 1;
            while (i + run < input.Length && input[i + run] == input[i] && run < 64)
                run++;
            if (run >= 3)
            {
                output.Add((byte)(0x40 | (run - 1)));
                output.Add(input[i]);
                i += run;
                continue;
            }
            int start = i;
            while (i < input.Length && i - start < 64)
            {
                int lookahead = 1;
                while (i + lookahead < input.Length && input[i + lookahead] == input[i] && lookahead < 3)
                    lookahead++;
                if (lookahead >= 3) break;
                i++;
            }
            int count = i - start;
            output.Add((byte)(count - 1));
            for (int j = start; j < i; j++) output.Add(input[j]);
        }
        return output.ToArray();
    }

    private static byte[] UnpackBytes(ReadOnlySpan<byte> packed, int expectedLength)
    {
        var decoded = new List<byte>(expectedLength);
        int i = 0;
        while (i < packed.Length)
        {
            int control = packed[i++];
            int count = (control & 0x3F) + 1;
            int operation = control >> 6;
            int bytesNeeded = operation == 0 ? count : operation == 2 ? 4 : 1;
            if (i + bytesNeeded > packed.Length)
                throw new InvalidDataException("Truncated PackBytes packet.");
            if (operation == 0)
            {
                for (int j = 0; j < count; j++) decoded.Add(packed[i++]);
            }
            else if (operation == 1)
            {
                byte value = packed[i++];
                for (int j = 0; j < count; j++) decoded.Add(value);
            }
            else if (operation == 2)
            {
                for (int j = 0; j < count; j++)
                    for (int k = 0; k < 4; k++) decoded.Add(packed[i + k]);
                i += 4;
            }
            else
            {
                byte value = packed[i++];
                for (int j = 0; j < count * 4; j++) decoded.Add(value);
            }
            if (decoded.Count > expectedLength)
                throw new InvalidDataException("PackBytes decoded beyond scanline width.");
        }
        if (decoded.Count != expectedLength)
            throw new InvalidDataException($"PackBytes decoded {decoded.Count} bytes; expected {expectedLength}.");
        return decoded.ToArray();
    }

    private static void Validate(byte[] file, int expectedWidth)
    {
        using var stream = new MemoryStream(file);
        using var reader = new BinaryReader(stream);
        if (reader.ReadUInt32() != file.Length || reader.ReadByte() != 4 ||
            Encoding.ASCII.GetString(reader.ReadBytes(4)) != "MAIN")
            throw new InvalidDataException("Invalid APF MAIN block header.");
        ushort masterMode = reader.ReadUInt16();
        ushort width = reader.ReadUInt16();
        ushort tables = reader.ReadUInt16();
        if (width != expectedWidth || masterMode != (width == 640 ? 0x80 : 0) || tables != 1)
            throw new InvalidDataException("Invalid APF image dimensions or mode.");
        stream.Position += tables * 32;
        if (reader.ReadUInt16() != 200)
            throw new InvalidDataException("APF must contain 200 scanlines.");
        var entries = new (ushort Length, ushort Mode)[200];
        for (int y = 0; y < 200; y++) entries[y] = (reader.ReadUInt16(), reader.ReadUInt16());
        for (int y = 0; y < 200; y++)
        {
            var entry = entries[y];
            if (entry.Mode != masterMode || stream.Position + entry.Length > file.Length)
                throw new InvalidDataException($"Invalid APF scanline directory at row {y}.");
            UnpackBytes(reader.ReadBytes(entry.Length), 160);
        }
        if (stream.Position != stream.Length)
            throw new InvalidDataException("Unexpected bytes after final APF scanline.");
    }
}
