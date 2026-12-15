using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
namespace IIgsWallpaperStudio;

internal static class CreativeSelfTest
{
    private static void Check(bool ok,string message){if(!ok)throw new InvalidDataException(message);}
    public static string Run()
    {
        const int w=192,h=128;
        byte[] input=new byte[w*h*4];
        for(int y=0;y<h;y++)for(int x=0;x<w;x++){
            int i=(y*w+x)*4;input[i]=(byte)(x*255/(w-1));input[i+1]=(byte)(y*255/(h-1));input[i+2]=(byte)((x+y)*255/(w+h-2));input[i+3]=255;
        }
        var src=BitmapSource.Create(w,h,96,96,PixelFormats.Bgra32,null,input,w*4);src.Freeze();
        var old=ImageConverter.Convert(src,2,1,0,24);
        var natural=CreativeFilters.Resize(CreativeFilters.Apply(src,0,1),2);
        Check(ReferenceEquals(src,CreativeFilters.Apply(src,0,1)),"No Filter must bypass artistic preprocessing.");
        var baseline=ApfEncoder.EncodeDeskMakerNative(NaturalPhoto.Adjust(old,8,90,90,120),1,1);
        var result=ApfEncoder.EncodeDeskMakerNative(NaturalPhoto.Adjust(natural,8,90,90,120),1,1);
        Check(baseline.AsSpan().SequenceEqual(result),"Natural mode differs from 3.9 baseline.");
        var outputs=new HashSet<string>();
        var sourceBefore=new byte[input.Length];src.CopyPixels(sourceBefore,w*4,0);
        for(int f=0;f<9;f++){
            Check(ReferenceEquals(src,CreativeFilters.Apply(src,f,0)),"Zero-strength filter must be identity.");
            var styled=CreativeFilters.Apply(src,f,1);
            Check(styled.PixelWidth==w&&styled.PixelHeight==h,"Incorrect filter dimensions.");
            if(f==5){var gray=new byte[w*h*4];styled.CopyPixels(gray,w*4,0);for(int i=0;i<gray.Length;i+=4)Check(gray[i]==gray[i+1]&&gray[i+1]==gray[i+2],"Grayscale stage contains chroma.");}
            if (f == 7)
            {
                var inverted = new byte[input.Length];
                styled.CopyPixels(inverted, w * 4, 0);
                for (int i = 0; i < inverted.Length; i++)
                    Check(inverted[i] == (i % 4 == 3 ? input[i] : 255 - input[i]), "Incorrect inverted channel.");
            }
            if (f == 8)
            {
                var ink = new byte[input.Length];
                styled.CopyPixels(ink, w * 4, 0);
                for (int i = 0; i < ink.Length; i += 4)
                    Check(ink[i] == ink[i + 1] && ink[i] == ink[i + 2] && ink[i + 3] == input[i + 3],
                        "Line drawing must be monochrome at full strength and preserve alpha.");
                Check(ink[0] == 0 && ink[^4] == 255, "Line drawing must contain black ink and white paper.");
            }
            var bytes=f==0?result:ApfEncoder.EncodeDeskMakerNative(NaturalPhoto.Adjust(CreativeFilters.Resize(styled,2),8,90,90,120),1,1);
            Check(bytes.Length==33449,"Unexpected APF length.");
            var (decoded,_)=ApfInspector.Inspect(bytes);
            Check(decoded.PixelWidth==640&&decoded.PixelHeight==200,"APF decode dimensions incorrect.");
            outputs.Add(System.Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)));
        }
        var noDither = ApfEncoder.EncodeDeskMakerNative(natural, 0, 1);
        var ditherOutputs = new HashSet<string>();
        var apfPixels = new byte[640 * 200 * 4];
        var previewPixels = new byte[apfPixels.Length];
        for (int mode = 0; mode <= 5; mode++)
        {
            var bytes = ApfEncoder.EncodeDeskMakerNative(natural, mode, 1);
            Check(bytes.Length == 33449, "Unexpected APF length for dithering mode.");
            var (decoded, _) = ApfInspector.Inspect(bytes);
            Check(decoded.PixelWidth == 640 && decoded.PixelHeight == 200, "Dithered APF decode dimensions incorrect.");
            decoded.CopyPixels(apfPixels, 640 * 4, 0);
            DeskMakerNative.RenderPreview(natural, mode, 1).CopyPixels(previewPixels, 640 * 4, 0);
            Check(apfPixels.AsSpan().SequenceEqual(previewPixels), "Direct preview differs from the exported APF.");
            ditherOutputs.Add(System.Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)));
            if (mode >= 3)
                Check(noDither.AsSpan().SequenceEqual(ApfEncoder.EncodeDeskMakerNative(natural, mode, 0)),
                    "Zero dithering strength must match None.");
        }
        Check(ditherOutputs.Count == 6, "Expected six distinct dithering outputs on the synthetic reference.");
        var sourceAfter=new byte[input.Length];src.CopyPixels(sourceAfter,w*4,0);
        Check(sourceBefore.AsSpan().SequenceEqual(sourceAfter),"Source pixels were altered.");
        Check(outputs.Count==9,"Expected nine distinct filter outputs on synthetic reference.");
        CheckInkContours();
        CheckManualCrop();
        CheckOrientation();
        foreach(int fit in new[]{0,1}){var image=CreativeFilters.Resize(src,fit);Check(image.PixelWidth==640&&image.PixelHeight==200,"Fit dimensions incorrect.");}
        return "PASS — Natural/Stretch output is byte-identical to the 3.9 code path.\nPASS — All nine styles generated distinct, decodable 33,449-byte APFs.\nPASS — All six dithering modes generated distinct APFs that match the direct preview.\nPASS — Zero-strength filters preserve the source.\nPASS — Filters run at source dimensions before SHR resizing.\nPASS — Crop and fit return 640 × 200.\n\nThis is a synthetic software test, not a physical IIGS visual test.";
    }

    private static void CheckManualCrop()
    {
        const int width = 24, height = 16;
        var pixels = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                int i = (y * width + x) * 4;
                pixels[i] = (byte)x;
                pixels[i + 1] = (byte)y;
                pixels[i + 3] = 255;
            }

        var source = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, width * 4);
        source.Freeze();
        var area = new System.Windows.Int32Rect(4, 3, 16, 10);
        var crop = CropRegion.Apply(source, area);
        Check(crop.PixelWidth == 16 && crop.PixelHeight == 10, "Crop dimensions do not match the selected region.");
        var selected = new byte[16 * 10 * 4];
        crop.CopyPixels(selected, 16 * 4, 0);
        Check(selected[0] == 4 && selected[1] == 3 && selected[^4] == 19 && selected[^3] == 12,
            "Crop pixels do not match the selected region.");
        Check(CropRegion.Map(area, width, height, 48, 32) == new System.Windows.Int32Rect(8, 6, 32, 20),
            "Prepared artwork crop should use the same relative frame.");
        Check(CropRegion.Map(new System.Windows.Int32Rect(23, 15, 1, 1), width, height, 2, 2)
            == new System.Windows.Int32Rect(1, 1, 1, 1), "A tiny edge crop should stay inside the artwork.");
    }

    private static void CheckOrientation()
    {
        const int width = 5, height = 3, stride = width * 4;
        var pixels = new byte[stride * height];
        for (int i = 0; i < pixels.Length; i += 4)
        {
            pixels[i] = (byte)(i / 4);
            pixels[i + 3] = 255;
        }
        var source = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, stride);
        source.Freeze();

        var clockwise = new ImageOrientation(1, 0);
        var rotated = clockwise.Apply(source, null);
        Check(rotated.PixelWidth == height && rotated.PixelHeight == width, "Quarter turn should swap the image dimensions.");
        var bytes = new byte[pixels.Length];
        rotated.CopyPixels(bytes, height * 4, 0);
        for (int y = 0; y < width; y++)
            for (int x = 0; x < height; x++)
                Check(bytes[(y * height + x) * 4] == pixels[((height - 1 - x) * width + y) * 4],
                    "Clockwise rotation should preserve each source pixel.");

        var tilted = new ImageOrientation(3, -12.5);
        var area = new System.Windows.Int32Rect(1, 1, 2, 3);
        var cropped = tilted.Apply(source, area);
        var fullThenCropped = CropRegion.Apply(tilted.Apply(source, null), area);
        var actual = new byte[area.Width * area.Height * 4];
        var expected = new byte[actual.Length];
        cropped.CopyPixels(actual, area.Width * 4, 0);
        fullThenCropped.CopyPixels(expected, area.Width * 4, 0);
        Check(actual.AsSpan().SequenceEqual(expected), "A straightened crop should match the same area of the straightened image.");
        for (int i = 3; i < actual.Length; i += 4)
            Check(actual[i] == 255, "Straightening an opaque image should preserve opacity.");
    }

    private static void CheckInkContours()
    {
        const int width = 96, height = 48;
        var source = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int index = (y * width + x) * 4;
                byte tone = x < width / 2 ? (byte)255 : (byte)100;
                source[index] = source[index + 1] = source[index + 2] = tone;
                source[index + 3] = 255;
            }
        }
        const int grain = (10 * width + 10) * 4;
        source[grain] = source[grain + 1] = source[grain + 2] = 222;
        var ink = InkDrawing.Apply(source, width, height);
        Check(ink[grain] == 255 && ink[grain + 4] == 255, "An isolated speck should stay white.");
        for (int y = 0; y < height; y++)
        {
            int edge = (y * width + width / 2) * 4;
            Check(Math.Min(ink[edge - 4], ink[edge]) == 0, "A strong contour should form a continuous line.");
            Check(ink[(y * width + width - 1) * 4] == 255, "Flat middle tones should become white paper.");
        }
    }
}
