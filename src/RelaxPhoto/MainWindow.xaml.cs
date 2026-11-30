using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;

namespace RelaxPhoto;

public partial class MainWindow : Window
{
    private readonly SemaphoreSlim decoder = new(1);
    private readonly Dictionary<string, BitmapSource> cache = new(StringComparer.Ordinal);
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
    private double zoom = 1;
    private Vector offset;
    private int turns;
    private bool fit = true;
    private bool dark = true;
    private bool fullscreen;
    private WindowState previousState;
    private Point? dragPoint;

    public MainWindow() : this(false)
    {
    }

    internal MainWindow(bool hdrEnabled)
    {
        this.hdrEnabled = hdrEnabled;
        InitializeComponent();
        profileTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(180) };
        profileTimer.Tick += (_, _) => UpdateDisplayProfile();
        SourceInitialized += (_, _) =>
        {
            UpdateDisplayProfile();
            ((HwndSource)PresentationSource.FromVisual(this)).AddHook(DisplayMessage);
        };
        LocationChanged += (_, _) => ScheduleProfileCheck();
        Activated += (_, _) => ScheduleProfileCheck();
        ApplyTheme();
        RenderOptions.SetBitmapScalingMode(Picture, BitmapScalingMode.HighQuality);
        DpiChanged += (_, _) => Refresh();
        Closed += (_, _) =>
        {
            directoryScan?.Cancel();
            profileTimer.Stop();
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
            displayChanged = true;
            ScheduleProfileCheck();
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
            Message.Text = "Invalid file path.";
            return;
        }

        directoryScan?.Cancel();
        using var scan = new CancellationTokenSource();
        directoryScan = scan;
        paths = [path];
        index = 0;
        cache.Clear();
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
                directoryScan = null;
        }
    }

    private async void SelectPhoto(bool preserveView = false)
    {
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
                bitmap = null;
                Picture.Source = null;
                Message.Text = "Loading image…";
                fit = true;
                turns = 0;
                offset = default;
            }
            Refresh();
            var loaded = cached is null
                ? await DecodeAsync(path, displayProfile, token, retainHdr: hdrEnabled && IsHdrCandidate(path))
                : (cached, (HdrImage?)null);
            if (token.IsCancellationRequested)
                return;
            bitmap = loaded.Item1;
            Picture.Source = bitmap;
            Message.Text = "";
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
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
        }
        catch (Exception error) when (IsImageError(error))
        {
            if (!token.IsCancellationRequested)
                Message.Text = error is InvalidDataException ? error.Message :
                    "This image could not be opened. Check that the file exists and a Windows image codec supports it.";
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
        if (paths.Length == 0)
            return;

        Status.Text = $"{Path.GetFileName(paths[index])}   ·   {index + 1}/{paths.Length}";
        if (bitmap is null || Viewport.ActualWidth <= 0 || Viewport.ActualHeight <= 0)
            return;

        var dpi = VisualTreeHelper.GetDpi(Viewport);
        bool sideways = turns % 2 != 0;
        int width = sideways ? bitmap.PixelHeight : bitmap.PixelWidth;
        int height = sideways ? bitmap.PixelWidth : bitmap.PixelHeight;
        if (fit)
            zoom = Math.Min(1, Math.Min(Viewport.ActualWidth * dpi.DpiScaleX / width,
                Viewport.ActualHeight * dpi.DpiScaleY / height));

        double scaleX = zoom / dpi.DpiScaleX;
        double scaleY = zoom / dpi.DpiScaleY;
        double boundX = Math.Max(0, (width * scaleX - Viewport.ActualWidth) / 2);
        double boundY = Math.Max(0, (height * scaleY - Viewport.ActualHeight) / 2);
        offset = new Vector(Math.Clamp(offset.X, -boundX, boundX), Math.Clamp(offset.Y, -boundY, boundY));
        var matrix = Matrix.Identity;
        matrix.Rotate(turns * 90);
        matrix.Scale(scaleX, scaleY);
        Picture.RenderTransform = new MatrixTransform(matrix);
        Picture.Width = bitmap.PixelWidth;
        Picture.Height = bitmap.PixelHeight;
        double centerX = Viewport.ActualWidth / 2 + offset.X;
        double centerY = Viewport.ActualHeight / 2 + offset.Y;
        if (zoom == 1 && PresentationSource.FromVisual(Viewport) is not null)
        {
            // Align the rotated image edges to the device pixel grid.
            var origin = Viewport.PointToScreen(default);
            double left = origin.X + centerX * dpi.DpiScaleX - width / 2.0;
            double top = origin.Y + centerY * dpi.DpiScaleY - height / 2.0;
            centerX += (Math.Round(left) - left) / dpi.DpiScaleX;
            centerY += (Math.Round(top) - top) / dpi.DpiScaleY;
        }
        Canvas.SetLeft(Picture, centerX - bitmap.PixelWidth / 2.0);
        Canvas.SetTop(Picture, centerY - bitmap.PixelHeight / 2.0);
        Status.Text += $"   ·   {width} × {height}   ·   {zoom:P0}";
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
    }

    private void ZoomAt(double factor, Point point)
    {
        if (bitmap is null)
            return;

        double next = Math.Clamp(zoom * factor, Math.Min(zoom, 0.02), 16);
        var fromCenter = point - new Point(Viewport.ActualWidth / 2, Viewport.ActualHeight / 2);
        offset = fromCenter + (offset - fromCenter) * (next / zoom);
        fit = false;
        zoom = next;
        Refresh();
    }

    private void OnViewportSize(object sender, SizeChangedEventArgs e) => Refresh();
    private void OnWheel(object sender, MouseWheelEventArgs e)
    {
        ZoomAt(Math.Pow(1.2, e.Delta / 120.0), e.GetPosition(Viewport));
        e.Handled = true;
    }

    private void OnPanStart(object sender, MouseButtonEventArgs e)
    {
        if (bitmap is null || !Viewport.CaptureMouse())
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
    private void OnRotate(object sender, RoutedEventArgs e) => Rotate();
    private void OnCopy(object sender, RoutedEventArgs e) => Copy();
    private void OnFullscreen(object sender, RoutedEventArgs e) => ToggleFullscreen();
    private void OnTheme(object sender, RoutedEventArgs e)
    {
        dark = !dark;
        ApplyTheme();
    }

    private void ApplyTheme()
    {
        Resources["Chrome"] = new SolidColorBrush(dark ? Color.FromRgb(34, 36, 40) : Color.FromRgb(242, 243, 245));
        Resources["Surface"] = new SolidColorBrush(dark ? Color.FromRgb(18, 19, 21) : Color.FromRgb(224, 226, 230));
        Resources["Ink"] = dark ? Brushes.WhiteSmoke : Brushes.Black;
        ThemeButton.Content = dark ? "Light theme" : "Dark theme";
        Refresh();
    }

    private void ResetView(bool fitImage)
    {
        fit = fitImage;
        zoom = 1;
        offset = default;
        Refresh();
    }

    private void Rotate()
    {
        turns = (turns + 1) % 4;
        offset = default;
        Refresh();
    }

    private async void Copy()
    {
        if (bitmap is null || selection is null)
            return;
        var token = selection.Token;
        var rotation = turns;
        try
        {
            var pixels = displayProfile is null ? bitmap : (await DecodeAsync(paths[index], null, token)).Sdr;
            if (!token.IsCancellationRequested)
                Clipboard.SetImage(rotation == 0 ? pixels : new TransformedBitmap(pixels, new RotateTransform(rotation * 90)));
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
        }
        catch (Exception error) when (error is ExternalException || IsImageError(error))
        {
            if (!token.IsCancellationRequested)
                Status.Text = "Could not copy this image. Check the file and try again.";
        }
    }

    private void OpenDialog()
    {
        var dialog = new OpenFileDialog
        {
            Filter = "Images|*.jpg;*.jpeg;*.jfif;*.png;*.bmp;*.gif;*.tif;*.tiff;*.webp;*.jxr;*.wdp;*.hdp|All files|*.*"
        };
        if (dialog.ShowDialog(this) == true)
            OpenFile(dialog.FileName);
    }

    private void ToggleFullscreen()
    {
        fullscreen = !fullscreen;
        if (fullscreen)
        {
            previousState = WindowState;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            WindowState = WindowState.Maximized;
        }
        else
        {
            WindowStyle = WindowStyle.SingleBorderWindow;
            ResizeMode = ResizeMode.CanResize;
            WindowState = previousState;
        }
        Toolbar.Visibility = Status.Visibility = fullscreen ? Visibility.Collapsed : Visibility.Visible;
    }

    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        var key = e.Key;
        bool control = Keyboard.Modifiers == ModifierKeys.Control;
        if (control && key == Key.O) OpenDialog();
        else if (control && key == Key.C) Copy();
        else if (control && key is Key.D0 or Key.NumPad0) ResetView(true);
        else if (control && key is Key.D1 or Key.NumPad1) ResetView(false);
        else if (key == Key.F11) ToggleFullscreen();
        else if (key == Key.Escape)
        {
            if (fullscreen) ToggleFullscreen();
            else Close();
        }
        else if (key is Key.Left or Key.Up) Navigate(-1);
        else if (key is Key.Right or Key.Down) Navigate(1);
        else if (key == Key.R) Rotate();
        else if (key is Key.Add or Key.OemPlus) ZoomAt(1.2, new Point(Viewport.ActualWidth / 2, Viewport.ActualHeight / 2));
        else if (key is Key.Subtract or Key.OemMinus) ZoomAt(1 / 1.2, new Point(Viewport.ActualWidth / 2, Viewport.ActualHeight / 2));
        else return;
        e.Handled = true;
    }
}
