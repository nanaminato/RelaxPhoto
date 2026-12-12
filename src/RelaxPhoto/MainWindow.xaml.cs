using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using System.Windows.Threading;
using Microsoft.Win32;

namespace RelaxPhoto;

public partial class MainWindow : Window
{
    private readonly SemaphoreSlim decoder = new(1);
    private readonly Dictionary<string, BitmapSource> cache = new(StringComparer.Ordinal);
    private readonly Dictionary<string, BitmapSource> thumbnailCache = new(StringComparer.Ordinal);
    private CancellationTokenSource? selection;
    private CancellationTokenSource? directoryScan;
    private bool prefetchStarted;
    private readonly DispatcherTimer profileTimer;
    private readonly bool hdrEnabled;
    private HdrHost? hdrHost;
    private DispatcherOperation? hdrDraw;
    private nint displayMonitor;
    private bool displayChanged;
    private string? displayProfile;
    private string[] paths = [];
    private int index;
    private BitmapSource? bitmap;
    private int quarterTurns;
    private bool syncingSlider;
    private bool filmstripOpen;
    private bool detailsOpen;
    private CancellationTokenSource? stripRequest;
    private PhotoProperties? photoProperties;
    private double zoom = 1;
    private Vector offset;
    private bool fit = true;
    private bool dark;
    private bool themeOverridden;
    private bool fullscreen;
    private WindowState previousState;
    private Point? dragPoint;
    private readonly WindowChrome chrome;
    private readonly ResourceDictionary translations = new();
    private readonly string preferenceFile;
    private string? preferredLanguage;
    private string? messageKey = "Empty";
    private CultureInfo displayCulture = CultureInfo.InvariantCulture;

    public MainWindow() : this(false)
    {
    }

    internal MainWindow(bool hdrEnabled, string? preferencesDirectory = null)
    {
        this.hdrEnabled = hdrEnabled;
        InitializeComponent();
        chrome = WindowChrome.GetWindowChrome(this);
        Resources.MergedDictionaries.Add(translations);
        Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/RelaxPhoto;component/Flyouts.xaml", UriKind.Relative) });
        preferenceFile = Path.Combine(preferencesDirectory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RelaxPhoto"), "language.txt");
        ApplyLanguage(ReadPreference());
        dark = SystemPrefersDarkTheme();
        profileTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(180) };
        profileTimer.Tick += (_, _) => UpdateDisplayProfile();
        SourceInitialized += (_, _) =>
        {
            UpdateDisplayProfile();
            ((HwndSource)PresentationSource.FromVisual(this)).AddHook(DisplayMessage);
        };
        LocationChanged += (_, _) => { ScheduleProfileCheck(); UpdateWorkArea(); };
        SizeChanged += (_, _) => UpdateWorkArea();
        Activated += (_, _) => ScheduleProfileCheck();
        ApplyTheme();
        RenderOptions.SetBitmapScalingMode(Picture, BitmapScalingMode.HighQuality);
        SizeChanged += (_, _) => ZoomSlider.Visibility = ActualWidth < 680 ? Visibility.Collapsed : Visibility.Visible;
        PreviewMouseMove += (_, e) =>
        {
            if (fullscreen || WindowState == WindowState.Maximized) TrackFullscreenPointer(e.GetPosition(this));
        };
        MouseLeave += (_, _) =>
        {
            if (!IsMouseCaptureWithin) HideFullscreenControls(force: true);
        };
        Footer.LostMouseCapture += (_, _) =>
        {
            if (fullscreen && showFooter && !Footer.IsMouseOver) fullscreenTimer.Start();
        };
        fullscreenTimer.Tick += (_, _) => HideFullscreenControls();
        Deactivated += (_, _) => HideFullscreenControls(force: true);
        StateChanged += (_, _) => { HideFullscreenControls(force: true); UpdateWorkArea(); };
        LeftCommands.SizeChanged += (_, _) => AlignTitle();
        RightCommands.SizeChanged += (_, _) => AlignTitle();
        slideTimer.Tick += (_, _) => AdvanceSlide();
        zoomTimer.Tick += (_, _) => AnimateZoom();
        DpiChanged += (_, _) => { UpdateWorkArea(); Refresh(); };
        Closed += (_, _) =>
        {
            directoryScan?.Cancel();
            stripRequest?.Cancel();
            profileTimer.Stop();
            slideTimer.Stop();
            zoomTimer.Stop();
            fullscreenTimer.Stop();
            RemoveHdrHost();
            selection?.Cancel();
            selection?.Dispose();
            selection = null;
            cache.Clear();
        };
    }

    private nint DisplayMessage(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (message is 0x007E or 0x001A) // WM_DISPLAYCHANGE / WM_SETTINGCHANGE
        {
            Dispatcher.InvokeAsync(UpdateWorkArea);
            displayChanged = true;
            ScheduleProfileCheck();
        }
        if (message == 0x001A && !themeOverridden)
        {
            bool systemDark = SystemPrefersDarkTheme();
            if (dark != systemDark)
            {
                dark = systemDark;
                ApplyTheme();
            }
        }
        return 0;
    }

    private void ScheduleProfileCheck()
    {
        profileTimer.Stop();
        profileTimer.Start();
    }

    private void UpdateDisplayProfile()
    {
        profileTimer.Stop();
        var monitor = DisplayColor.GetMonitor(new WindowInteropHelper(this).Handle);
        var profile = DisplayColor.GetProfile(monitor);
        bool rebindHdr = hdrEnabled && (displayChanged || displayMonitor != monitor) &&
            paths.Length > 0 && IsHdrCandidate(paths[index]);
        displayMonitor = monitor;
        displayChanged = false;
        if (StringComparer.OrdinalIgnoreCase.Equals(displayProfile, profile) && !rebindHdr)
            return;
        displayProfile = profile;
        cache.Clear();
        if (paths.Length > 0)
            SelectPhoto(preserveView: true);
    }

    internal async void OpenFile(string input)
    {
        string path;
        try
        {
            path = Path.GetFullPath(input);
        }
        catch (Exception error) when (error is ArgumentException or IOException or NotSupportedException)
        {
            SetMessage("Invalid");
            return;
        }

        StopSlides();
        directoryScan?.Cancel();
        using var scan = new CancellationTokenSource();
        directoryScan = scan;
        paths = [path];
        index = 0;
        cache.Clear();
        thumbnailCache.Clear();
        SelectPhoto();
        try
        {
            var siblings = await Task.Run(() => Photo.Browse(path, scan.Token), scan.Token);
            if (!scan.IsCancellationRequested)
            {
                paths = siblings;
                index = Array.IndexOf(paths, path);
                if (index < 0)
                    index = Array.FindIndex(paths, item => StringComparer.OrdinalIgnoreCase.Equals(item, path));
                Refresh();
                if (filmstripOpen && bitmap is not null)
                    LoadFilmstrip();
                StartPrefetch();
            }
        }
        catch (Exception error) when (error is OperationCanceledException or IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            // Viewing a file does not require permission to enumerate its directory.
        }
        finally
        {
            if (ReferenceEquals(directoryScan, scan))
            {
                directoryScan = null;
                Refresh();
            }
        }
    }

    private async void SelectPhoto(bool preserveView = false)
    {
        zoomTimer.Stop();
        selection?.Cancel();
        selection?.Dispose();
        var request = new CancellationTokenSource();
        selection = request;
        var token = request.Token;
        prefetchStarted = false;
        string path = paths[index];
        var cached = cache.GetValueOrDefault(path);
        cache.Clear();
        var elapsed = Stopwatch.StartNew();
        try
        {
            RemoveHdrHost();
            if (!preserveView)
            {
                stripRequest?.Cancel();
                photoProperties = null;
                fileSummary = "";
                tint = null;
                UpdateBackdrop();
                DateEditor.Visibility = Visibility.Collapsed;
                Thumbnails.Children.Clear();
                DetailsFeedback.Text = "";
                bitmap = null;
                Picture.Source = null;
                SetMessage("Loading");
                fit = true;
                quarterTurns = 0;
                offset = default;
            }
            Refresh();
            if (!preserveView)
                RenderProperties();
            var loaded = cached is null
                ? await DecodeAsync(path, displayProfile, token, retainHdr: hdrEnabled && IsHdrCandidate(path))
                : (cached, (HdrImage?)null);
            if (token.IsCancellationRequested)
                return;
            bitmap = loaded.Item1;
            Picture.Source = bitmap;
            SetMessage(null);
            cache[path] = bitmap;
            if (loaded.Item2 is { } hdr)
            {
                try
                {
                    hdrHost = new HdrHost(hdr);
                    Viewport.Children.Add(hdrHost);
                }
                catch (System.ComponentModel.Win32Exception)
                {
                    RemoveHdrHost();
                }
            }
            Refresh();
            Trace.WriteLine($"RelaxPhoto displayed {bitmap.PixelWidth}×{bitmap.PixelHeight} in {elapsed.Elapsed.TotalMilliseconds:F1} ms");
            StartPrefetch();
            LoadSummary(path, bitmap, token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
        }
        catch (Exception error) when (IsImageError(error))
        {
            if (!token.IsCancellationRequested)
                SetMessage(error is ImageLimitException limit ? limit.ResourceKey : "Failed");
        }
        finally
        {
            if (!token.IsCancellationRequested)
            {
                if (!preserveView && filmstripOpen)
                    LoadFilmstrip();
                if (detailsOpen)
                    LoadProperties();
            }
        }
    }

    private static bool IsImageError(Exception error) => error is IOException or InvalidDataException or UnauthorizedAccessException
        or System.Security.SecurityException or NotSupportedException or ArgumentException or InvalidOperationException
        or COMException or FileFormatException or OverflowException;

    private async Task<(BitmapSource Sdr, HdrImage? Hdr)> DecodeAsync(string path, string? profile, CancellationToken token,
        long byteLimit = long.MaxValue, bool retainHdr = false)
    {
        await decoder.WaitAsync(token);
        try
        {
            return await Task.Run(() => Photo.DecodeViewerImage(path, token, byteLimit, profile, retainHdr), token);
        }
        finally
        {
            decoder.Release();
        }
    }

    private async void StartPrefetch()
    {
        if (bitmap is null || selection is null || paths.Length < 2 || prefetchStarted)
            return;
        if (!cache.ContainsKey(paths[index]))
            return;
        prefetchStarted = true;

        var active = selection;
        var token = active.Token;
        var profile = displayProfile;
        var current = bitmap;
        string neighbor = paths[index + 1 < paths.Length ? index + 1 : index - 1];
        if (cache.ContainsKey(neighbor) || IsHdrCandidate(neighbor))
            return;

        try
        {
            // Let explicit navigation take priority over speculative work.
            await Task.Delay(180, token);
            if (cache.ContainsKey(neighbor))
                return;
            var (image, _) = await DecodeAsync(neighbor, profile, token, Photo.CacheBudget - Bytes(current));
            if (!token.IsCancellationRequested && ReferenceEquals(current, bitmap) &&
                Bytes(current) + Bytes(image) <= Photo.CacheBudget)
                cache[neighbor] = image;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
        }
        catch (Exception error) when (IsImageError(error))
        {
            // Explicit selection surfaces decoder errors.
        }
    }

    private static long Bytes(BitmapSource image) => (long)image.PixelWidth * image.PixelHeight * 4;

    private void Navigate(int step)
    {
        int next = Math.Clamp(index + step, 0, Math.Max(paths.Length - 1, 0));
        if (next == index)
            return;
        index = next;
        SelectPhoto();
    }

    private void Refresh()
    {
        bool hasPath = paths.Length > 0;
        PhotoTitle.HorizontalAlignment = hasPath ? HorizontalAlignment.Center : HorizontalAlignment.Left;

        Brand.Visibility = ThemeButton.Visibility = LanguageButton.Visibility =
            hasPath ? Visibility.Collapsed : Visibility.Visible;
        OpenWithButton.Visibility = PrintButton.Visibility = hasPath ? Visibility.Visible : Visibility.Collapsed;
        PrintButton.IsEnabled = ZoomMenuButton.IsEnabled = bitmap is not null;
        AlignTitle();
        OpenButton.Visibility = RotateButton.Visibility = DeleteButton.Visibility =
            hasPath ? Visibility.Visible : Visibility.Collapsed;
        SetSelected(FitButton, bitmap is not null && fit);
        SetSelected(ActualButton, bitmap is not null && !fit && zoom == 1);
        PreviousButton.IsEnabled = hasPath && index > 0;
        NextButton.IsEnabled = hasPath && index < paths.Length - 1;
        UpdateViewerControls();
        StripButton.IsEnabled = DetailsButton.IsEnabled = hasPath;
        DeleteButton.IsEnabled = bitmap is not null && directoryScan is null && SaveDateButton.IsEnabled;
        FitButton.IsEnabled = ActualButton.IsEnabled = ZoomInButton.IsEnabled = ZoomOutButton.IsEnabled =
            RotateButton.IsEnabled = ZoomSlider.IsEnabled = bitmap is not null;
        if (!hasPath)
            return;

        PhotoTitle.Text = Path.GetFileName(paths[index]);
        Status.Text = string.Format(displayCulture, Text("Position"), index + 1, paths.Length);
        ZoomLabel.Text = "—";
        if (bitmap is null || Viewport.ActualWidth <= 0 || Viewport.ActualHeight <= 0)
            return;

        var dpi = VisualTreeHelper.GetDpi(Viewport);
        bool sideways = quarterTurns % 2 != 0;
        int width = sideways ? bitmap.PixelHeight : bitmap.PixelWidth;
        int height = sideways ? bitmap.PixelWidth : bitmap.PixelHeight;
        double fitZoom = Math.Min(1, Math.Min(Viewport.ActualWidth * dpi.DpiScaleX / width,
            Viewport.ActualHeight * dpi.DpiScaleY / height));
        if (fit)
            zoom = fitZoom;

        double scaleX = zoom / dpi.DpiScaleX;
        double scaleY = zoom / dpi.DpiScaleY;
        double boundX = Math.Max(0, (width * scaleX - Viewport.ActualWidth) / 2);
        double boundY = Math.Max(0, (height * scaleY - Viewport.ActualHeight) / 2);
        offset = new Vector(Math.Clamp(offset.X, -boundX, boundX), Math.Clamp(offset.Y, -boundY, boundY));
        var matrix = Matrix.Identity;
        matrix.Rotate(quarterTurns * 90);
        matrix.Scale(scaleX, scaleY);
        Picture.RenderTransform = new MatrixTransform(matrix);
        Picture.Width = bitmap.PixelWidth;
        Picture.Height = bitmap.PixelHeight;
        double centerX = Viewport.ActualWidth / 2 + offset.X;
        double centerY = Viewport.ActualHeight / 2 + offset.Y;
        if (zoom == 1 && PresentationSource.FromVisual(Viewport) is not null)
        {
            // Align the image edges to the device pixel grid.
            var origin = Viewport.PointToScreen(default);
            double left = origin.X + centerX * dpi.DpiScaleX - width / 2.0;
            double top = origin.Y + centerY * dpi.DpiScaleY - height / 2.0;
            centerX += (Math.Round(left) - left) / dpi.DpiScaleX;
            centerY += (Math.Round(top) - top) / dpi.DpiScaleY;
        }
        Canvas.SetLeft(Picture, centerX - bitmap.PixelWidth / 2.0);
        Canvas.SetTop(Picture, centerY - bitmap.PixelHeight / 2.0);
        Status.Text = string.Format(displayCulture, Text("Metadata"), index + 1, paths.Length, width, height) + fileSummary;
        ZoomLabel.Text = zoom.ToString("P0", displayCulture);
        syncingSlider = true;
        ZoomSlider.Minimum = Math.Log2(Math.Min(0.02, Math.Min(fitZoom, zoom)));
        ZoomSlider.Value = Math.Log2(zoom);
        syncingSlider = false;
        ScheduleHdrDraw(centerX, centerY, dpi, matrix, bitmap.PixelWidth, bitmap.PixelHeight);
    }

    private static bool IsHdrCandidate(string path) =>
        Path.GetExtension(path).ToLowerInvariant() is ".jxr" or ".wdp" or ".hdp";

    private void ScheduleHdrDraw(double centerX, double centerY, DpiScale dpi, Matrix matrix, int width, int height)
    {
        if (hdrHost is null)
            return;
        hdrDraw?.Abort();
        matrix.OffsetX = centerX - (width * matrix.M11 + height * matrix.M21) / 2;
        matrix.OffsetY = centerY - (width * matrix.M12 + height * matrix.M22) / 2;
        matrix.Scale(dpi.DpiScaleX, dpi.DpiScaleY);
        hdrDraw = Dispatcher.BeginInvoke(DispatcherPriority.Render, () =>
        {
            hdrDraw = null;
            if (hdrHost is not null && hdrHost.Draw(matrix, width, height, dark ? 0.007f : 0.76f))
                Status.Text += "   ·   HDR";
            else
                RemoveHdrHost();
        });
    }

    private void RemoveHdrHost()
    {
        hdrDraw?.Abort();
        hdrDraw = null;
        if (hdrHost is null)
            return;
        Viewport.Children.Remove(hdrHost);
        hdrHost.Dispose();
        hdrHost = null;
        if (fullscreen) UpdateViewerControls();
    }

    private void ZoomTo(double value, Point point)
    {
        if (bitmap is null)
            return;

        double next = Math.Clamp(value, Math.Pow(2, ZoomSlider.Minimum), 16);
        var fromCenter = point - new Point(Viewport.ActualWidth / 2, Viewport.ActualHeight / 2);
        offset = fromCenter + (offset - fromCenter) * (next / zoom);
        fit = false;
        zoom = next;
        Refresh();
    }

    private void OnViewportSize(object sender, SizeChangedEventArgs e) => Refresh();
    private void OnWheel(object sender, MouseWheelEventArgs e)
    {
        WheelZoom(e.Delta, e.GetPosition(Viewport));
        e.Handled = true;
    }

    private void OnPanStart(object sender, MouseButtonEventArgs e)
    {
        if (bitmap is null)
            return;
        if (e.ClickCount == 2)
        {
            ResetView(!fit && zoom == 1);
            e.Handled = true;
            return;
        }
        zoomTimer.Stop();
        if (!Viewport.CaptureMouse())
            return;
        dragPoint = e.GetPosition(Viewport);
        Viewport.Cursor = Cursors.Hand;
    }

    private void OnPanMove(object sender, MouseEventArgs e)
    {
        if (dragPoint is not Point previous)
            return;
        var point = e.GetPosition(Viewport);
        offset += point - previous;
        dragPoint = point;
        Refresh();
    }

    private void OnPanEnd(object sender, MouseEventArgs e)
    {
        dragPoint = null;
        Viewport.Cursor = null;
        if (Viewport.IsMouseCaptured)
            Viewport.ReleaseMouseCapture();
    }

    private void OnDragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void OnDrop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } dropped)
            OpenFile(dropped[0]);
        e.Handled = true;
    }

    private void OnOpen(object sender, RoutedEventArgs e) => OpenDialog();
    private void OnPrevious(object sender, RoutedEventArgs e) => Navigate(-1);
    private void OnNext(object sender, RoutedEventArgs e) => Navigate(1);
    private void OnFit(object sender, RoutedEventArgs e) => ResetView(true);
    private void OnActual(object sender, RoutedEventArgs e) => ResetView(false);
    private void OnFullscreen(object sender, RoutedEventArgs e) => ToggleFullscreen();
    private void OnZoomIn(object sender, RoutedEventArgs e) => ZoomAtCenter(1.2);
    private void OnZoomOut(object sender, RoutedEventArgs e) => ZoomAtCenter(1 / 1.2);
    private void OnZoomSlider(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!syncingSlider && bitmap is not null)
            ZoomToCenter(SnapZoom(Math.Pow(2, e.NewValue)));
    }

    private void OnRotate(object sender, RoutedEventArgs e) => RotateView();

    private void RotateView()
    {
        if (bitmap is null)
            return;
        zoomTimer.Stop();
        quarterTurns = (quarterTurns + 1) % 4;
        offset = default;
        Refresh();
    }
    private void OnMinimize(object sender, RoutedEventArgs e) => SystemCommands.MinimizeWindow(this);
    private void OnMaximize(object sender, RoutedEventArgs e)
    {
        if (WindowState == WindowState.Maximized)
            SystemCommands.RestoreWindow(this);
        else
            SystemCommands.MaximizeWindow(this);
    }
    private void OnClose(object sender, RoutedEventArgs e) => SystemCommands.CloseWindow(this);
    private void ApplyLanguage(string? preference)
    {
        preferredLanguage = preference;
        string tag = preference ?? SystemLanguage(CultureInfo.CurrentUICulture);
        displayCulture = CultureInfo.GetCultureInfo(tag switch
        {
            "zh-Hans" => "zh-CN", "zh-Hant" => "zh-TW", "ja" => "ja-JP", "ko" => "ko-KR", _ => "en-US"
        });
        Language = System.Windows.Markup.XmlLanguage.GetLanguage(displayCulture.Name);
        translations.Clear();
        LoadLanguage("en");
        if (tag != "en")
            LoadLanguage(tag);
        SetMessage(messageKey);
        Refresh();
        RenderProperties();
        if (filmstripOpen)
            LoadFilmstrip();
    }

    private void LoadLanguage(string language)
    {
        try
        {
            var path = Path.Combine(AppContext.BaseDirectory, "Languages", language + ".json");
            using var stream = File.OpenRead(path);
            var entries = JsonSerializer.Deserialize<Dictionary<string, string>>(stream);
            if (entries is not null)
                foreach (var entry in entries)
                    translations[entry.Key] = entry.Value;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            Trace.WriteLine($"RelaxPhoto could not load language {language}: {error.Message}");
        }
    }

    internal string Text(string key) => translations[key] as string ?? key;

    private void SetMessage(string? key)
    {
        messageKey = key;
        Message.Text = key is null ? string.Empty : Text(key);
        CenterState.Visibility = key is null ? Visibility.Collapsed : Visibility.Visible;
        EmptyMark.Visibility = EmptyHint.Visibility = key == "Empty" ? Visibility.Visible : Visibility.Collapsed;
        EmptyOpen.Visibility = key is null or "Loading" ? Visibility.Collapsed : Visibility.Visible;
    }

    private void ZoomAtCenter(double factor) => ZoomToCenter(zoom * factor);

    private void ZoomToCenter(double value)
    {
        zoomTimer.Stop();
        ZoomTo(value, new Point(Viewport.ActualWidth / 2, Viewport.ActualHeight / 2));
    }

    private void OnTheme(object sender, RoutedEventArgs e)
    {
        themeOverridden = true;
        dark = !dark;
        ApplyTheme();
    }

    internal static bool SystemPrefersDarkTheme()
    {
        try
        {
            return Registry.GetValue(
                @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                "AppsUseLightTheme", 1) is 0;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return false;
        }
    }

    private void ApplyTheme()
    {
        SolidColorBrush Tone(uint light, uint night)
        {
            uint rgb = dark ? night : light;
            return new SolidColorBrush(Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));
        }

        Resources["MenuSurface"] = Tone(0xFCFCFC, 0x2C2C2C);
        Resources["Chrome"] = Tone(0xF3F3F3, 0x202020);
        Resources["Surface"] = Tone(0xFAFAFA, 0x161616);
        UpdateBackdrop();
        Resources["Ink"] = Tone(0x1B1B1B, 0xFFFFFF);
        Resources["Muted"] = Tone(0x5D5D5D, 0xC8C8C8);
        Resources["Hover"] = Tone(0xE5E5E5, 0x383838);
        Resources["Line"] = Tone(0xDEDEDE, 0x393939);
        Resources["Accent"] = Tone(0x0067C0, 0x60CDFF);
        Resources["OnAccent"] = dark ? Brushes.Black : Brushes.White;
        Resources["AccentPlate"] = Tone(0xDCEEFF, 0x203E50);
        ThemeButton.SetResourceReference(ToolTipProperty, dark ? "UseLightTheme" : "UseDarkTheme");
        ThemeIcon.SetResourceReference(System.Windows.Shapes.Path.DataProperty, dark ? "SunIcon" : "MoonIcon");
        Refresh();
    }

    private void ResetView(bool fitImage)
    {
        zoomTimer.Stop();
        fit = fitImage;
        zoom = 1;
        offset = default;
        Refresh();
    }

    private void OpenDialog()
    {
        var dialog = new OpenFileDialog
        {
            Filter = $"{Text("Images")}|*.jpg;*.jpeg;*.jfif;*.png;*.bmp;*.gif;*.tif;*.tiff;*.webp;*.jxr;*.wdp;*.hdp|{Text("AllFiles")}|*.*"
        };
        if (dialog.ShowDialog(this) == true)
            OpenFile(dialog.FileName);
    }

    private void ToggleFullscreen()
    {
        HideFullscreenControls(force: true);
        if (fullscreen) StopSlides();
        fullscreen = !fullscreen;
        StripButton.Visibility = DetailsButton.Visibility = fullscreen ? Visibility.Collapsed : Visibility.Visible;
        FullRotate.Visibility = fullscreen ? Visibility.Visible : Visibility.Collapsed;
        FullscreenButton.SetResourceReference(ToolTipProperty, fullscreen ? "ExitFullscreen" : "Fullscreen");
        FullscreenIcon.SetResourceReference(System.Windows.Shapes.Path.DataProperty, fullscreen ? "ExitIcon" : "ExpandIcon");
        if (fullscreen)
        {
            previousState = WindowState;
            WindowChrome.SetWindowChrome(this, null);
            ResizeMode = ResizeMode.NoResize;
            WindowState = WindowState.Maximized;
        }
        else
        {
            WindowChrome.SetWindowChrome(this, chrome);
            ResizeMode = ResizeMode.CanResize;
            WindowState = previousState;
        }
        UpdateWorkArea();
        Toolbar.Visibility = fullscreen ? Visibility.Collapsed : Visibility.Visible;
        UpdatePanelVisibility();
        Refresh();
    }

    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        var key = e.Key;
        bool control = Keyboard.Modifiers == ModifierKeys.Control;
        if (control && key == Key.O) OpenDialog();
        else if (control && key is Key.D0 or Key.NumPad0) ResetView(true);
        else if (control && key is Key.D1 or Key.NumPad1) ResetView(false);
        else if (key == Key.F11) ToggleFullscreen();
        else if (key == Key.Escape)
        {
            if (fullscreen) ToggleFullscreen();
            else if (DateEditor.IsVisible && DateEditor.IsEnabled) OnCancelDate(sender, e);
            else if (detailsOpen) OnDetails(DetailsButton, e);
            else if (filmstripOpen) OnFilmstrip(StripButton, e);
            else Close();
        }
        else if (TakenInput.IsKeyboardFocusWithin) return;
        else if (control && key == Key.I && !fullscreen && DetailsButton.IsEnabled) OnDetails(DetailsButton, e);
        else if (control && key == Key.C) CopyImage();
        else if (control && key == Key.P) OnPrint(this, e);
        else if (key == Key.F5) ToggleSlides();
        else if (key == Key.Space && slideTimer.IsEnabled) StopSlides();
        else if (ZoomSlider.IsKeyboardFocusWithin && key is Key.Left or Key.Right or Key.Up or Key.Down) return;
        else if (key == Key.Delete && Keyboard.Modifiers == ModifierKeys.None) DeleteCurrentPhoto();
        else if (key is Key.Left or Key.Up) Navigate(-1);
        else if (key is Key.Right or Key.Down) Navigate(1);
        else if (key == Key.R && Keyboard.Modifiers == ModifierKeys.None) RotateView();
        else if (key is Key.Add or Key.OemPlus) ZoomAtCenter(1.2);
        else if (key is Key.Subtract or Key.OemMinus) ZoomAtCenter(1 / 1.2);
        else return;
        e.Handled = true;
    }
}
