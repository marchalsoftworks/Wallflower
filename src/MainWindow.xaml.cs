using CheckBox = System.Windows.Controls.CheckBox;
using System.Windows.Media.Animation;
using System.Reflection;
using System.Threading.Tasks;
using OpenFileDialog = Microsoft.Win32.OpenFileDialog;
using SaveFileDialog = Microsoft.Win32.SaveFileDialog;
using MessageBox = System.Windows.MessageBox;
using DataFormats = System.Windows.DataFormats;
using DragDropEffects = System.Windows.DragDropEffects;
using DragEventArgs = System.Windows.DragEventArgs;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
namespace IIgsWallpaperStudio;
public partial class MainWindow : Window
{
    private const int PreviewLongEdge = 900;
    private sealed record LoadedImage(string FileName, byte[] Bytes, int Width, int Height, BitmapSource Preview)
    {
        public BitmapSource FullImage(Int32Rect? crop = null, ImageOrientation orientation = default)
        {
            var source = Math.Max(Width, Height) <= PreviewLongEdge ? Preview : DecodeImage(Bytes);
            return orientation.Apply(source, crop);
        }

        public BitmapSource CropPreview(Int32Rect area, ImageOrientation orientation)
        {
            BitmapSource result = FullImage(area, orientation);
            double scale = Math.Min(1, PreviewLongEdge / (double)Math.Max(result.PixelWidth, result.PixelHeight));
            if (scale < 1)
                result = new TransformedBitmap(result, new ScaleTransform(scale, scale));

            // Keep the small preview without retaining the full decoded image.
            var pixels = new FormatConvertedBitmap(result, PixelFormats.Bgra32, null, 0);
            int stride = pixels.PixelWidth * 4;
            var data = new byte[stride * pixels.PixelHeight];
            pixels.CopyPixels(data, stride, 0);
            var preview = BitmapSource.Create(pixels.PixelWidth, pixels.PixelHeight, 96, 96,
                PixelFormats.Bgra32, null, data, stride);
            preview.Freeze();
            return preview;
        }
    }

    private LoadedImage? loaded, prepared;
    private BitmapSource? filtered, raw, blended;
    private readonly CropEditor cropEditor = new();
    private readonly FinderGuide finderGuide = new() { FillViewport = true };
    private Int32Rect? crop;
    private ImageOrientation cropOrientation;
    private BitmapSource? croppedOriginal, croppedPrepared;
    private bool editingCrop;
    private CropEditor.Aspect cropAspect = CropEditor.Aspect.Taller;
    private CropEditor.Aspect SelectedAspect => CropTall.IsChecked == true ? CropEditor.Aspect.Taller :
        CropFree.IsChecked == true ? CropEditor.Aspect.Free : CropEditor.Aspect.Standard;
    private void MatchShape(CropEditor.Aspect aspect)
    {
        if (aspect == CropEditor.Aspect.Taller) TallerShapeRadio.IsChecked = true;
        if (aspect == CropEditor.Aspect.Standard) StandardShapeRadio.IsChecked = true;
    }
    private BitmapSource? OriginalPreview => croppedOriginal ?? loaded?.Preview;
    private BitmapSource? PreparedPreview => croppedPrepared ?? prepared?.Preview;
    // Free crops keep their proportions. Uncropped images and IIGS-shaped crops fill the screen.
    private int OutputFit => crop is not null && cropAspect == CropEditor.Aspect.Free ? 1 : 2;
    private bool opening, exporting;
    private BitmapSource? cachedSource, cachedStyle;
    private int cachedChannel;
    private int cachedFilter=-1; private double cachedStrength=-1;
    private bool ready, applying, busy, pending;
    private long revision;
    private DeveloperWindow? developer;
    private readonly System.Windows.Threading.DispatcherTimer timer = new() { Interval=TimeSpan.FromMilliseconds(75) };
    private static readonly (int B,int C,int S,int G,int D)[] presets = {
        (0,100,100,100,100), (25,150,30,125,100), (-10,80,50,150,100), (5,105,120,110,100), (-20,125,100,100,100), (-18,150,75,100,100), (-50,150,150,85,100)
    };
    private static readonly string[] descriptions = {
        "No artistic processing. The original is passed to the IIGS conversion stage.", "Crisp pixel grid, reference-inspired palette, checker shading and inked contours.",
        "Chunky pixels, restricted reference-inspired palette and bold dark outlines.", "Richer saturation, stronger contrast and sharper photographic detail.",
        "Edge-aware smoothing, simplified shading and defined contours.", "Removes source color while preserving tonal detail.", "Warm golden-brown tones, softer contrast and some original color.",
        "Photographic negative with reversed RGB colors and preserved detail.",
        "Black ink contours and fine details against white, with deep shadows kept dark.",
        "Transforms your image into a colorful mosaic of irregular tiles separated by white grout."
    };
    private static readonly string[] gardenDescriptions = {
        descriptions[0],
        "Retro pixel shading with richer blues and greens and lighter checker patterns.",
        "Large pixel blocks and bold outlines with a limited retro palette.",
        "Deepens shadows and enhances color contrast and fine detail.",
        "Bold ink outlines frame broad areas of smooth, simplified color.",
        "High-contrast monochrome with deeper shadows and bright highlights.",
        "Soft golden tones, muted detail and a pale photo border.",
        "Intensifies contrast and saturation in the photographic negative.",
        "Simplified ink contours. At 100%, the IIGS output uses only black and white.",
        "Large irregular tiles with bold white grout."
    };
    private static readonly string[] monarchDescriptions =
    {
        descriptions[0],
        "Fine pixels, warm highlights and checker shading along contours.",
        "Broad blocks of color with deep black silhouettes.",
        "Enhances fine texture and separates warm highlights from shadows.",
        "Soft watercolor washes with layered highlights and defined edges.",
        "Detailed midtones with crisp highlights and deep veins.",
        "Amber highlights, warm shadows and muted olive greens.",
        "Cool photographic negative with enhanced fine detail.",
        "Solid black shadows and simplified contours on white.",
        "Irregular tiles with fine cream seams and smaller pieces near edges."
    };

    private static readonly string[] popDescriptions =
    {
        descriptions[0],
        "Arcade colors with pixel highlights and checker shadows.",
        "Chunky pixels, a neon palette and bold black outlines.",
        "Intensifies bright colors while keeping dark edges clean.",
        "Screen-printed color blocks with dark ink contours.",
        "Stepped gray tones separate adjacent blocks of color.",
        "Faded catalog colors with subtle paper grain.",
        "Bright negative colors with pale outlines and flat shading.",
        "Clean outlines around shapes on white.",
        "Geometric tiles with dark seams and smaller tiles around details."
    };

    private void UpdateDescription()
    {
        int index = FilterComboId;
        if (index < 0) return;
        var labels = ChannelChoiceId switch
        {
            1 => gardenDescriptions,
            2 => monarchDescriptions,
            3 => popDescriptions,
            _ => descriptions
        };
        FilterInfo.Text = index == 10 ? ChannelChoiceId switch {
            0 => "Black newspaper dots on white, sized by brightness.",
            1 => "Layered color dots with soft offset-print shading.",
            2 => "Coarse color dots with deep ink shadows.",
            3 => "Comic dots over bold, saturated colors.",
            _ => "Worn black ink on warm cream paper."
        } : ChannelChoiceId == 4 && index > 0 ? new [] {"", "Fine pixel shading with patterned tones.", "Chunky shapes and flat color bands.", "Rich pigments with strong dark contours.", "Soft watercolor washes with ink accents.", "Textured gray washes and deep shadows.", "Faded ochre and aged paper.", "Cool inverted washes with pale contours.", "High contrast ink on white.", "Irregular stained glass with dark seams."}[index] : labels[index];
    }

    public MainWindow()
    {
        InitializeComponent();
        System.ComponentModel.DependencyPropertyDescriptor.FromProperty(
            System.Windows.Controls.TextBlock.TextProperty, typeof(System.Windows.Controls.TextBlock))
            .AddValueChanged(PreviewInfo, PreviewStatusChanged);
        Title = typeof(MainWindow).Assembly.GetCustomAttribute<AssemblyProductAttribute>()!.Product;
        CropHost.Content = cropEditor;
        FinderGuideHost.Content = finderGuide;
        FlavorCombo.ItemsSource = StudioTheme.Flavors;
        FlavorCombo.SelectedItem = StudioTheme.CurrentFlavor;
        ResetImageSettings();
        Viewport.TallerPreview = TallerShapeRadio.IsChecked == true;
        ready = true;
        Viewport.DisplayChanged += UpdateCaption;
        Closed += (_,_) => { idle.Stop(); timer.Stop(); };
        idle.Tick += (_,_) =>
        {
            idle.Stop();
            if (!WantsProof || raw is null || pending) return;
            proofRequested = pending = true;
            UpdateCaption();
            _ = RenderAsync();
        };
        timer.Tick += (_,_)=> { timer.Stop(); _=RenderAsync(); };
    }
    private async void Open_Click(object sender, RoutedEventArgs e) => await OpenImageAsync(false);
    internal Task OpenPreparedAsync(Window owner) => OpenImageAsync(true, owner);
    private void Flavor_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (ready && FlavorCombo.SelectedItem is StudioTheme.Flavor flavor)
            StudioTheme.SelectFlavor(flavor);
    }

    private string? GetDroppedImagePath(DragEventArgs e)
    {
        if (editingCrop || opening || exporting || (e.AllowedEffects & DragDropEffects.Copy) == 0)
            return null;

        return e.Data.GetData(DataFormats.FileDrop, autoConvert: false) is string[] { Length: 1 } paths
            ? paths[0]
            : null;
    }

    private void Image_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = GetDroppedImagePath(e) is null ? DragDropEffects.None : DragDropEffects.Copy;
        e.Handled = true;
    }

    private async void Image_Drop(object sender, DragEventArgs e)
    {
        string? path = GetDroppedImagePath(e);
        e.Effects = path is null ? DragDropEffects.None : DragDropEffects.Copy;
        e.Handled = true;
        if (path is not null)
            await ImportImageAsync(path, asPrepared: false, owner: this);
    }

    private async Task OpenImageAsync(bool asPrepared, Window? owner = null)
    {
        if (editingCrop || opening || exporting) return;
        owner ??= this;
        if (asPrepared && loaded is null)
        {
            MessageBox.Show(owner, "Open the original photograph first.");
            return;
        }

        var dialog = new OpenFileDialog
        {
            FilterIndex = 2,
            Filter = "Images|*.jpg;*.jpeg;*.png;*.bmp;*.tif;*.tiff;*.gif;*.webp|All files|*.*"
        };
        if (dialog.ShowDialog(owner) == true)
            await ImportImageAsync(dialog.FileName, asPrepared, owner);
    }

    private async Task ImportImageAsync(string path, bool asPrepared, Window owner)
    {
        if (editingCrop || opening || exporting) return;

        // Keep keyboard focus on Open Image while the opening flag guards against another import.
        opening = true;
        UpdateSaveButton();
        try
        {
            var source = await Task.Run(() => LoadImage(path));
            if (asPrepared)
            {
                var artworkCrop = GetPreparedCrop(source);
                var orientation = cropOrientation;
                var artworkPreview = artworkCrop is { } area
                    ? await Task.Run(() => source.CropPreview(area, orientation))
                    : null;
                prepared = source;
                croppedPrepared = artworkPreview;
                StrengthSlider.IsEnabled = false;
                PreparedInfo.Text = "Using prepared artwork: " + source.FileName;
            }
            else
            {
                loaded = source;
                ExportStatus.Text = string.Empty;
                crop = null;
                cropOrientation = default;
                croppedOriginal = croppedPrepared = null;
                cropAspect = CropEditor.Aspect.Taller;
                cachedSource = cachedStyle = null;
                ResetImageSettings();
                SourceInfo.Text = $"{source.FileName} · {source.Width} × {source.Height}";
            }
            filtered = null;
            Queue();
        }
        catch (Exception ex)
        {
            MessageBox.Show(owner.IsLoaded ? owner : this, ex.Message, asPrepared ? "Unable to open prepared artwork" : "Unable to open image");
        }
        finally
        {
            opening = false;
            UpdateSaveButton();
        }
    }

    private static LoadedImage LoadImage(string path)
    {
        byte[] bytes = File.ReadAllBytes(path);
        using var stream = new MemoryStream(bytes, writable: false);
        var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.OnDemand);
        var frame = decoder.Frames[0];
        int width = frame.PixelWidth;
        int height = frame.PixelHeight;
        var preview = DecodeImage(bytes,
            width >= height && width > PreviewLongEdge ? PreviewLongEdge : 0,
            height > width && height > PreviewLongEdge ? PreviewLongEdge : 0);
        return new LoadedImage(Path.GetFileName(path), bytes, width, height, preview);
    }

    private static BitmapSource DecodeImage(byte[] bytes, int width = 0, int height = 0)
    {
        using var stream = new MemoryStream(bytes, writable: false);
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.DecodePixelWidth = width;
        image.DecodePixelHeight = height;
        image.StreamSource = stream;
        image.EndInit();
        image.Freeze();
        return image;
    }

    private Int32Rect? GetPreparedCrop(LoadedImage artwork) =>
        crop is { } area && loaded is { } source
            ? MapArtworkCrop(area, source, artwork, cropOrientation)
            : null;

    private static Int32Rect MapArtworkCrop(Int32Rect area, LoadedImage source, LoadedImage artwork, ImageOrientation orientation)
    {
        var originalSize = orientation.Size(source.Width, source.Height);
        var artworkSize = orientation.Size(artwork.Width, artwork.Height);
        return CropRegion.Map(area, originalSize.Width, originalSize.Height, artworkSize.Width, artworkSize.Height);
    }

    private void Crop_Click(object sender, RoutedEventArgs e)
    {
        if (loaded is not { } source || editingCrop || opening || exporting) return;
        (cropAspect == CropEditor.Aspect.Free ? CropFree : cropAspect == CropEditor.Aspect.Taller ? CropTall : CropLock).IsChecked = true;
        StraightenSlider.Value = cropOrientation.Angle;
        cropEditor.Begin(source.Preview, source.Width, source.Height, crop, cropAspect, cropOrientation);
        editingCrop = true;
        CropHost.Visibility = CropTools.Visibility = Visibility.Visible;
        PreviewShapeControls.Visibility = NativeButton.Visibility = AutoQuality.Visibility = BlendCheck.Visibility = Preview.Visibility = PreviewTools.Visibility = CompareButton.Visibility = PreviewInfo.Visibility = Visibility.Collapsed;
        SettingsPanel.IsEnabled = false;
        UpdateSaveButton();
        UpdateFinderGuide();
        cropEditor.Focus();
    }

    private void CropLock_Changed(object sender, RoutedEventArgs e)
    {
        if (editingCrop) cropEditor.SetAspectLock(SelectedAspect);
    }

    private void Mirror_Click(object sender, RoutedEventArgs e)
    {
        cropEditor.Mirror();
        StraightenSlider.Value = cropEditor.Orientation.Angle;
    }

    private void RotateLeft_Click(object sender, RoutedEventArgs e) => cropEditor.Rotate(-1);
    private void RotateRight_Click(object sender, RoutedEventArgs e) => cropEditor.Rotate(1);

    private void Straighten_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (editingCrop) cropEditor.SetStraighten(e.NewValue);
    }

    private void ResetStraighten_Click(object sender, RoutedEventArgs e) => StraightenSlider.Value = 0;

    private async void ApplyCrop_Click(object sender, RoutedEventArgs e)
    {
        if (!editingCrop || opening || loaded is not { } source) return;
        var area = cropEditor.GetCrop();
        var orientation = cropEditor.Orientation;
        var artwork = prepared;
        var aspect = SelectedAspect;
        opening = true;
        CropTools.IsEnabled = CropHost.IsEnabled = false;
        try
        {
            var previews = await Task.Run(() =>
            {
                var original = source.CropPreview(area, orientation);
                var filteredArtwork = artwork is null ? null : artwork.CropPreview(
                    MapArtworkCrop(area, source, artwork, orientation), orientation);
                return (original, filteredArtwork);
            });
            cropAspect = aspect;
            MatchShape(aspect);
            SetCrop(area, previews.original, previews.filteredArtwork, orientation);
            FilteredRadio.IsChecked = true;
            CloseCropEditor();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Unable to apply crop");
        }
        finally
        {
            opening = false;
            CropTools.IsEnabled = CropHost.IsEnabled = true;
            UpdateSaveButton();
            if (editingCrop) cropEditor.Focus();
            else CropButton.Focus();
        }
    }

    private void CancelCrop_Click(object sender, RoutedEventArgs e) => CloseCropEditor();

    private void ClearCrop_Click(object sender, RoutedEventArgs e)
    {
        if (crop is not null && !editingCrop && !opening && !exporting)
        {
            SetCrop(null, null, null);
            CropButton.Focus();
        }
    }

    private void SetCrop(Int32Rect? area, BitmapSource? original, BitmapSource? artwork, ImageOrientation orientation = default)
    {
        crop = area;
        cropOrientation = orientation;
        croppedOriginal = original;
        croppedPrepared = artwork;
        if (area is null) cropAspect = CropEditor.Aspect.Taller;
        filtered = cachedSource = cachedStyle = null;
        Queue();
    }

    private void CloseCropEditor()
    {
        editingCrop = false;
        cropEditor.End();
        CropHost.Visibility = CropTools.Visibility = Visibility.Collapsed;
        Preview.Visibility = PreviewTools.Visibility = CompareButton.Visibility = PreviewInfo.Visibility = Visibility.Visible;
        SettingsPanel.IsEnabled = true;
        UpdateSaveButton();
        UpdateView();
        ScheduleProof();
        if (!opening) CropButton.Focus();
    }

    internal void ClearPrepared()
    {
        if (prepared is null || editingCrop || opening || exporting) return;
        prepared = null;
        croppedPrepared = null;
        PreparedInfo.Text = "";
        StrengthSlider.IsEnabled = FilterComboId != 0;
        filtered = null;
        Queue();
        UpdateSaveButton();
    }
    private void Numeric_GotKeyboardFocus(object sender, System.Windows.Input.KeyboardFocusChangedEventArgs e)
    {
        if (sender is System.Windows.Controls.TextBox box) box.SelectAll();
    }

    private void Numeric_KeyDown(object sender,System.Windows.Input.KeyEventArgs e)
    { if(e.Key==System.Windows.Input.Key.Enter && sender is System.Windows.Controls.TextBox box){box.GetBindingExpression(System.Windows.Controls.TextBox.TextProperty)?.UpdateSource();e.Handled=true;} }
    private void Channel_Click(object sender, RoutedEventArgs e)
    {
        foreach (CheckBox channel in Channels.Children)
            channel.IsChecked = ReferenceEquals(channel, sender);

        if (!ready || applying) return;
        UpdateDescription();
        if (prepared != null) return;
        filtered = null;
        Queue();
    }
    private void Filter_Changed(object sender,SelectionChangedEventArgs e)
    {
        if (!ready || applying) return;
        int filter = FilterComboId;
        if (filter < 0) return;
        applying = true;
        StrengthSlider.Value = 100;
        applying = false;
        prepared = null;
        croppedPrepared = null;
        PreparedInfo.Text = "";
        UpdateDescription();
        StrengthSlider.IsEnabled = filter != 0;
        filtered = null;
        Queue();
        UpdateSaveButton();
    }
    private void Adjustment_Changed(object sender,RoutedPropertyChangedEventArgs<double> e)
    {
        if (!ready || applying) return;
        if (sender == StrengthSlider) filtered = null;
        else if (sender != DiffusionSlider) MarkCustom();
        Queue();
    }
    private void Dither_Changed(object sender,SelectionChangedEventArgs e)
    {
        if (!ready || applying || DitherComboId < 0) return;
        applying = true;
        DiffusionSlider.Value = 100;
        applying = false;
        Queue();
    }
    private void MarkCustom(){applying=true;PresetComboId=7;applying=false;}
    private void Preset_Changed(object sender,SelectionChangedEventArgs e)
    { if(!ready||applying)return; int index=PresetComboId; if(index>=0&&index<presets.Length)ApplyPreset(index); }
    private void ApplyPreset(int index)
    {
        applying = true;
        SetPresetControls(index);
        applying = false;
        Queue();
    }

    private void SetPresetControls(int index)
    {
        var values = presets[index];
        PresetComboId = index;
        BrightnessSlider.Value = values.B;
        ContrastSlider.Value = values.C - 100;
        SaturationSlider.Value = SaturationPosition.FromPercent(values.S - 100);
        GammaSlider.Value = values.G;

    }

    private void ResetImageSettings()
    {
        applying = true;
        prepared = null;
        PreparedInfo.Text = "";
        FilterComboId = 0;
        FilterInfo.Text = descriptions[0];
        StrengthSlider.Value = 100;
        StrengthSlider.IsEnabled = false;
        SetPresetControls(0);
        DiffusionSlider.Value = 100;
        DitherComboId = 1;
        BlendCheck.IsChecked = true;
        AutoQuality.IsChecked = true;
        OriginalRadio.IsChecked = true;

        // Dropping a file can leave a numeric entry focused with uncommitted text.
        if (System.Windows.Input.Keyboard.FocusedElement is System.Windows.Controls.TextBox box && IsAncestorOf(box))
            box.GetBindingExpression(System.Windows.Controls.TextBox.TextProperty)?.UpdateTarget();
        applying = false;
    }

    private void Reset_Click(object sender,RoutedEventArgs e){ApplyPreset(0);}
    private void View_Changed(object sender,RoutedEventArgs e){if(ready&&!applying){UpdateView(); ScheduleProof();}}

    internal bool UseBlendedPreview { get; private set; } = true;

    internal void SetBlendedPreview(bool enabled)
    {
        if (UseBlendedPreview == enabled) return;
        UseBlendedPreview = enabled;
        UpdateView();
    }

    private void FinderOverlay_Changed(object sender, RoutedEventArgs e)
    {
        if (ready) UpdateFinderGuide();
    }

    private void FinderWindow_Changed(object sender, RoutedEventArgs e)
    {
        if (ready) UpdateFinderGuide();
    }

    private void UpdateFinderGuide()
    {
        bool enabled = FinderOverlayCheck.IsChecked == true;
        bool sample = FinderWindowCheck.IsChecked == true;
        FinderOverlayCheck.IsEnabled = loaded is not null;
        bool showFinder = editingCrop || ConvertedRadio.IsChecked == true;
        FinderOverlayCheck.Visibility = showFinder ? Visibility.Visible : Visibility.Collapsed;
        FinderWindowCheck.Visibility = showFinder && enabled ? Visibility.Visible : Visibility.Collapsed;
        FinderGuideHost.Visibility = enabled && !editingCrop && ConvertedRadio.IsChecked == true && Preview.Source is not null
            ? Visibility.Visible
            : Visibility.Collapsed;
        finderGuide.SetSampleWindow(sample);
        if (editingCrop) cropEditor.SetFinderGuide(enabled, sample);
    }

    private bool proofRequested, proofReady;
    private void Blend_Changed(object sender, RoutedEventArgs e)
    {
        if (ready) SetBlendedPreview(BlendCheck.IsChecked == true);
    }
    private readonly System.Windows.Threading.DispatcherTimer idle = new();
    private long lastEdit;
    private bool WantsProof => IsLoaded && !editingCrop && ConvertedRadio.IsChecked == true &&
        AutoQuality.IsChecked == true && !proofReady && !proofRequested;

    private void ScheduleProof()
    {
        idle.Stop();
        if (!WantsProof || raw is null) return;
        idle.Interval = TimeSpan.FromMilliseconds(Math.Max(1, 500 - (Environment.TickCount64 - lastEdit)));
        idle.Start();
    }

    private void Quality_Changed(object sender, RoutedEventArgs e)
    {
        if (!ready || applying || loaded is null) return;
        if (AutoQuality.IsChecked == true) ScheduleProof();
        else Queue();
    }

    private void PreviewShape_Changed(object sender, RoutedEventArgs e)
    {
        if (ready) Viewport.TallerPreview = sender == TallerShapeRadio;
    }

    private void UpdateCaption()
    {
        if (ConvertedRadio.IsChecked != true || loaded is null || editingCrop) return;
        string label = proofReady ? "Full-quality APF" : proofRequested ? "Quick preview · rendering full quality…" : "Quick preview";
        PreviewInfo.Text = raw is null ? "Updating IIGS preview" :
            label;
        PreviewStatusChanged(this, EventArgs.Empty);
    }

    private void Native_Click(object sender, RoutedEventArgs e)
    {
        if (Preview.Source is null) return;
        var picture = new System.Windows.Controls.Image { Stretch = Stretch.Fill, SnapsToDevicePixels = true };
        picture.SetBinding(System.Windows.Controls.Image.SourceProperty,
            new System.Windows.Data.Binding("Source") { Source = Preview });
        RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.NearestNeighbor);
        var dialog = new Window {
            Owner = this, Title = "100% Native Preview · 640 × 400 · Esc to close",
            SizeToContent = SizeToContent.WidthAndHeight, ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, UseLayoutRounding = true,
            Content = picture
        };
        void SizeFor(DpiScale dpi)
        {
            picture.Width = 640 / dpi.DpiScaleX;
            picture.Height = 400 / dpi.DpiScaleY;
        }
        SizeFor(VisualTreeHelper.GetDpi(this));
        dialog.SourceInitialized += (_,_) => SizeFor(VisualTreeHelper.GetDpi(dialog));
        dialog.DpiChanged += (_,e) => SizeFor(e.NewDpi);
        dialog.KeyDown += (_,e) => { if (e.Key == System.Windows.Input.Key.Escape) dialog.Close(); };
        StudioTheme.ApplyTo(dialog).ShowDialog();
    }

    private void UpdateView(){
        bool native = ConvertedRadio.IsChecked == true && loaded is not null;
        Preview.Stretch = native ? Stretch.Fill : Stretch.Uniform;
        Viewport.Native = native;
        StandardShapeRadio.Content = crop != null && cropAspect == CropEditor.Aspect.Taller
            ? "Wide: Crossrunner (8:5) — Stretched" : "Wide: Crossrunner (8:5)";
        TallerShapeRadio.Content = crop != null && cropAspect == CropEditor.Aspect.Standard
            ? "Apple IIGS Monitor (4:3) — Squeezed" : "Apple IIGS Monitor (4:3)";
        PreviewShapeControls.Visibility = editingCrop ? Visibility.Collapsed : native ? Visibility.Visible : Visibility.Hidden;
        NativeButton.Visibility = AutoQuality.Visibility = BlendCheck.Visibility = editingCrop ? Visibility.Collapsed : native ? Visibility.Visible : Visibility.Hidden;
        NativeButton.IsEnabled = raw is not null;
        if (!native) RenderOptions.SetBitmapScalingMode(Preview, FilteredRadio.IsChecked==true && prepared is null && (FilterComboId==1||FilterComboId==2) ? BitmapScalingMode.NearestNeighbor : BitmapScalingMode.HighQuality);
        if (loaded is null)
        {
            Preview.Source = null;
            PreviewInfo.Text = "Drop an image here or click Open Image";
        }
        else if (OriginalRadio.IsChecked == true)
        {
            Preview.Source = OriginalPreview;
            PreviewInfo.Text = crop is { } area
                ? $"Original (cropped) · {area.Width} × {area.Height}"
                : $"Original · {loaded.Width} × {loaded.Height}";
        }
        else if(FilteredRadio.IsChecked==true){Preview.Source=filtered;PreviewInfo.Text=(filtered is null || raw is null)?"Updating filtered preview…":$"Filtered · {filtered.PixelWidth} × {filtered.PixelHeight} · before IIGS conversion{(prepared is null?"":" · prepared artwork")}";}
        else { Preview.Source = UseBlendedPreview ? blended : raw; UpdateCaption(); }
        UpdateFinderGuide();
    }
    private bool pulsing;
    private void PreviewStatusChanged(object? sender, EventArgs e)
    {
        bool active = PreviewInfo.Text.StartsWith("Updating ", StringComparison.Ordinal)
            || (AutoQuality.IsChecked == true && PreviewInfo.Text.StartsWith("Quick preview", StringComparison.Ordinal));
        if (active == pulsing) return;
        pulsing = active;
        SaveButton.IsEnabled = CanSaveDesktop;
        PreviewInfo.BeginAnimation(UIElement.OpacityProperty, active ? new DoubleAnimation(
            1, .5, TimeSpan.FromMilliseconds(750))
        {
            AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
        } : null);
    }

    private void Queue()
    {
        idle.Stop(); lastEdit = Environment.TickCount64;
        if(loaded is null)return; proofRequested = proofReady = false; revision++; pending=true; raw=blended=null; UpdateSaveButton();
        UpdateView(); timer.Stop();timer.Start();
    }
    private double RenderContrast => ContrastSlider.Value + 100;
    private double RenderSaturation => SaturationPosition.ToPercent(SaturationSlider.Value) + 100;

    private async Task RenderAsync()
    {
        if (busy || exporting || !pending || OriginalPreview is not { } source) return;
        busy=true;pending=false;long token=revision;var preparedSource=PreparedPreview;
        int channel = ChannelChoiceId;
        int fit=OutputFit, d=DitherComboId, filter=FilterComboId;
        double strength=StrengthSlider.Value/100,b=BrightnessSlider.Value,c=RenderContrast,s=RenderSaturation,g=GammaSlider.Value,diff=DiffusionSlider.Value/100;
        bool proof = proofRequested;
        var original = loaded!;
        var artwork = prepared;
        var region = crop;
        var orientation = cropOrientation;
        var artworkRegion = artwork is null ? null : GetPreparedCrop(artwork);
        var existing=ReferenceEquals(cachedSource,source)&&cachedChannel==channel&&cachedFilter==filter&&cachedStrength==strength?cachedStyle:null;
        try{
            var result=await Task.Run(()=>{
                var styled = proof
                    ? artwork?.FullImage(artworkRegion, orientation) ??
                        CreativeFilters.Apply(original.FullImage(region, orientation), filter, strength, channel)
                    : preparedSource ?? existing ?? CreativeFilters.Apply(source, filter, strength, channel);
                var adjusted = PrepareWallpaper(styled, fit, b, c, s, g);
                var converted = ApfInspector.Inspect(ApfEncoder.EncodeDeskMakerNative(adjusted, d, diff, s == 0 || (artwork is null && CreativeFilters.UsesNeutralPalette(filter, strength, channel)), artwork is null && filter == 6 && channel != 3 ? strength : 0)).Preview;
                var rawPreview = NativeViewport.DoubleRows(converted);
                var blendedPreview = NativeViewport.DoubleRows(NaturalPhoto.Blend(converted));
                blendedPreview.Freeze();
                var adjustedPreview = AdjustFiltered(styled, b, c, s, g);
                return (rawPreview, blendedPreview, styled, adjustedPreview);
            });
            if (!proof && ReferenceEquals(source, OriginalPreview) && preparedSource is null)
            {
                cachedSource = source;
                cachedChannel = channel;
                cachedFilter = filter;
                cachedStrength = strength;
                cachedStyle = result.styled;
            }
            if (token != revision) return;
            proofReady = proof; proofRequested = false;
            filtered = result.adjustedPreview;
            raw = result.rawPreview;
            blended = result.blendedPreview;
            UpdateView();
            if (!proof) ScheduleProof();
        }
        catch (Exception ex)
        {
            if (token != revision) return;
            proofRequested = proofReady = false;
            if (proof && raw is not null)
            {
                AutoQuality.IsChecked = false;
                MessageBox.Show(this, ex.Message, "Full quality unavailable · using Quick Preview");
                return;
            }
            filtered = raw = blended = null;
            UpdateView();
            PreviewInfo.Text = "Preview failed";
            MessageBox.Show(this, ex.Message, "Preview error");
        }
        finally
        {
            busy = false;
            if (pending && !timer.IsEnabled) _ = RenderAsync();
        }
    }

    private static BitmapSource AdjustFiltered(BitmapSource styled, double brightness, double contrast,
        double saturation, double gamma)
    {
        if (brightness == 0 && contrast == 100 && saturation == 100 && gamma == 100)
            return styled;
        var adjusted = NaturalPhoto.Adjust(styled, brightness, contrast, saturation, gamma);
        adjusted.Freeze();
        return adjusted;
    }

    private static BitmapSource PrepareWallpaper(BitmapSource styled, int fit,
        double brightness, double contrast, double saturation, double gamma)
    {
        var resized = CreativeFilters.Resize(styled, fit);
        return NaturalPhoto.Adjust(resized, brightness, contrast, saturation, gamma);
    }

    private bool CanUseImage => loaded is not null && !editingCrop && !opening && !exporting;
    private bool CanSaveDesktop => CanUseImage && !pulsing;

    private void UpdateSaveButton()
    {
        bool canUseImage = CanUseImage;
        SaveButton.IsEnabled = CanSaveDesktop;
        CropButton.IsEnabled = canUseImage;
        System.Windows.Controls.Grid.SetColumnSpan(CropButton, crop is null ? 3 : 1);
        CropButton.Content = crop is null ? "Crop" : "Edit Crop";
        ClearCropButton.Visibility = crop is null ? Visibility.Collapsed : Visibility.Visible;
        ClearCropButton.IsEnabled = canUseImage;
        OriginalRadio.Content = crop is null ? "Original" : "Original (cropped)";
        developer?.SetImageToolsEnabled(canUseImage, prepared is not null);
    }

    private void Compare_Click(object sender, RoutedEventArgs e)
    {
        var converted = UseBlendedPreview ? blended : raw;
        if (loaded is null || filtered is null || converted is null || editingCrop || opening || busy || pending)
        {
            MessageBox.Show(this, "Open an image and wait for the converted preview.");
            return;
        }

        var comparison = new ComparisonWindow(OriginalPreview!, filtered, converted, crop is not null) { Owner = this };
        StudioTheme.ApplyTo(comparison).ShowDialog();
    }
    internal void CompareWithReference(Window owner)
    {
        if(loaded is null||filtered is null||busy||pending){MessageBox.Show(owner,"Open an image and wait for its filtered preview.");return;}
        try{
            var useOriginal=ChannelChoiceId==4 && FilterComboId==0;
            var reference=useOriginal ? OriginalPreview! : ReferenceArt.LoadReference(FilterComboId, ChannelChoiceId);
            var grid=new System.Windows.Controls.Grid{Margin=new Thickness(12)};
            grid.ColumnDefinitions.Add(new ColumnDefinition());grid.ColumnDefinitions.Add(new ColumnDefinition());
            void Add(string title,BitmapSource image,int column){var panel=new System.Windows.Controls.DockPanel{Margin=new Thickness(6)};var label=new System.Windows.Controls.TextBlock{Text=title,Margin=new Thickness(0,0,0,8)};System.Windows.Controls.DockPanel.SetDock(label,System.Windows.Controls.Dock.Top);panel.Children.Add(label);var view=new System.Windows.Controls.Image{Source=image,Stretch=Stretch.Uniform};RenderOptions.SetBitmapScalingMode(view,BitmapScalingMode.NearestNeighbor);panel.Children.Add(view);System.Windows.Controls.Grid.SetColumn(panel,column);grid.Children.Add(panel);}
            Add(useOriginal ? "Original preview" : "Supplied style reference",reference,0);Add("Filtered preview · before IIGS conversion",filtered,1);
            StudioTheme.ApplyTo(new Window{Owner=owner,Title="Reference and filtered preview",Width=1200,Height=650,Content=grid}).ShowDialog();
        }catch(Exception ex){MessageBox.Show(owner,ex.Message,"Reference comparison unavailable");}
    }
    internal async Task SaveFilteredAsync(Window owner)
    {
        if (loaded is null || editingCrop || opening || exporting) return;
        var dialog = new SaveFileDialog
        {
            FileName = "filtered.png", Filter = "PNG image (*.png)|*.png", DefaultExt = "png", AddExtension = true
        };
        if (dialog.ShowDialog(owner) != true) return;

        string path = dialog.FileName;
        var source = loaded!;
        var artwork = prepared;
        var originalCrop = crop;
        var orientation = cropOrientation;
        var artworkCrop = artwork is null ? null : GetPreparedCrop(artwork);
        int channel = ChannelChoiceId;
        int filter = FilterComboId;
        double strength = StrengthSlider.Value / 100;
        double b = BrightnessSlider.Value, c = RenderContrast, s = RenderSaturation, g = GammaSlider.Value;
        await ExportAsync(() =>
        {
            var image = artwork?.FullImage(artworkCrop, orientation) ??
                CreativeFilters.Apply(source.FullImage(originalCrop, orientation), filter, strength, channel);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(AdjustFiltered(image, b, c, s, g)));
            using var file = File.Create(path);
            encoder.Save(file);
        }, owner);
    }

    private void Developer_Click(object sender, RoutedEventArgs e)
    {
        if (developer is not null)
        {
            developer.Activate();
            return;
        }
        developer = new DeveloperWindow(this) { Owner = this };
        developer.Closed += (_, _) => developer = null;
        UpdateSaveButton();
        developer.Show();
    }
    private async void Save_Click(object sender, RoutedEventArgs e)
    {
        if (!CanSaveDesktop) return;
        await SaveWallpaperAsync(forSafe2: false, this, ExportStatus);
    }

    internal Task SaveForSafe2Async(Window owner, TextBlock status) =>
        SaveWallpaperAsync(forSafe2: true, owner, status);

    private async Task SaveWallpaperAsync(bool forSafe2, Window owner, TextBlock status)
    {
        if (loaded is null || editingCrop || opening || exporting) return;
        var source = loaded;
        string desktopName = Path.GetFileNameWithoutExtension(source.FileName);
        if (string.IsNullOrWhiteSpace(desktopName))
            desktopName = "desktop";
        // A dot within the original name could be read as a file extension by the dialog.
        if (desktopName.Contains('.'))
            desktopName += ".image";

        var dialog = forSafe2 ? new SaveFileDialog
        {
            FileName = AppleSingleWallpaper.NativeName + ".as",
            Filter = "SAFE2 AppleSingle file (*.as)|*.as",
            DefaultExt = "as",
            AddExtension = true
        } : new SaveFileDialog
        {
            FileName = desktopName,
            Filter = "Apple Preferred image (*.image)|*.image|All files (*.*)|*.*",
            DefaultExt = "image",
            AddExtension = true
        };
        if (dialog.ShowDialog(owner) != true) return;

        string path = dialog.FileName;
        var artwork = prepared;
        var originalCrop = crop;
        var orientation = cropOrientation;
        var artworkCrop = artwork is null ? null : GetPreparedCrop(artwork);
        int channel = ChannelChoiceId;
        int filter = FilterComboId;
        int fit = OutputFit;
        int dither = DitherComboId;
        double strength = StrengthSlider.Value / 100;
        double diffusion = DiffusionSlider.Value / 100;
        double brightness = BrightnessSlider.Value;
        double contrast = RenderContrast;
        double saturation = RenderSaturation;
        double gamma = GammaSlider.Value;
        if (await ExportAsync(() =>
        {
            var styled = artwork?.FullImage(artworkCrop, orientation) ??
                CreativeFilters.Apply(source.FullImage(originalCrop, orientation), filter, strength, channel);
            var adjusted = PrepareWallpaper(styled, fit, brightness, contrast, saturation, gamma);
            var bytes = ApfEncoder.EncodeDeskMakerNative(adjusted, dither, diffusion, saturation == 0 || (artwork is null && CreativeFilters.UsesNeutralPalette(filter, strength, channel)), artwork is null && filter == 6 && channel != 3 ? strength : 0);
            byte[] output = forSafe2 ? AppleSingleWallpaper.Wrap(bytes) : bytes;
            File.WriteAllBytes(path, output);
        }, owner, status))
        {
            status.Text = string.Empty;
        }
    }

    private async Task<bool> ExportAsync(Action write, Window? owner = null, TextBlock? status = null)
    {
        exporting = true;
        UpdateSaveButton();
        status ??= ExportStatus;
        status.Text = "Saving";
        try
        {
            await Task.Run(write);
            status.Text = string.Empty;
            return true;
        }
        catch (Exception ex)
        {
            status.Text = "Save failed";
            MessageBox.Show(owner is { IsLoaded: true } ? owner : this, ex.Message, "Export error");
            return false;
        }
        finally
        {
            exporting = false;
            UpdateSaveButton();
            if (pending && !timer.IsEnabled) _ = RenderAsync();
        }
    }

    // Tags preserve the existing filter variants and their reference artwork.
    private int ChannelChoiceId => int.Parse((string)Channels.Children.OfType<CheckBox>()
        .Single(channel => channel.IsChecked == true).Tag);

    private int FilterComboId
    {
        get => FilterCombo?.SelectedItem is System.Windows.Controls.ComboBoxItem item && int.TryParse(item.Tag as string, out int id) ? id : -1;
        set => FilterCombo.SelectedItem = FilterCombo.Items.OfType<System.Windows.Controls.ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == value.ToString());
    }

    private int DitherComboId
    {
        get => DitherCombo?.SelectedItem is System.Windows.Controls.ComboBoxItem item && int.TryParse(item.Tag as string, out int id) ? id : -1;
        set => DitherCombo.SelectedItem = DitherCombo.Items.OfType<System.Windows.Controls.ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == value.ToString());
    }

    private int PresetComboId
    {
        get => PresetCombo?.SelectedItem is System.Windows.Controls.ComboBoxItem item && int.TryParse(item.Tag as string, out int id) ? id : -1;
        set => PresetCombo.SelectedItem = PresetCombo.Items.OfType<System.Windows.Controls.ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == value.ToString());
    }
}
