using OpenFileDialog = Microsoft.Win32.OpenFileDialog;
using SaveFileDialog = Microsoft.Win32.SaveFileDialog;
using MessageBox = System.Windows.MessageBox;
using Microsoft.Win32;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
namespace IIgsWallpaperStudio;
public partial class DeveloperWindow : Window
{
    private BitmapSource? loaded;
    private bool changingMode;
    private BitmapSource? converted;
    // The exact APF bytes represented by the current preview.
    private byte[]? previewApf;
    private readonly System.Windows.Threading.DispatcherTimer previewTimer = new() { Interval = TimeSpan.FromMilliseconds(180) };
    private long revision;
    private bool busy;
    private bool pending;
    private readonly MainWindow main;

    public DeveloperWindow(MainWindow main)
    {
        this.main = main;
        InitializeComponent();
        MainBlendPreview.IsChecked = main.UseBlendedPreview;
        previewTimer.Tick += (_, _) => { previewTimer.Stop(); _ = RenderAsync(); };
    }

    private void MainBlendPreview_Changed(object sender, RoutedEventArgs e) =>
        main.SetBlendedPreview(((System.Windows.Controls.CheckBox)sender).IsChecked == true);

    internal void SetImageToolsEnabled(bool canUseImage, bool hasPreparedArtwork)
    {
        PreparedButton.IsEnabled = ReferenceButton.IsEnabled = SaveFilteredButton.IsEnabled = canUseImage;
        SaveSafe2Button.IsEnabled = canUseImage;
        ClearPreparedButton.IsEnabled = canUseImage && hasPreparedArtwork;
    }

    private async void Prepared_Click(object sender, RoutedEventArgs e) => await main.OpenPreparedAsync(this);
    private void ClearPrepared_Click(object sender, RoutedEventArgs e) => main.ClearPrepared();
    private void Reference_Click(object sender, RoutedEventArgs e) => main.CompareWithReference(this);
    private async void SaveFiltered_Click(object sender, RoutedEventArgs e) => await main.SaveFilteredAsync(this);

    private async void SaveSafe2_Click(object sender, RoutedEventArgs e) =>
        await main.SaveForSafe2Async(this, Safe2ExportStatus);

    private async void SelfTest_Click(object sender, RoutedEventArgs e)
    {
        var button=sender as System.Windows.Controls.Button;
        if(button is not null)button.IsEnabled=false;
        try { string report=await System.Threading.Tasks.Task.Run(CreativeSelfTest.Run); MessageBox.Show(report,"Creative Edition self-test"); }
        catch(Exception ex){MessageBox.Show(ex.Message,"Self-test failed",MessageBoxButton.OK,MessageBoxImage.Error);}
        finally{if(button is not null)button.IsEnabled=true;}
    }
    private void Numeric_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.Enter && sender is System.Windows.Controls.TextBox box)
        { box.GetBindingExpression(System.Windows.Controls.TextBox.TextProperty)?.UpdateSource(); e.Handled = true; }
    }
    private void CancelPreview()
    { revision++; pending=false; previewTimer.Stop(); }

    private void Open_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Filter = "Images|*.jpg;*.jpeg;*.png;*.bmp;*.tif;*.tiff|All files|*.*" };
        if (dlg.ShowDialog() != true) return;
        try { var b = new BitmapImage(); b.BeginInit(); b.CacheOption=BitmapCacheOption.OnLoad; b.UriSource=new Uri(dlg.FileName); b.EndInit(); b.Freeze(); loaded=b; previewApf=null; converted=null; ConvertAndPreview(); }
        catch (Exception ex) { MessageBox.Show(ex.Message, "Unable to open image", MessageBoxButton.OK, MessageBoxImage.Error); }
    }
    private void Settings_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (changingMode || ModeCombo is null || PaletteCombo is null) return;
        int palette = PaletteComboId;
        int targetMode = palette == 2 || palette == 5 || palette == 6 || palette == 7 || palette == 8 || palette == 9 || palette == 10 || palette == 11 || palette == 12 || palette == 13 || (palette == 14 || palette == 15 || palette == 16 || (palette == 17 || (palette == 18 || (palette == 19 || (palette == 20 || (palette == 21 || (palette == 22 || (palette == 23 || palette == 24)))))))) ? 0 : palette == 3 ? 1 : ModeComboId;
        if (targetMode != ModeComboId)
        {
            changingMode = true;
            ModeComboId = targetMode;
            changingMode = false;
        }
        if (loaded is not null) ConvertAndPreview();
    }
    private void Enhancement_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (loaded is not null && PaletteComboId == 10 && FitCombo is not null && DitherCombo is not null) ConvertAndPreview();
    }
    private void Natural_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    { if (loaded is not null && (PaletteComboId == 11 || PaletteComboId == 12 || PaletteComboId == 13 || (PaletteComboId == 14 || PaletteComboId == 15 || PaletteComboId == 16 || (PaletteComboId == 17 || (PaletteComboId == 18 || (PaletteComboId == 19 || (PaletteComboId == 20 || (PaletteComboId == 21 || (PaletteComboId == 22 || (PaletteComboId == 23 || PaletteComboId == 24))))))))) && DiffusionSlider is not null) ConvertAndPreview(); }
    private void Preview_Changed(object sender, RoutedEventArgs e)
    { if (previewApf is not null && (PaletteComboId == 11 || PaletteComboId == 12 || PaletteComboId == 13 || (PaletteComboId == 14 || PaletteComboId == 15 || PaletteComboId == 16 || (PaletteComboId == 17 || (PaletteComboId == 18 || (PaletteComboId == 19 || (PaletteComboId == 20 || (PaletteComboId == 21 || (PaletteComboId == 22 || (PaletteComboId == 23 || PaletteComboId == 24)))))))))) { var (decoded, _) = ApfInspector.Inspect(previewApf); Preview.Source = BlendPreview?.IsChecked == true ? NaturalPhoto.Blend(decoded) : decoded; } }
    private void Preset_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (DiffusionSlider is null || PhotoPresetId < 0) return;
        var presets = new (int B,int C,int S,int G,int D)[] {(0,80,65,115,75),(0,70,50,120,65),(0,100,115,100,65),(0,125,80,100,50),(0,85,0,110,75)};
        var p=presets[PhotoPresetId];
        BrightnessSlider.Value=p.B; ContrastSlider.Value=p.C; SaturationSlider.Value=p.S; GammaSlider.Value=p.G; DiffusionSlider.Value=p.D;
        if(PaletteComboId!=14 && PaletteComboId!=15 && PaletteComboId!=16 && PaletteComboId!=17 && PaletteComboId!=18 && PaletteComboId!=19 && PaletteComboId!=20 && PaletteComboId!=21 && PaletteComboId!=22 && PaletteComboId!=23 && PaletteComboId!=24) PaletteComboId=13; DitherComboId=1; ConvertAndPreview();
    }
    private void Calibration_Click(object sender, RoutedEventArgs e)
    {
        byte[] data=new byte[640*200*4];
        int[,] tones={{70,40,30},{110,65,45},{155,95,65},{190,130,95},{220,165,125},{245,205,170},{255,225,200},{255,240,225}};
        for(int y=0;y<200;y++) for(int x=0;x<640;x++) {
            int i=(y*640+x)*4; int gray=x*255/639;
            for(int c=0;c<3;c++) data[i+c]=(byte)(y<100?gray:tones[x/80,2-c]);
            data[i+3]=255;
        }
        var image=BitmapSource.Create(640,200,96,96,PixelFormats.Bgra32,null,data,2560); image.Freeze();
        loaded=image; if(PaletteComboId!=14 && PaletteComboId!=15 && PaletteComboId!=16 && PaletteComboId!=17 && PaletteComboId!=18 && PaletteComboId!=19 && PaletteComboId!=20 && PaletteComboId!=21 && PaletteComboId!=22 && PaletteComboId!=23 && PaletteComboId!=24) PaletteComboId=13; FitComboId=2; ConvertAndPreview();
    }
    private void ComparePhoto_Click(object sender, RoutedEventArgs e)
    {
        if(loaded is null || Preview.Source is null || pending || busy) { MessageBox.Show("Open a photo and wait for its preview first."); return; }
        var grid=new System.Windows.Controls.Grid();
        grid.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition()); grid.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition());
        var left=new System.Windows.Controls.StackPanel(); var right=new System.Windows.Controls.StackPanel();
        left.Children.Add(new System.Windows.Controls.TextBlock {Text="Original"}); right.Children.Add(new System.Windows.Controls.TextBlock {Text="Converted preview"});
        left.Children.Add(new System.Windows.Controls.Image {Source=loaded,Height=420,Stretch=Stretch.Uniform}); right.Children.Add(new System.Windows.Controls.Image {Source=Preview.Source,Height=420,Stretch=Stretch.Uniform});
        System.Windows.Controls.Grid.SetColumn(right,1);grid.Children.Add(left);grid.Children.Add(right);
        StudioTheme.ApplyTo(new Window {Title="Photo comparison",Owner=this,Width=1000,Height=510,Content=grid}).Show();
    }
    private void ConvertAndPreview()
    {
        if (loaded is null) return;
        revision++; pending=true;
        PreviewInfo.Text = "Updating preview";
        previewTimer.Stop(); previewTimer.Start();
    }
    private async System.Threading.Tasks.Task RenderAsync()
    {
        if (busy || !pending || loaded is null) return;
        busy=true; pending=false;
        long token=revision;
        var source=loaded;
        int fit=FitComboId, d=DitherComboId, mode=ModeComboId, p=PaletteComboId;
        double enhancement=EnhancementSlider.Value, brightness=BrightnessSlider.Value, contrast=ContrastSlider.Value, saturation=SaturationSlider.Value, gamma=GammaSlider.Value, diffusion=DiffusionSlider.Value/100;
        double influence=InfluenceSlider.Value/100, neutral=NeutralSlider.Value/100, noise=NoiseSlider.Value/100;
        try
        {
            var result=await System.Threading.Tasks.Task.Run(() => {
                var image=ImageConverter.Convert(source,fit,d,mode,p);
                var bytes=p==24 ? ApfEncoder.EncodeDeskMakerNative(NaturalPhoto.Adjust(image,brightness,contrast,saturation,gamma),d,diffusion) : p==23 ? ApfEncoder.EncodeAtlasPhoto(NaturalPhoto.Adjust(image,brightness,contrast,saturation,gamma),d,0,true,diffusion,influence:influence,neutral:neutral,noise:noise,reconstruction:true) : (p==11 || p==12 || p==13 || (p == 14 || p == 15 || p == 16 || (p == 17 || (p == 18 || (p == 19 || (p == 20 || (p == 21 || p == 22))))))) ? ApfEncoder.EncodeAtlasPhoto(NaturalPhoto.Adjust(image,brightness,contrast,saturation,gamma),d,25,true,diffusion,p==12,p==13,influence,neutral,noise,(p == 14 || p == 15 || p == 16 || (p == 17 || (p == 18 || (p == 19 || (p == 20 || (p == 21 || p == 22)))))),p==15 || p==16 || (p==17 || (p == 18 || (p == 19 || (p == 20 || (p == 21 || p == 22))))),p==16 || (p==17 || (p == 18 || (p == 19 || (p == 20 || (p == 21 || p == 22))))),(p==17 || (p == 18 || (p == 19 || (p == 20 || (p == 21 || p == 22))))),(p == 18 || (p == 19 || (p == 20 || (p == 21 || p == 22)))),(p == 19 || (p == 20 || (p == 21 || p == 22))),(p == 20 || (p == 21 || p == 22)),(p == 21 || p == 22),p==22) : p==10 ? ApfEncoder.EncodeAtlasPhoto(image,d,enhancement) : p==9 ? ApfEncoder.EncodeAtlasPhoto(image,d) : ApfEncoder.Encode(image,p==1,p==2?4:p==3?16:p==4?2:0,p==5||p==7||p==8,p==6);
                var (decoded, _)=ApfInspector.Inspect(bytes);
                return (image,bytes,decoded);
            });
            if(token!=revision) return;
            converted=result.image; previewApf=result.bytes;
            Preview.Source=(p==24 || p==23 || p==11 || p==12 || p==13 || (p == 14 || p == 15 || p == 16 || (p == 17 || (p == 18 || (p == 19 || (p == 20 || (p == 21 || p == 22))))))) && BlendPreview.IsChecked==true ? NaturalPhoto.Blend(result.decoded) : result.decoded;
            PreviewInfo.Text=$"APF round-trip preview: {result.decoded.PixelWidth} × {result.decoded.PixelHeight} — {result.bytes.Length:N0} bytes";
        }
        catch(Exception ex) { if(token==revision) { previewApf=null; PreviewInfo.Text="Conversion failed"; MessageBox.Show(ex.Message,"Conversion error"); } }
        finally { busy=false; if(pending && !previewTimer.IsEnabled) _=RenderAsync(); }
    }
    private byte[] EncodeCurrent()
    {
        if (converted is null) throw new InvalidOperationException("No converted image.");
        int p = PaletteComboId;
        if(p==24) return ApfEncoder.EncodeDeskMakerNative(NaturalPhoto.Adjust(converted, BrightnessSlider.Value, ContrastSlider.Value, SaturationSlider.Value, GammaSlider.Value), DitherComboId, DiffusionSlider.Value/100);
        if(p==23) return ApfEncoder.EncodeAtlasPhoto(NaturalPhoto.Adjust(converted, BrightnessSlider.Value, ContrastSlider.Value, SaturationSlider.Value, GammaSlider.Value), DitherComboId, 0, true, DiffusionSlider.Value/100, influence:InfluenceSlider.Value/100, neutral:NeutralSlider.Value/100, noise:NoiseSlider.Value/100, reconstruction:true);
        if (p == 11 || p == 12 || p == 13 || (p == 14 || p == 15 || p == 16 || (p == 17 || (p == 18 || (p == 19 || (p == 20 || (p == 21 || p == 22))))))) return ApfEncoder.EncodeAtlasPhoto(NaturalPhoto.Adjust(converted, BrightnessSlider.Value, ContrastSlider.Value, SaturationSlider.Value, GammaSlider.Value), DitherComboId, 25, true, DiffusionSlider.Value / 100,p==12,p==13,InfluenceSlider.Value/100,NeutralSlider.Value/100,NoiseSlider.Value/100,(p == 14 || p == 15 || p == 16 || (p == 17 || (p == 18 || (p == 19 || (p == 20 || (p == 21 || p == 22)))))),p==15 || p==16 || (p==17 || (p == 18 || (p == 19 || (p == 20 || (p == 21 || p == 22))))),p==16 || (p==17 || (p == 18 || (p == 19 || (p == 20 || (p == 21 || p == 22))))),(p==17 || (p == 18 || (p == 19 || (p == 20 || (p == 21 || p == 22))))),(p == 18 || (p == 19 || (p == 20 || (p == 21 || p == 22)))),(p == 19 || (p == 20 || (p == 21 || p == 22))),(p == 20 || (p == 21 || p == 22)),(p == 21 || p == 22),p==22);
        return p == 10 ? ApfEncoder.EncodeAtlasPhoto(converted, DitherComboId, EnhancementSlider?.Value ?? 55) : p == 9 ? ApfEncoder.EncodeAtlasPhoto(converted, DitherComboId) : ApfEncoder.Encode(converted, p == 1, p == 2 ? 4 : p == 3 ? 16 : p == 4 ? 2 : 0, p == 5 || p == 7 || p == 8, p == 6);
    }
    private void TestPattern_Click(object sender, RoutedEventArgs e)
    {
        CancelPreview(); loaded=null;
        try
        {
            // Four horizontal bands. Each band forces a different 2-bit
            // pixel value (0..3). Every consecutive four pixels then show
            // palette entries [8+k,12+k,0+k,4+k] in hardware order.
            const int w=640,h=200;
            var pixels=new byte[w*h*4];
            for(int y=0;y<h;y++) for(int x=0;x<w;x++)
            {
                int index=PixelMapping.PaletteIndex640(x, y/50);
                var c=PaletteConfig.Fixed[index];
                int p=(y*w+x)*4;
                pixels[p]=(byte)(c.B*17);pixels[p+1]=(byte)(c.G*17);
                pixels[p+2]=(byte)(c.R*17);pixels[p+3]=255;
            }
            var wb=new WriteableBitmap(w,h,96,96,PixelFormats.Bgra32,null);
            wb.WritePixels(new Int32Rect(0,0,w,h),pixels,w*4,0);
            wb.Freeze();
            loaded=null;
            changingMode=true;
            ModeComboId=0;
            PaletteComboId=6;
            DitherComboId=0;
            changingMode=false;
            converted=wb;
            var encoded=EncodeCurrent();
            previewApf=encoded;
            var (decoded,report)=ApfInspector.Inspect(encoded);
            Preview.Source=decoded;
            PreviewInfo.Text="640-mode 16-entry palette diagnostic — APF round-trip";
            MessageBox.Show("The four horizontal bands select 2-bit values 0, 1, 2, 3. " +
                "Within each band, the four adjacent pixels address palette groups " +
                "$8-$B, $C-$F, $0-$3, $4-$7. Export this test pattern and compare " +
                "the Windows preview with DeskMaker.\n\n" + report,
                "640-mode palette diagnostic", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch(Exception ex){MessageBox.Show(ex.Message,"Test pattern error");}
    }
    private void ColorChart_Click(object sender, RoutedEventArgs e)
    {
        CancelPreview(); loaded=null;
        try
        {
            // Encode a simple, deterministic color chart using the same
            // 640-mode pixel groups as the photographic converter.
            const int w = 640, h = 200;
            var pixels = new byte[w*h*4];
            // Four horizontal bands use all four local values, while vertical
            // blocks provide a second check on phase-dependent color access.
            for (int y=0; y<h; y++) for (int x=0; x<w; x++)
            {
                int local = (y/50 + x/160) % 4;
                int index = PixelMapping.PaletteIndex640(x,local);
                var c = PaletteConfig.Working[index];
                int off=(y*w+x)*4;
                pixels[off]=(byte)(c.B*17);
                pixels[off+1]=(byte)(c.G*17);
                pixels[off+2]=(byte)(c.R*17);
                pixels[off+3]=255;
            }
            var bmp = new WriteableBitmap(w,h,96,96,PixelFormats.Bgra32,null);
            bmp.WritePixels(new Int32Rect(0,0,w,h),pixels,w*4,0);
            bmp.Freeze();
            var encoded = ApfEncoder.Encode(bmp,workingPalette:true);
            converted = bmp;
            previewApf = encoded;
            var (preview,report)=ApfInspector.Inspect(encoded);
            Preview.Source=preview;
            PreviewInfo.Text="Six-color reference palette calibration chart — APF round-trip";
            var dlg=new SaveFileDialog {FileName="color_calibration.image",Filter="APF image|*.image|All files|*.*",AddExtension=false};
            if(dlg.ShowDialog()==true)
            {
                File.WriteAllBytes(dlg.FileName,encoded);
                File.WriteAllText(dlg.FileName+".inspection.txt",report);
                MessageBox.Show("Saved calibration image and inspection report. Import the .image as PNT $C0, auxiliary $0002. Compare the colors in DeskMaker to this preview.\n\nThis test does not prove DeskMaker honors the embedded palette.","Color calibration chart");
            }
        }
        catch(Exception ex){MessageBox.Show(ex.Message,"Color chart error");}
    }
    private void SolidColorTest_Click(object sender, RoutedEventArgs e)
    {
        CancelPreview(); loaded=null;
        try
        {
            // Four identical palette groups. Every horizontal phase sees the
            // same set of four colors, removing alternating phase colors.
            const int w=640, h=200;
            var swatches = new (byte R, byte G, byte B)[]
            {
                (15,0,0), (0,15,0), (0,0,15), (15,15,0)
            };
            var palette = new (byte R, byte G, byte B)[16];
            for (int i=0;i<16;i++) palette[i]=swatches[i%4];
            byte[] pixels = new byte[w*h*4];
            for(int y=0;y<h;y++) for(int x=0;x<w;x++)
            {
                var c=swatches[y/50];
                int off=(y*w+x)*4;
                pixels[off]=(byte)(c.B*17);
                pixels[off+1]=(byte)(c.G*17);
                pixels[off+2]=(byte)(c.R*17);
                pixels[off+3]=255;
            }
            var bmp=new WriteableBitmap(w,h,96,96,PixelFormats.Bgra32,null);
            bmp.WritePixels(new Int32Rect(0,0,w,h),pixels,w*4,0);
            bmp.Freeze();
            byte[] encoded=ApfEncoder.Encode(bmp,calibrationPalette:palette);
            var (decoded,report)=ApfInspector.Inspect(encoded);
            converted=bmp;
            loaded=null;
            previewApf=encoded;
            Preview.Source=decoded;
            PreviewInfo.Text="Solid RGBY bands — APF round-trip (640 × 200)";
            var dlg=new SaveFileDialog {FileName="solid_rgby_test.image",Filter="APF image|*.image|All files|*.*",AddExtension=false};
            if(dlg.ShowDialog()==true)
            {
                File.WriteAllBytes(dlg.FileName,encoded);
                File.WriteAllText(dlg.FileName+".inspection.txt",report);
                MessageBox.Show("Saved solid RGBY test and inspection report.\n\n"+
                    "Expected bands top to bottom: RED, GREEN, BLUE, YELLOW. "+
                    "Import the .image as ProDOS PNT $C0, aux $0002, then load through DeskMaker. "+
                    "Compare Crossrunner with the displayed preview. "+
                    "This test deliberately repeats the four colors in all pixel groups.",
                    "Solid color calibration");
            }
        }
        catch(Exception ex){MessageBox.Show(ex.Message,"Solid color test error",MessageBoxButton.OK,MessageBoxImage.Error);}
    }
    private void ByteAtlas_Click(object sender, RoutedEventArgs e)
    {
        CancelPreview(); loaded=null;
        try
        {
            byte[] bytes = ApfEncoder.EncodeByteAtlas();
            var (decoded, report) = ApfInspector.Inspect(bytes);
            loaded = null;
            converted = null;
            previewApf = bytes;
            Preview.Source = decoded;
            PreviewInfo.Text = "256-byte atlas: row = high hex digit, column = low hex digit";
            var dlg = new SaveFileDialog
            {
                Title = "Save 256-byte APF atlas",
                FileName = "byte_atlas_00_FF.image",
                Filter = "APF picture (*.image)|*.image|All files|*.*"
            };
            if (dlg.ShowDialog() == true)
            {
                File.WriteAllBytes(dlg.FileName, bytes);
                File.WriteAllText(dlg.FileName + ".inspection.txt", report);
                var legend = new System.Text.StringBuilder();
                legend.AppendLine("Apple IIGS 640-mode packed-byte atlas, Version 1.9");
                legend.AppendLine("Grid: 16 columns x 16 rows; each cell 40 x 12 pixels.");
                legend.AppendLine("Row 0 = $00-$0F; row 1 = $10-$1F; ... row 15 = $F0-$FF.");
                legend.AppendLine("Each cell has a black top and left border. Interior repeats its byte.");
                legend.AppendLine("The last 8 image rows are black. $66 is row 6, column 6 (zero-based).");
                legend.AppendLine("Pixel group decoding: four 2-bit values, from high bits to low bits.");
                legend.AppendLine("Observe actual colors in DeskMaker; the Windows preview may show subpixel stripes.");
                legend.AppendLine("Do not assume 256 unique colors: many bytes produce similar visual mixtures.");
                for (int row = 0; row < 16; row++)
                {
                    for (int col = 0; col < 16; col++)
                        legend.Append($"${row * 16 + col:X2}" + (col == 15 ? "" : "  "));
                    legend.AppendLine();
                }
                File.WriteAllText(dlg.FileName + ".legend.txt", legend.ToString());
                MessageBox.Show("Saved the APF atlas, inspection report and a grid legend. " +
                    "Import only the .image file as PNT $C0 / aux $0002. " +
                    "Send a Crossrunner screenshot to compare with the preview.",
                    "256-byte atlas saved", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Atlas export error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void ReferenceOrangeTest_Click(object sender, RoutedEventArgs e)
    {
        CancelPreview(); loaded=null;
        try
        {
            byte[] bytes = ApfEncoder.EncodeReferenceByteBands();
            var (decoded, report) = ApfInspector.Inspect(bytes);
            loaded = null;
            converted = null;
            previewApf = bytes;
            Preview.Source = decoded;
            PreviewInfo.Text = "Reference-byte test: $00 / $44 / $66 / $FF (top to bottom)";
            var save = new SaveFileDialog
            {
                Title = "Save reference-byte calibration APF",
                FileName = "reference_orange_test.image",
                Filter = "APF picture (*.image)|*.image|All files|*.*"
            };
            if (save.ShowDialog() == true)
            {
                File.WriteAllBytes(save.FileName, bytes);
                File.WriteAllText(save.FileName + ".inspection.txt", report +
                    "\nExpected raw bytes by 50-row band: $00, $44, $66, $FF.\n" +
                    "$66 was sampled from the orange area of the original 4802-byte wallpaper.\n" +
                    "On the IIGS, alternating red/yellow subpixels may blend visually to orange.\n");
                MessageBox.Show("Saved reference-byte test. Import as PNT $C0 / aux $0002. " +
                    "The third band ($66) is the important orange test. " +
                    "The Windows APF preview may show red/yellow stripes rather than perceived orange.",
                    "Version 1.8 reference test", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Reference test error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void RawPaletteTest_Click(object sender, RoutedEventArgs e)
    {
        CancelPreview(); loaded=null;
        try
        {
            var folder = new System.Windows.Forms.FolderBrowserDialog
            {
                Description = "Choose a folder for the two raw-pixel APF calibration files"
            };
            if (folder.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
            var colors = new (byte R, byte G, byte B)[]
            {
                (0,0,0), (15,0,0), (0,15,0), (15,15,15)
            };
            var repeated = new (byte R, byte G, byte B)[16];
            for (int i=0; i<16; i++) repeated[i] = colors[i%4];
            var tests = new (string Name, (byte R,byte G,byte B)[] Palette)[]
            {
                ("raw_working_palette.image", PaletteConfig.Working),
                ("raw_repeated_palette.image", repeated)
            };
            foreach (var test in tests)
            {
                byte[] bytes = ApfEncoder.EncodeRaw640Bands(test.Palette);
                string file = Path.Combine(folder.SelectedPath, test.Name);
                File.WriteAllBytes(file, bytes);
                var (_, report) = ApfInspector.Inspect(bytes);
                File.WriteAllText(file + ".inspection.txt", report);
            }
            MessageBox.Show("Created two raw-pixel APF files and inspection reports.\n\n" +
                "Both have four horizontal bands with literal 2-bit pixel values 0, 1, 2, 3 (top to bottom). " +
                "Only their embedded palettes differ. Import each as PNT $C0 / aux $0002 and compare in DeskMaker. " +
                "Do not expect the colors to match the file names; that is what we are measuring.",
                "Raw palette diagnostics");
        }
        catch (Exception ex) { MessageBox.Show(ex.Message, "Raw palette test error", MessageBoxButton.OK, MessageBoxImage.Error); }
    }

    private void GroupTests_Click(object sender, RoutedEventArgs e)
    {
        CancelPreview(); loaded=null;
        // Create four separately labeled test APFs. Each file highlights one
        // horizontal pixel phase and exercises local values 0..3 vertically.
        var folder = new System.Windows.Forms.FolderBrowserDialog { Description = "Choose a folder for four 640-mode palette tests" };
        if (folder.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
        try
        {
            for (int phase = 0; phase < 4; phase++)
            {
                const int w = 640, h = 200;
                byte[] pixels = new byte[w * h * 4];
                for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int local = y / 50;
                    // The other phases are local index zero, to preserve a
                    // visible baseline. They are not necessarily black.
                    int idx = PixelMapping.PaletteIndex640(x, x % 4 == phase ? local : 0);
                    var c = PaletteConfig.Fixed[idx];
                    int off = (y * w + x) * 4;
                    pixels[off] = (byte)(c.B * 17);
                    pixels[off+1] = (byte)(c.G * 17);
                    pixels[off+2] = (byte)(c.R * 17);
                    pixels[off+3] = 255;
                }
                var bmp = new WriteableBitmap(w,h,96,96,PixelFormats.Bgra32,null);
                bmp.WritePixels(new Int32Rect(0,0,w,h),pixels,w*4,0);
                bmp.Freeze();
                var encoded = ApfEncoder.Encode(bmp, positionPalette:true);
                var (_, report) = ApfInspector.Inspect(encoded);
                string basename = $"phase{phase}_desktop.image";
                File.WriteAllBytes(Path.Combine(folder.SelectedPath,basename),encoded);
                File.WriteAllText(Path.Combine(folder.SelectedPath,basename+".inspection.txt"),report);
            }
            File.WriteAllText(Path.Combine(folder.SelectedPath,"TEST_INSTRUCTIONS.txt"),
                "IIGS Wallpaper Studio 1.3 isolated phase tests\r\n"+
                "Import each .image separately as ProDOS PNT $C0, aux $0002.\r\n"+
                "Each test highlights one of four horizontal pixel phases.\r\n"+
                "Four horizontal bands select local pixel values 0,1,2,3.\r\n"+
                "Compare the four files in DeskMaker; take one screenshot per file.\r\n"+
                "These patterns are diagnostics, not proof that the embedded APF palette is installed.\r\n");
            MessageBox.Show("Created four APF test images and reports in:\n"+folder.SelectedPath+
                "\n\nImport and test them one at a time. The filename indicates the pixel phase (0–3).",
                "Palette tests created");
        }
        catch(Exception ex) { MessageBox.Show(ex.Message,"Diagnostic export error"); }
    }
    private void Compare_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Title = "Select ORIGINAL working APF", Filter="APF images|*.image;*.image*|All files|*.*" };
        if(dlg.ShowDialog()!=true) return;
        string original=dlg.FileName;
        dlg = new OpenFileDialog { Title="Select GENERATED APF to compare", Filter="APF images|*.image;*.image*|All files|*.*" };
        if(dlg.ShowDialog()!=true) return;
        try
        {
            string report = ApfComparison.Compare(File.ReadAllBytes(original),File.ReadAllBytes(dlg.FileName));
            var save = new SaveFileDialog { FileName="apf_comparison.txt",Filter="Text report|*.txt" };
            if(save.ShowDialog()==true) File.WriteAllText(save.FileName,report);
            MessageBox.Show(report.Length>3000 ? report[..3000] : report,"APF comparison");
        }
        catch(Exception ex) { MessageBox.Show(ex.Message,"APF comparison error"); }
    }
    private void Inspect_Click(object sender, RoutedEventArgs e)
    {
        CancelPreview(); loaded=null;
        var dlg = new OpenFileDialog { Filter = "Apple Preferred image (*.image;*.image*)|*.image;*.image*|All files|*.*" };
        if (dlg.ShowDialog() != true) return;
        try
        {
            byte[] inspectedBytes = File.ReadAllBytes(dlg.FileName);
            var (preview, report) = ApfInspector.Inspect(inspectedBytes);
            previewApf = inspectedBytes;
            converted = null;
            Preview.Source = preview;
            PreviewInfo.Text = $"Decoded APF preview: {preview.PixelWidth} × {preview.PixelHeight}";
            string path = dlg.FileName + ".inspection.txt";
            File.WriteAllText(path, report);
            MessageBox.Show(report + "\nReport saved to: " + path, "APF inspection", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex) { MessageBox.Show(ex.Message, "APF inspection error", MessageBoxButton.OK, MessageBoxImage.Error); }
    }
    private async void Save_Click(object sender, RoutedEventArgs e)
    {
        previewTimer.Stop();
        while (busy || pending) { if (!busy) await RenderAsync(); else await System.Threading.Tasks.Task.Delay(40); }
        if (previewApf is null) { MessageBox.Show("Open an image or generate a test pattern first."); return; }
        var dlg = new SaveFileDialog { FileName = "desktop.image", Filter = "Apple Preferred image (*.image)|*.image|All files (*.*)|*.*", DefaultExt = "image", AddExtension = false };
        if (dlg.ShowDialog() != true) return;
        try
        {
            byte[] bytes = previewApf;
            File.WriteAllBytes(dlg.FileName, bytes);
            MessageBox.Show($"Apple Preferred Format export completed.\n\nFile: {System.IO.Path.GetFileName(dlg.FileName)}\nSize: {bytes.Length:N0} bytes\n\nProDOS file type: $C0\nAuxiliary type: $0002\n\nThis is a {Preview.Source?.Width ?? 640} × {Preview.Source?.Height ?? 200} APF image with a single palette and PackBytes-compressed scanlines. IMPORTANT: Windows cannot set ProDOS file type or auxiliary type. Set $C0/$0002 when transferring with CiderPress, or DeskMaker may not recognize the file.", "Export successful", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex) { MessageBox.Show(ex.Message, "Export error", MessageBoxButton.OK, MessageBoxImage.Error); }
    }

    private int ModeComboId
    {
        get => ModeCombo?.SelectedItem is System.Windows.Controls.ComboBoxItem item && int.TryParse(item.Tag as string, out int id) ? id : -1;
        set => ModeCombo.SelectedItem = ModeCombo.Items.OfType<System.Windows.Controls.ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == value.ToString());
    }

    private int PaletteComboId
    {
        get => PaletteCombo?.SelectedItem is System.Windows.Controls.ComboBoxItem item && int.TryParse(item.Tag as string, out int id) ? id : -1;
        set => PaletteCombo.SelectedItem = PaletteCombo.Items.OfType<System.Windows.Controls.ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == value.ToString());
    }

    private int FitComboId
    {
        get => FitCombo?.SelectedItem is System.Windows.Controls.ComboBoxItem item && int.TryParse(item.Tag as string, out int id) ? id : -1;
        set => FitCombo.SelectedItem = FitCombo.Items.OfType<System.Windows.Controls.ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == value.ToString());
    }

    private int DitherComboId
    {
        get => DitherCombo?.SelectedItem is System.Windows.Controls.ComboBoxItem item && int.TryParse(item.Tag as string, out int id) ? id : -1;
        set => DitherCombo.SelectedItem = DitherCombo.Items.OfType<System.Windows.Controls.ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == value.ToString());
    }

    private int PhotoPresetId
    {
        get => PhotoPreset?.SelectedItem is System.Windows.Controls.ComboBoxItem item && int.TryParse(item.Tag as string, out int id) ? id : -1;
        set => PhotoPreset.SelectedItem = PhotoPreset.Items.OfType<System.Windows.Controls.ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == value.ToString());
    }
}
