namespace IIgsWallpaperStudio;

internal static class Mosaic
{
    internal static byte[] Apply(byte[] source, int width, int height, bool sunflower = false, int profile = 0)
    {
        bool geometric = profile == 3;
        int tiles = profile switch { 4 => 16, 2 => 33, 3 => 35, _ => sunflower ? 13 : 21 };
        int tileSize = Math.Max(4, Math.Max(width, height) / tiles);
        int count = width * height;
        var colors = SmoothColors(source, width, height, Math.Max(1, tileSize / 18));
        var owners = new int[count];
        var costs = new float[count];
        Array.Fill(costs, float.PositiveInfinity);
        var random = new Random(11);
        int tileCount = 0;

        for (int top = 0; top < height; top += tileSize)
        for (int left = 0; left < width; left += tileSize)
        {
            int right = Math.Min(width, left + tileSize);
            int bottom = Math.Min(height, top + tileSize);
            var edge = MeasureEdges(colors, width, height, left, top, right, bottom, tileSize);
            int divisions = edge.Detail > (sunflower ? 23 : 12) ? 2 : 1;
            double spacing = (double)tileSize / divisions;

            for (int row = 0; row < divisions; row++)
            for (int col = 0; col < divisions; col++)
            {
                int cx = left + (int)((geometric ? col + .5 : col + .23 + .54 * random.NextDouble()) * (right - left) / divisions);
                int cy = top + (int)((geometric ? row + .5 : row + .23 + .54 * random.NextDouble()) * (bottom - top) / divisions);
                int center = 3 * (cy * width + cx);
                int radius = 2 * tileSize;
                double colorWeight = spacing * spacing / 46000;
                double acrossWeight = .8 * edge.Coherence;

                // A coherent edge raises the cost of extending a tile across it.
                for (int y = Math.Max(0, cy - radius); y < Math.Min(height, cy + radius + 1); y++)
                for (int x = Math.Max(0, cx - radius); x < Math.Min(width, cx + radius + 1); x++)
                {
                    int pixel = y * width + x;
                    int dx = x - cx, dy = y - cy;
                    double across = dx * edge.NormalX + dy * edge.NormalY;
                    double spatial = dx * dx + dy * dy + acrossWeight * across * across;
                    if (geometric) spatial = Math.Max(dx * dx, dy * dy);
                    if (spatial >= costs[pixel]) continue;

                    int error = 0;
                    for (int channel = 0; channel < 3; channel++)
                    {
                        int delta = colors[3 * pixel + channel] - colors[center + channel];
                        error += delta * delta;
                    }
                    float score = (float)(spatial + colorWeight * Math.Min(error, 45000));
                    if (score >= costs[pixel]) continue;
                    costs[pixel] = score;
                    owners[pixel] = tileCount;
                }
                tileCount++;
            }
        }

        var sums = new int[tileCount * 4];
        for (int pixel = 0; pixel < count; pixel++)
        {
            int tile = owners[pixel] * 4;
            for (int channel = 0; channel < 3; channel++)
                sums[tile + channel] += source[4 * pixel + channel];
            sums[tile + 3]++;
        }

        var palette = new byte[sums.Length];
        for (int tile = 0; tile < sums.Length; tile += 4)
        {
            if (sums[tile + 3] == 0) continue;
            double mean = (sums[tile] + sums[tile + 1] + sums[tile + 2]) / (3.0 * sums[tile + 3]);
            for (int channel = 0; channel < 3; channel++)
            {
                double value = (double)sums[tile + channel] / sums[tile + 3];
                palette[tile + channel] = (byte)Math.Clamp(value + .24 * (value - mean), 0, 255);
            }
        }

        var output = new byte[source.Length];
        byte[] seam = profile switch { 4 => [0, 0, 0], 2 => [176, 222, 246], 3 => [0, 0, 0], _ => [255, 255, 255] };
        // Scale the seams with the image dimensions.
        double seamScale = profile switch
        {
            4 => 155, // Wider leading for the large stained-glass panes.
            3 => 350, // Preserve the small geometric tiles at desktop size.
            2 => 830,
            _ => sunflower ? 285 : 360
        };
        int seamWidth = Math.Max(1, (int)Math.Round(Math.Max(width, height) / seamScale));
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            int pixel = y * width + x;
            int tile = owners[pixel];
            bool grout = false;
            for (int offset = 1; offset <= seamWidth && !grout; offset++)
                grout = (x + offset < width && owners[pixel + offset] != tile)
                    || (y + offset < height && owners[pixel + offset * width] != tile);

            for (int channel = 0; channel < 3; channel++)
                output[4 * pixel + channel] = grout ? seam[channel] : palette[tile * 4 + channel];
            output[4 * pixel + 3] = source[4 * pixel + 3];
        }
        return output;
    }

    private static byte[] SmoothColors(byte[] source, int width, int height, int radius)
    {
        var colors = new byte[width * height * 3];
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        for (int channel = 0; channel < 3; channel++)
        {
            int sum = 0;
            for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
            {
                int sx = Math.Clamp(x + dx * radius, 0, width - 1);
                int sy = Math.Clamp(y + dy * radius, 0, height - 1);
                sum += source[4 * (sy * width + sx) + channel];
            }
            colors[3 * (y * width + x) + channel] = (byte)(sum / 9);
        }
        return colors;
    }

    private static (double Detail, double NormalX, double NormalY, double Coherence) MeasureEdges(
        byte[] colors, int width, int height, int left, int top, int right, int bottom, int tileSize)
    {
        int step = Math.Max(1, tileSize / 12);
        double xx = 0, xy = 0, yy = 0;
        int samples = 0;
        for (int y = top; y < bottom; y += step)
        for (int x = left; x < right; x += step)
        {
            int west = 3 * (y * width + Math.Max(0, x - step));
            int east = 3 * (y * width + Math.Min(width - 1, x + step));
            int north = 3 * (Math.Max(0, y - step) * width + x);
            int south = 3 * (Math.Min(height - 1, y + step) * width + x);
            for (int channel = 0; channel < 3; channel++)
            {
                int gx = colors[east + channel] - colors[west + channel];
                int gy = colors[south + channel] - colors[north + channel];
                xx += gx * gx;
                xy += gx * gy;
                yy += gy * gy;
            }
            samples += 3;
        }
        double energy = xx + yy;
        double directionality = Math.Sqrt((xx - yy) * (xx - yy) + 4 * xy * xy);
        double angle = .5 * Math.Atan2(2 * xy, xx - yy);
        double detail = Math.Sqrt(energy / samples);
        double coherence = directionality / (energy + 1) * Math.Min(1, detail / 12);
        return (detail, Math.Cos(angle), Math.Sin(angle), coherence);
    }
}
