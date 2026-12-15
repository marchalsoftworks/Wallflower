namespace IIgsWallpaperStudio;

internal static class InkDrawing
{
    internal static byte[] Apply(byte[] source, int width, int height, bool emphasizeContours = false)
    {
        int count = width * height;
        var tone = new float[count];
        for (int i = 0; i < count; i++)
        {
            int p = i * 4;
            float luma = .0722f * source[p] + .7152f * source[p + 1] + .2126f * source[p + 2];
            tone[i] = 255 - (255 - luma) * source[p + 3] / 255;
        }

        float scale = Math.Clamp(Math.Max(width, height) / 768f, .75f, 1.75f);
        var fine = Blur(tone, width, height, .85f * scale);
        var coarse = Blur(tone, width, height, 2.25f * scale);
        var gradients = new float[count];
        var directions = new byte[count];
        int fineStep = (int)MathF.Round(scale);
        int coarseStep = (int)MathF.Round(3 * scale);
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                var (gx, gy) = Gradient(fine, width, height, x, y, fineStep);
                var (wideX, wideY) = Gradient(coarse, width, height, x, y, coarseStep);
                wideX *= .70f;
                wideY *= .70f;
                float magnitude = gx * gx + gy * gy;
                float wideMagnitude = wideX * wideX + wideY * wideY;
                if (wideMagnitude > magnitude)
                    (gx, gy, magnitude) = (wideX, wideY, wideMagnitude);

                int i = y * width + x;
                gradients[i] = MathF.Sqrt(magnitude);
                float ax = MathF.Abs(gx), ay = MathF.Abs(gy);
                directions[i] = ax * .4142f >= ay ? (byte)0 : ay * .4142f >= ax ? (byte)1 :
                    gx * gy >= 0 ? (byte)2 : (byte)3;
            }
        }

        var contours = new byte[count];
        var axes = new (int X, int Y)[] { (1, 0), (0, 1), (1, 1), (-1, 1) };
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int i = y * width + x;
                float magnitude = gradients[i];
                if (magnitude < 7) continue;
                var (dx, dy) = axes[directions[i]];
                // Thin each transition to its strongest point across the stroke.
                if (magnitude >= Sample(gradients, width, height, x + dx, y + dy) &&
                    magnitude > Sample(gradients, width, height, x - dx, y - dy))
                    contours[i] = magnitude >= 15 ? (byte)2 : (byte)1;
            }
        }
        KeepConnectedContours(contours, width, height, Math.Max(4, (int)MathF.Round(4 * scale)));

        var shoulders = new float[count];
        for (int i = 0; i < count; i++)
            if (contours[i] != 0)
                shoulders[i] = emphasizeContours
                    ? Math.Clamp((gradients[i] - 9) / 18, .38f, .94f)
                    : Math.Clamp((gradients[i] - 20) / 29, 0, .88f);

        var inked = new byte[source.Length];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int i = y * width + x;
                float ink = contours[i] != 0 ? Math.Clamp((gradients[i] + 1) / 12, .70f, 1) : 0;
                // Only stronger contours get a wider stroke.
                ink = Math.Max(ink, Math.Max(
                    Math.Max(Sample(shoulders, width, height, x - 1, y), Sample(shoulders, width, height, x + 1, y)),
                    Math.Max(Sample(shoulders, width, height, x, y - 1), Sample(shoulders, width, height, x, y + 1))));
                float shadow = Math.Clamp((31 - fine[i]) / 10, 0, 1) * Math.Clamp((41 - coarse[i]) / 14, 0, 1);
                float texture = Math.Clamp((coarse[i] - fine[i] - 11) / 14, 0, 1) *
                    Math.Clamp((120 - coarse[i]) / 62, 0, 1) * .85f;
                int p = i * 4;
                byte paper = (byte)MathF.Round(255 * (1 - Math.Max(ink, Math.Max(shadow, texture))));
                inked[p] = inked[p + 1] = inked[p + 2] = paper;
            }
        }
        return inked;
    }

    private static (float X, float Y) Gradient(float[] pixels, int width, int height, int x, int y, int step) =>
        (Sample(pixels, width, height, x + step, y) - Sample(pixels, width, height, x - step, y),
         Sample(pixels, width, height, x, y + step) - Sample(pixels, width, height, x, y - step));

    private static float Sample(float[] pixels, int width, int height, int x, int y) =>
        pixels[Math.Clamp(y, 0, height - 1) * width + Math.Clamp(x, 0, width - 1)];

    private static float[] Blur(float[] pixels, int width, int height, float sigma)
    {
        int radius = (int)MathF.Floor(2.5f * sigma + .5f);
        var weights = new float[2 * radius + 1];
        float total = 0;
        for (int d = -radius; d <= radius; d++)
        {
            float weight = MathF.Exp(-d * d / (2 * sigma * sigma));
            weights[d + radius] = weight;
            total += weight;
        }
        for (int i = 0; i < weights.Length; i++)
            weights[i] /= total;

        var horizontal = new float[pixels.Length];
        var blurred = new float[pixels.Length];
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
                for (int d = -radius; d <= radius; d++)
                    horizontal[y * width + x] += weights[d + radius] * pixels[y * width + Math.Clamp(x + d, 0, width - 1)];
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
                for (int d = -radius; d <= radius; d++)
                    blurred[y * width + x] += weights[d + radius] * horizontal[Math.Clamp(y + d, 0, height - 1) * width + x];
        return blurred;
    }

    private static void KeepConnectedContours(byte[] contours, int width, int height, int minimumLength)
    {
        var component = new int[contours.Length];
        for (int i = 0; i < contours.Length; i++)
        {
            if (contours[i] is not (1 or 2)) continue;
            int length = 1;
            bool hasStrongPoint = contours[i] == 2;
            component[0] = i;
            contours[i] = 3;
            for (int head = 0; head < length; head++)
            {
                int pixel = component[head], x = pixel % width, y = pixel / width;
                for (int row = Math.Max(0, y - 1); row <= Math.Min(height - 1, y + 1); row++)
                {
                    for (int column = Math.Max(0, x - 1); column <= Math.Min(width - 1, x + 1); column++)
                    {
                        int neighbor = row * width + column;
                        if (contours[neighbor] is not (1 or 2)) continue;
                        hasStrongPoint |= contours[neighbor] == 2;
                        contours[neighbor] = 3;
                        component[length++] = neighbor;
                    }
                }
            }
            if (!hasStrongPoint || length < minimumLength)
                for (int j = 0; j < length; j++)
                    contours[component[j]] = 0;
        }
    }
}
