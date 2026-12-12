using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using RelaxPhoto;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.FirstOrDefault() == "--render-benchmark")
            return RenderBenchmark.Run(args);

        var folder = Path.Combine(Path.GetTempPath(), $"RelaxPhotoTests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);
        try
        {
            foreach (var (culture, expectedTag) in new[] { ("zh-CN", "zh-Hans"), ("zh-SG", "zh-Hans"),
                ("zh-TW", "zh-Hant"), ("zh-HK", "zh-Hant"), ("ja-JP", "ja"), ("ko-KR", "ko"), ("en-GB", "en"), ("fr-FR", "en") })
                Check(MainWindow.SystemLanguage(System.Globalization.CultureInfo.GetCultureInfo(culture)) == expectedTag, culture);
            using var process = Process.GetCurrentProcess();
            Console.WriteLine($"OS {Environment.OSVersion}; CPU {Environment.GetEnvironmentVariable("PROCESSOR_IDENTIFIER")}; runtime {Environment.Version}");
            var fixture = MakeBitmap(3, 2, [
                1, 0, 0, 255, 2, 0, 0, 255, 3, 0, 0, 255,
                4, 0, 0, 255, 5, 0, 0, 255, 6, 0, 0, 255
            ]);
            string[] expected = ["123456", "321654", "654321", "456123", "142536", "415263", "635241", "362514"];
            for (int orientation = 1; orientation <= 8; orientation++)
            {
                var transformed = new TransformedBitmap(fixture, Photo.OrientationTransform(orientation));
                var bytes = new byte[24];
                transformed.CopyPixels(bytes, transformed.PixelWidth * 4, 0);
                Check(transformed.PixelWidth == (orientation >= 5 ? 2 : 3), $"EXIF {orientation} width");
                Check(string.Concat(bytes.Where((_, i) => i % 4 == 0)) == expected[orientation - 1],
                    $"EXIF {orientation} pixel order: {string.Concat(bytes.Where((_, i) => i % 4 == 0))}");
            }

            var jpegMetadata = new BitmapMetadata("jpg");
            jpegMetadata.SetQuery("/app1/ifd/{ushort=274}", (ushort)6);
            var jpeg = Path.Combine(folder, "图 像2.jpg");
            Save(jpeg, new JpegBitmapEncoder(), BitmapFrame.Create(fixture, null, jpegMetadata, null));
            Check(Photo.Decode(jpeg, default).PixelWidth == 2, "JPEG EXIF metadata");

            foreach (var (name, encoder) in new (string, BitmapEncoder)[]
            {
                ("图 像10.png", new PngBitmapEncoder()),
                ("photo.bmp", new BmpBitmapEncoder()),
                ("photo.gif", new GifBitmapEncoder()),
                ("photo.tif", new TiffBitmapEncoder())
            })
            {
                var path = Path.Combine(folder, name);
                Save(path, encoder, BitmapFrame.Create(fixture));
                var decoded = Photo.Decode(path, default);
                Check(decoded.IsFrozen && decoded.PixelWidth == 3 && decoded.PixelHeight == 2, name);
                using var exclusive = File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            }

            var alphaPath = Path.Combine(folder, "alpha.png");
            Save(alphaPath, new PngBitmapEncoder(), BitmapFrame.Create(MakeBitmap(1, 1, [255, 0, 0, 128])));
            var alpha = new byte[4];
            Photo.Decode(alphaPath, default).CopyPixels(alpha, 4, 0);
            Check(alpha.SequenceEqual(new byte[] { 128, 0, 0, 128 }), "PNG premultiplied alpha");
            TestColorProfiles();
            var hdrPath = TestHdrDecode(folder);

            var paths = Photo.Browse(jpeg, default);
            Check(Array.IndexOf(paths, jpeg) < Array.FindIndex(paths, path => path.EndsWith("10.png")), "Natural order");
            var corrupt = Path.Combine(folder, "broken.png");
            File.WriteAllText(corrupt, "not a PNG");
            AssertDecodeFailure(corrupt);
            var empty = Path.Combine(folder, "empty.png");
            File.WriteAllBytes(empty, []);
            AssertDecodeFailure(empty);
            AssertDecodeFailure(Path.Combine(folder, "deleted.png"));
            var oversized = Path.Combine(folder, "too-wide.bmp");
            Save(oversized, new BmpBitmapEncoder(), BitmapFrame.Create(MakeBitmap(16_385, 1)));
            AssertDecodeFailure(oversized);

            using var canceled = new CancellationTokenSource();
            canceled.Cancel();
            try
            {
                Photo.Decode(jpeg, canceled.Token);
                throw new Exception("Canceled decode returned an image.");
            }
            catch (OperationCanceledException)
            {
            }

            foreach (var (width, height) in new[] { (3840, 2160), (7680, 4320) })
            {
                var path = Path.Combine(folder, $"{width}.png");
                CreateLargeFixture(path, width, height);
                var timings = new double[5];
                for (int run = 0; run < timings.Length; run++)
                {
                    var time = Stopwatch.StartNew();
                    var image = Task.Run(() => Photo.Decode(path, default)).GetAwaiter().GetResult();
                    timings[run] = time.Elapsed.TotalMilliseconds;
                    Check(image.IsFrozen && image.PixelWidth == width && image.PixelHeight == height, "Large PNG");
                }

                process.Refresh();
                Console.WriteLine($"PNG {width}x{height} ({new FileInfo(path).Length} bytes): decode ms [{string.Join(", ", timings.Select(ms => ms.ToString("F1")))}], process peak working set {process.PeakWorkingSet64} bytes");
            }

            if (args.Contains("--ui"))
                TestWindow(folder, jpeg, corrupt, hdrPath);
            Console.WriteLine("All RelaxPhoto checks passed.");
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error);
            return 1;
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private static void TestColorProfiles()
    {
        string directory = Path.Combine(AppContext.BaseDirectory, "Profiles");
        string display = Path.Combine(directory, "DisplayP3Compat-v2-magic.icc");
        CheckPixels("DisplayP3Compat-v2-magic", [43, 67, 227, 255, 53, 79, 0, 128, 217, 116, 90, 255]);
        CheckPixels("AdobeCompat-v2", [50, 79, 241, 255, 54, 78, 0, 128, 214, 116, 85, 255]);
        CheckPixels("sRGB-v2-magic", [55, 80, 210, 255, 55, 78, 23, 128, 210, 115, 95, 255]);
        CheckPixels("untagged", [55, 80, 210, 255, 55, 78, 23, 128, 210, 115, 95, 255]);
        CheckPixels("untagged", [64, 89, 195, 255, 57, 77, 40, 128, 204, 114, 99, 255], display);
        CheckPixels("malformed", [55, 80, 210, 255, 55, 78, 23, 128, 210, 115, 95, 255]);
        CheckPixels("DisplayP3Compat-v2-magic", [43, 67, 227, 255, 53, 79, 0, 128, 217, 116, 90, 255],
            Path.Combine(directory, "missing.icc"));

        void CheckPixels(string name, byte[] expected, string? profile = null)
        {
            var image = Photo.Decode(Path.Combine(directory, name + ".png"), default, displayProfile: profile);
            var actual = new byte[expected.Length];
            image.CopyPixels(actual, actual.Length, 0);
            for (int i = 0; i < actual.Length; i++)
                Check(Math.Abs(actual[i] - expected[i]) <= (i % 4 == 3 ? 0 : 3),
                    $"ICC {name} → {profile ?? "sRGB"} channel {i}: {actual[i]} versus {expected[i]}");
        }
    }

    private static string TestHdrDecode(string folder)
    {
        var pixels = new float[] { 0.18f, 0.18f, 0.18f, 1, 2, 2, 2, 1, 8, 8, 8, 1 };
        var source = BitmapSource.Create(3, 1, 96, 96, PixelFormats.Rgba128Float, null, pixels, 48);
        var path = Path.Combine(folder, "linear-scRGB.jxr");
        Save(path, new WmpBitmapEncoder { Lossless = true }, BitmapFrame.Create(source));
        var (preview, hdr) = Photo.DecodeViewerImage(path, default, long.MaxValue, null, true);
        Check(hdr is not null, "WIC JPEG XR float path");
        var range = hdr!.Pixels;
        Check((float)range[4] > 1.9f && (float)range[8] > 7.9f, "FP16 retained extended highlights");
        var sdr = new byte[12];
        preview.CopyPixels(sdr, 12, 0);
        Check(sdr[0] < sdr[4] && sdr[4] < sdr[8] && sdr[8] < 255, "SDR highlight separation");
        var rotated = HdrImage.Decode(BitmapFrame.Create(source), new RotateTransform(90), true, default);
        Check(rotated?.Hdr is { Width: 1, Height: 3 }, "Float path applies orientation before presentation");
        return path;
    }

    private static void TestWindow(string folder, string jpeg, string corrupt, string hdrPath)
    {
        System.Globalization.CultureInfo.CurrentUICulture = System.Globalization.CultureInfo.GetCultureInfo("zh-CN");
        string prefs = Path.Combine(folder, "settings");
        var chineseWindow = new MainWindow(false, prefs);
        Check(Equals(((Button)chineseWindow.FindName("LanguageButton")).Content, "中"),
            "Initial language follows Chinese display culture");
        chineseWindow.Close();
        System.Globalization.CultureInfo.CurrentUICulture = System.Globalization.CultureInfo.GetCultureInfo("en-US");
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        var start = Stopwatch.StartNew();
        var window = new MainWindow(false, prefs);
        window.Show();
        FlushUi();
        double startMs = start.Elapsed.TotalMilliseconds;
        var picture = (Image)window.FindName("Picture");
        var viewport = (FrameworkElement)window.FindName("Viewport");
        var message = (TextBlock)window.FindName("Message");
        var language = (Button)window.FindName("LanguageButton");
        var theme = (Button)window.FindName("ThemeButton");
        bool systemDark = MainWindow.SystemPrefersDarkTheme();
        var initialBackground = (SolidColorBrush)viewport.GetValue(Panel.BackgroundProperty);
        Check(Equals(theme.ToolTip, systemDark ? "Switch to light theme" : "Switch to dark theme"),
            "Initial theme follows Windows app mode");
        Check(!window.Footer.IsVisible && !window.RotateButton.IsVisible && window.EmptyOpen.IsVisible,
            "Empty window only offers relevant commands");
        window.Width = 550;
        FlushUi();
        Check(window.ZoomSlider.Visibility == Visibility.Collapsed, "Compact zoom controls");
        window.Width = 1100;
        FlushUi();
        Check(window.ZoomSlider.Visibility == Visibility.Visible, "Wide zoom controls");
        Check(message.Text == "Drop a photo here", "English empty state");
        void ChooseLanguage(string name)
        {
            language.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            FlushUi();
            var menu = language.ContextMenu!;
            var item = menu.Items.OfType<MenuItem>().Single(entry => Equals(entry.Header, name));
            item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            menu.IsOpen = false;
            FlushUi();
        }
        ChooseLanguage("日本語");
        Check(message.Text == "ここに画像をドロップ", "Japanese translation");
        var saved = new MainWindow(false, prefs);
        Check(saved.Message.Text == message.Text, "Language preference survives reopening");
        saved.Close();
        ChooseLanguage("한국어");
        Check(message.Text == "여기에 사진을 놓으세요", "Korean translation");
        ChooseLanguage("繁體中文");
        Check(message.Text == "將圖片拖曳到這裡", "Traditional Chinese translation");
        ChooseLanguage("简体中文");
        if (Environment.GetEnvironmentVariable("RELAXPHOTO_CAPTURE_HOME") == "1")
        {
            FlushUi();
            var snapshot = new RenderTargetBitmap((int)window.ActualWidth, (int)window.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            snapshot.Render((Visual)window.Content);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(snapshot));
            Directory.CreateDirectory("artifacts");
            using var output = File.Create("artifacts/new-empty.png");
            encoder.Save(output);
        }
        Check(message.Text == "将图片拖到这里" && Equals(language.Content, "中"), "Chinese language switch");
        theme.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(!Equals(initialBackground, viewport.GetValue(Panel.BackgroundProperty)) &&
            Equals(theme.ToolTip, systemDark ? "切换到深色主题" : "切换到浅色主题"), "Theme and Chinese switch prompt");
        theme.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(initialBackground.Color == ((SolidColorBrush)viewport.GetValue(Panel.BackgroundProperty)).Color,
            "Initial theme restored");
        TestDialogs(window, folder);
        ChooseLanguage("跟随系统");
        Check(Equals(language.Content, "EN") && !File.Exists(Path.Combine(prefs, "language.txt")), "Reset to system");
        window.OpenFile(corrupt);
        WaitFor(() => message.Text.Contains("could not be opened"), "Error state");
        foreach (var width in new[] { 3840, 7680 })
        {
            start.Restart();
            window.OpenFile(jpeg);
            window.OpenFile(Path.Combine(folder, $"{width}.png"));
            WaitFor(() => (picture.Source as BitmapSource)?.PixelWidth == width, $"Newest selection {width}");
            double displayedMs = start.Elapsed.TotalMilliseconds;
            var fitScale = picture.RenderTransform.Value;
            Check(fitScale.M11 * width <= viewport.ActualWidth + 0.01, "Fit horizontal bounds");
            var actual = (Button)window.FindName("ActualButton");
            actual.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            FlushUi();
            var dpi = VisualTreeHelper.GetDpi(viewport);
            var matrix = picture.RenderTransform.Value;
            Check(Math.Abs(matrix.M11 * dpi.DpiScaleX - 1) < 0.0001 &&
                Math.Abs(matrix.M22 * dpi.DpiScaleY - 1) < 0.0001, "Physical pixel scale");
            using var viewer = Process.GetCurrentProcess();
            viewer.Refresh();
            Console.WriteLine($"WPF {width}: selection to UI {displayedMs:F1} ms, process working set {viewer.WorkingSet64} bytes, DPI {dpi.PixelsPerInchX}, WPF tier {RenderCapability.Tier >> 16}");
        }
        Console.WriteLine($"In-process WPF window show and dispatcher flush: {startMs:F1} ms");
        var fullScreen = (Button)window.FindName("FullscreenButton");
        var toolbar = (FrameworkElement)window.FindName("Toolbar");
        var footer = (FrameworkElement)window.FindName("Footer");
        fullScreen.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        FlushUi();
        Check(toolbar.Visibility == Visibility.Collapsed && footer.Visibility == Visibility.Collapsed,
            "Fullscreen hides custom chrome");
        fullScreen.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        FlushUi();
        Check(toolbar.IsVisible && footer.IsVisible && window.WindowState == WindowState.Normal,
            "Fullscreen restores custom chrome and previous window state");
        TestViewerControls(window, folder, jpeg, picture);
        var hdr = Photo.DecodeViewerImage(hdrPath, default, long.MaxValue, null, true).Hdr!;
        bool outputIsHdr;
        using (var host = new HdrHost(hdr, requireHdr: false))
        {
            ((Panel)viewport).Children.Add(host);
            FlushUi();
            Check(host.Handle != 0, "DXGI child window");
            Check(host.Draw(new Matrix(64, 0, 0, 64, 0, 0), 3, 1, 0), "FP16 scRGB DXGI frame submission");
            outputIsHdr = host.IsHdrOutput;
            window.Width -= 100;
            FlushUi();
            Check(host.Draw(new Matrix(80, 0, 0, 80, 0, 0), 3, 1, 0), "DXGI submission after viewport resize");
            ((Panel)viewport).Children.Remove(host);
        }
        Console.WriteLine($"FP16 scRGB swap-chain frame submitted. DXGI reports HDR output enabled: {outputIsHdr}.");
        window.Close();
        var hdrWindow = new MainWindow(true, prefs);
        hdrWindow.Show();
        hdrWindow.OpenFile(hdrPath);
        var hdrStatus = (TextBlock)hdrWindow.FindName("Status");
        WaitFor(() => hdrStatus.Text.Contains("3 × 1"), "HDR source opened through main viewer");
        FlushUi();
        if (!outputIsHdr)
            Check(!hdrStatus.Text.Contains("·   HDR"), "SDR output uses the tone-mapped WPF fallback");
        hdrWindow.Close();
    }

    private static void TestDialogs(MainWindow window, string folder)
    {
        void Inspect(Action<ViewerDialog> inspect)
        {
            window.Dispatcher.InvokeAsync(() =>
            {
                var dialog = window.OwnedWindows.OfType<ViewerDialog>().Single();
                try { inspect(dialog); }
                catch
                {
                    dialog.Close();
                    throw;
                }
            }, DispatcherPriority.ApplicationIdle);
        }

        var path = Path.Combine(folder, "0002-19515eab-816a-487f-8e99-e1745842b00f.png");
        var icons = new IconBitmapDecoder(new Uri("pack://application:,,,/RelaxPhoto;component/Assets/RelaxPhoto.ico"),
            BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        Save(path, new PngBitmapEncoder(), icons.Frames.MaxBy(frame => frame.PixelWidth)!);
        byte[] before = File.ReadAllBytes(path);
        window.OpenFile(path);
        WaitFor(() => window.DeleteButton.IsEnabled, "Delete available on fixture");
        bool focused = false;
        Inspect(dialog =>
        {
            focused = dialog.Dismiss.IsDefault && dialog.Dismiss.IsKeyboardFocused &&
                dialog.FileLabel.Text == Path.GetFileName(path) && dialog.Preview.Source != null;
            if (Environment.GetEnvironmentVariable("RELAXPHOTO_CAPTURE_HOME") == "1")
            {
                var frame = new RenderTargetBitmap((int)dialog.ActualWidth, (int)dialog.ActualHeight, 96, 96, PixelFormats.Pbgra32);
                frame.Render((Visual)dialog.Content);
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(frame));
                Directory.CreateDirectory("artifacts");
                using var output = File.Create("artifacts/delete-dialog.png");
                encoder.Save(output);
            }
            var peer = new System.Windows.Automation.Peers.ButtonAutomationPeer(dialog.Dismiss);
            ((System.Windows.Automation.Provider.IInvokeProvider)peer).Invoke();
        });
        window.DeleteButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(focused && File.ReadAllBytes(path).SequenceEqual(before), "Dismiss recycle dialog safely");
        window.ThemeButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        bool validated = false;
        Inspect(dialog =>
        {
            dialog.ValueInput.Text = "1601";
            validated = !dialog.Confirm.IsEnabled;
            dialog.ValueInput.Text = "125.5";
            validated &= dialog.Confirm.IsEnabled;
            dialog.Confirm.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        });
        var value = ViewerDialog.AskZoom(window, 1, System.Globalization.CultureInfo.InvariantCulture);
        Check(validated && value == 1.255, "Zoom limits and fractional entry");
        bool closed = false;
        Inspect(dialog =>
        {
            closed = !dialog.Confirm.IsVisible && dialog.Dismiss.IsVisible;
            dialog.Close();
        });
        ViewerDialog.Notice(window, "RelaxPhoto", "Test", about: true);
        Check(closed, "About dialog has one close button");
        window.ThemeButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }

    private static void TestViewerControls(MainWindow window, string folder, string jpeg, Image picture)
    {
        var neighbors = Path.Combine(folder, "viewer-controls");
        Directory.CreateDirectory(neighbors);
        var first = Path.Combine(neighbors, "photo2.jpg");
        var second = Path.Combine(neighbors, "photo10.png");
        File.Copy(jpeg, first);
        var tiff = Path.Combine(folder, "capture-time.tiff");
        Save(tiff, new TiffBitmapEncoder(), BitmapFrame.Create(MakeBitmap(5, 4)));
        var tiffTime = new DateTime(2020, 1, 2, 3, 4, 5);
        Check(Photo.UpdateCapturedTime(tiff, tiffTime).Taken == tiffTime, "TIFF capture time round-trips");
        Save(second, new PngBitmapEncoder(), BitmapFrame.Create(MakeBitmap(12, 8)));
        Check(Photo.UpdateCapturedTime(second, tiffTime).Taken == tiffTime, "PNG capture time round-trips");
        Check(window.Icon is not null, "Window icon present");
        window.OpenFile(first);
        var next = (Button)window.FindName("NextButton");
        WaitFor(() => picture.Source is not null && next.IsEnabled, "Adjacent image is available");
        WaitFor(() => window.Status.Text.Contains("JPG") && window.Status.Text.Contains("B"), "Format and byte count");
        window.WindowState = WindowState.Maximized;
        FlushUi();
        Check(window.Toolbar.IsVisible && window.Footer.IsVisible && window.Footer.ActualHeight == 36 &&
            !window.ThemeButton.IsVisible && !window.Brand.IsVisible, "Compact maximized layout");
        var center = window.PhotoTitle.TranslatePoint(new Point(window.PhotoTitle.ActualWidth / 2, 0), window.Shell);
        Check(Math.Abs(center.X - window.Shell.ActualWidth / 2) < 2, "Filename centered in window");
        var work = DisplayColor.WorkArea(new System.Windows.Interop.WindowInteropHelper(window).Handle);
        void CheckFooterBounds()
        {
            var corner = window.Footer.PointToScreen(new Point(window.Footer.ActualWidth, window.Footer.ActualHeight));
            Check(corner.Y <= work.Bottom + 1 && corner.X <= work.Right + 1 && corner.Y >= work.Bottom - 2,
                $"Footer inside monitor work area: {corner}, {work}");
        }
        CheckFooterBounds();
        Click("FullscreenButton");
        FlushUi();
        Click("FullscreenButton");
        FlushUi();
        CheckFooterBounds();
        var maximizedSize = window.Viewport.RenderSize;
        window.TrackFullscreenPointer(new Point(1, window.ActualHeight / 2));
        FlushUi();
        Check(next.IsVisible && window.Viewport.RenderSize == maximizedSize, "Maximized navigation overlay");
        Click("ZoomMenuButton");
        FlushUi();
        var zoomMenu = window.ZoomMenuButton.ContextMenu!;
        var preset = zoomMenu.Items.OfType<MenuItem>().Single(item => Equals(item.Header, "125%"));
        preset.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        zoomMenu.IsOpen = false;
        Check(window.ZoomLabel.Text.Contains("125"), "Zoom menu sets 125 percent");
        window.WheelZoom(-120, new Point(10, 10));
        WaitFor(() => window.ZoomLabel.Text.Contains("104"), "Animated wheel zoom");
        Check(MainWindow.SnapZoom(1.015) == 1 && MainWindow.SnapZoom(1.05) == 1.05, "Snap near 100 percent");
        Click("MoreButton");
        FlushUi();
        var more = window.MoreButton.ContextMenu!;
        var languageMenu = more.Items.OfType<MenuItem>().Single(item => Equals(item.Header, "Language"));
        languageMenu.IsSubmenuOpen = true;
        FlushUi();
        Check(languageMenu.Items.OfType<MenuItem>().Count(item => item.IsVisible) == 6, "Language submenu with system option");
        languageMenu.IsSubmenuOpen = false;
        Check(more.Items.OfType<MenuItem>().Any(item => Equals(item.Header, "Copy image")), "More commands menu");
        more.IsOpen = false;
        FlushUi();
        if (Environment.GetEnvironmentVariable("RELAXPHOTO_CAPTURE_HOME") == "1")
        {
            languageMenu.Items.OfType<MenuItem>().Single(item => Equals(item.Header, "简体中文"))
                .RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Click("MoreButton");
            FlushUi();
            var localized = window.MoreButton.ContextMenu!;
            var submenu = localized.Items.OfType<MenuItem>().Single(item => Equals(item.Header, "界面语言"));
            submenu.IsSubmenuOpen = true;
            FlushUi();
            var snapshot = new RenderTargetBitmap((int)localized.ActualWidth, (int)localized.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            snapshot.Render(localized);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(snapshot));
            using var output = File.Create("artifacts/menu.png");
            encoder.Save(output);
            submenu.Items.OfType<MenuItem>().First().RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            localized.IsOpen = false;
            FlushUi();
        }
        window.WindowState = WindowState.Normal;
        FlushUi();
        Click("FullscreenButton");
        FlushUi();
        var viewportSize = window.Viewport.RenderSize;
        window.TrackFullscreenPointer(new Point(window.ActualWidth / 2, window.ActualHeight - 1));
        FlushUi();
        Check(window.Footer.IsVisible && window.FullRotate.IsVisible && !window.StripButton.IsVisible,
            "Bottom edge reveals fullscreen commands");
        window.TrackFullscreenPointer(new Point(1, window.ActualHeight / 2));
        FlushUi();
        Check(next.IsVisible && window.Viewport.RenderSize == viewportSize,
            "Side navigation overlays the full-size viewport");
        window.TrackFullscreenPointer(new Point(window.ActualWidth / 2, window.ActualHeight / 2));
        WaitFor(() => !window.Footer.IsVisible && !next.IsVisible, "Idle fullscreen controls hide");
        window.TrackFullscreenPointer(new Point(window.ActualWidth - 1, window.ActualHeight / 2));
        Click("NextButton");
        WaitFor(() => (picture.Source as BitmapSource)?.PixelWidth == 12, "Right-side navigation");
        Click("FullscreenButton");
        FlushUi();
        Check(window.Footer.IsVisible && window.StripButton.IsVisible && !window.FullRotate.IsVisible,
            "Windowed controls restored after fullscreen navigation");
        Click("SlideButton");
        FlushUi();
        Check(!window.Toolbar.IsVisible, "Slide show enters fullscreen");
        window.AdvanceSlide();
        WaitFor(() => (picture.Source as BitmapSource)?.PixelWidth == 2, "Slide show wraps to first file");
        Click("FullscreenButton");
        FlushUi();
        Click("NextButton");
        WaitFor(() => (picture.Source as BitmapSource)?.PixelWidth == 12, "After slide show");
        Click("PreviousButton");
        WaitFor(() => (picture.Source as BitmapSource)?.PixelWidth == 2, "Left-side navigation");

        var slider = (Slider)window.FindName("ZoomSlider");
        slider.ApplyTemplate();
        slider.Value = 1;
        Check(((TextBlock)window.FindName("ZoomLabel")).Text.Contains("200"), "Zoom slider drives the photo");
        Click("ActualButton");
        Check(slider.Value == 0, "Physical 1:1 updates the slider");
        Click("RotateButton");
        Check(((TextBlock)window.FindName("Status")).Text.Contains("3 × 2"), "Rotation updates view dimensions");

        Click("StripButton");
        var thumbnails = (Panel)window.FindName("Thumbnails");
        WaitFor(() => thumbnails.Children.Count == 2 &&
            thumbnails.Children.OfType<Button>().All(button => ((Image)((Border)button.Content).Child).Source is not null),
            "Filmstrip loads neighboring thumbnails");
        Click("DetailsButton");
        Check(Equals(window.DetailsButton.Background, window.Resources["AccentPlate"]) &&
            Equals(window.StripButton.Background, window.Resources["AccentPlate"]), "Active panel highlights");
        var detailSize = (TextBlock)window.FindName("DetailsSize");
        WaitFor(() => detailSize.Text.Contains("dpi"), "Photo details read metadata");
        var modifiedBefore = File.GetLastWriteTimeUtc(first);
        Click("EditDateButton");
        ((TextBox)window.FindName("TakenInput")).Text = "2024-05-02 12:34:56";
        Click("SaveDateButton");
        var feedback = (TextBlock)window.FindName("DetailsFeedback");
        WaitFor(() => feedback.Text.Length > 0, "Capture time write completed");
        Check(feedback.Text == "Capture time updated.", $"Capture time write result: {feedback.Text}");
        Check(File.GetLastWriteTimeUtc(first) == modifiedBefore &&
            Photo.ReadProperties(first).Taken == new DateTime(2024, 5, 2, 12, 34, 56),
            "Capture time changes while filesystem modification time is retained");
        Check(Directory.GetFiles(neighbors).Length == 2, "Capture time edit leaves no extra files");
        Click("DetailsButton");
        Click("StripButton");

        for (int i = 1; i <= 9; i++)
            File.Copy(second, Path.Combine(neighbors, $"tile{i}.png"));
        window.Width = 550;
        window.OpenFile(Path.Combine(neighbors, "tile5.png"));
        Click("StripButton");
        WaitFor(() => window.Thumbnails.Children.Count == 7 && window.StripScroll.HorizontalOffset > 0,
            "Narrow filmstrip centers selected thumbnail");
        var selected = (Button)window.Thumbnails.Children[3];
        Check(selected.Width == 96 && selected.Height == 72 && Equals(selected.BorderBrush, window.Resources["Accent"]),
            "Filmstrip selection and dimensions");
        var wheel = new System.Windows.Input.MouseWheelEventArgs(System.Windows.Input.Mouse.PrimaryDevice,
            Environment.TickCount, -120) { RoutedEvent = System.Windows.Input.Mouse.PreviewMouseWheelEvent };
        window.StripScroll.RaiseEvent(wheel);
        WaitFor(() => window.PhotoTitle.Text == "tile6.png", "Filmstrip wheel advances");
        Click("StripButton");
        window.Width = 1100;

        void Click(string name) =>
            ((Button)window.FindName(name)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }

    private static void WaitFor(Func<bool> predicate, string name)
    {
        var timer = Stopwatch.StartNew();
        while (!predicate() && timer.Elapsed < TimeSpan.FromSeconds(10))
        {
            Thread.Sleep(5);
            FlushUi();
        }
        Check(predicate(), name);
    }

    private static void FlushUi()
    {
        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
    }

    private static void AssertDecodeFailure(string path)
    {
        try
        {
            Photo.Decode(path, default);
        }
        catch (Exception error) when (error is IOException or InvalidDataException or NotSupportedException or FileFormatException)
        {
            return;
        }
        throw new Exception($"Expected decode failure for {path}.");
    }

    private static void CreateLargeFixture(string path, int width, int height)
    {
        var bytes = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int i = (y * width + x) * 4;
                bytes[i] = (byte)(x / 16);
                bytes[i + 1] = (byte)(y / 16);
                bytes[i + 2] = (byte)((x ^ y) / 16);
                bytes[i + 3] = 255;
            }
        }
        Save(path, new PngBitmapEncoder(), BitmapFrame.Create(MakeBitmap(width, height, bytes)));
    }

    private static BitmapSource MakeBitmap(int width, int height, byte[]? bytes = null) =>
        BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, bytes ?? new byte[width * height * 4], width * 4);

    private static void Save(string path, BitmapEncoder encoder, BitmapFrame frame)
    {
        encoder.Frames.Add(frame);
        using var stream = File.Create(path);
        encoder.Save(stream);
    }

    private static void Check(bool condition, string name)
    {
        if (!condition)
            throw new Exception($"Check failed: {name}");
    }
}
