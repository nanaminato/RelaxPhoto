using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace RelaxPhoto;

public partial class MainWindow
{
    private string fileSummary = "";
    private Color? tint;
    private bool autoColor = true;
    private int selectedThumbnail;
    private readonly DispatcherTimer zoomTimer = new() { Interval = TimeSpan.FromMilliseconds(15) };
    private readonly Stopwatch zoomClock = new();
    private double zoomTarget, zoomStart;
    private Point zoomAnchor;

    private void AlignTitle()
    {
        double left = LeftCommands.ActualWidth + 20, right = RightCommands.ActualWidth + 10;
        if (paths.Length > 0)
            left = right = Math.Max(left, right);
        PhotoTitle.Margin = new Thickness(left, 0, right, 0);
    }

    private async void LoadSummary(string path, BitmapSource image, CancellationToken token)
    {
        try
        {
            var result = await Task.Run(() =>
            {
                long bytes = new FileInfo(path).Length;
                // Viewer SDR frames are frozen Pbgra32. Sample a 5x5 grid without another decode.
                byte[] pixel = new byte[4];
                int r = 0, g = 0, b = 0, count = 0;
                for (int y = 1; y < 10; y += 2)
                for (int x = 1; x < 10; x += 2)
                {
                    token.ThrowIfCancellationRequested();
                    image.CopyPixels(new Int32Rect(image.PixelWidth * x / 10, image.PixelHeight * y / 10, 1, 1), pixel, 4, 0);
                    if (pixel[3] < 200) continue;
                    b += pixel[0]; g += pixel[1]; r += pixel[2]; count++;
                }
                Color? color = count == 0 ? null : Color.FromRgb((byte)(r / count), (byte)(g / count), (byte)(b / count));
                return (bytes, color);
            }, token);
            if (token.IsCancellationRequested) return;
            tint = result.color;
            UpdateBackdrop();
            UpdateFileSummary(path, result.bytes);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception error) when (IsImageError(error)) { Trace.WriteLine(error.Message); }
    }

    private void UpdateFileSummary(string path, long bytes)
    {
        string size = bytes >= 1048576 ? $"{bytes / 1048576d:0.##} MiB" :
            bytes >= 1024 ? $"{bytes / 1024d:0.#} KiB" : $"{bytes} B";
        fileSummary = $"   ·   {Path.GetExtension(path).TrimStart('.').ToUpperInvariant()}   ·   {size}";
        Refresh();
    }

    private void UpdateBackdrop()
    {
        var neutral = (SolidColorBrush)Resources["Surface"];
        Brush brush = neutral;
        if (autoColor && tint is Color sample && hdrHost is null && !SystemParameters.HighContrast)
        {
            byte Mix(byte value) => (byte)((neutral.Color.R * 92 + value * 8) / 100);
            var shade = Color.FromRgb(Mix(sample.R), Mix(sample.G), Mix(sample.B));
            brush = new LinearGradientBrush(shade, neutral.Color, 65);
            brush.Freeze();
        }
        Shell.Background = brush;
        Viewport.Background = brush == neutral ? neutral : Brushes.Transparent;
    }

    private void OnStripSize(object sender, SizeChangedEventArgs e) => CenterStrip();

    private void CenterStrip() =>
        StripScroll.ScrollToHorizontalOffset(Math.Max(0, (selectedThumbnail + 0.5) * 100 - StripScroll.ActualWidth / 2));

    private void OnStripWheel(object sender, MouseWheelEventArgs e)
    {
        if (e.Delta == 0) return;
        Navigate(-Math.Sign(e.Delta));
        e.Handled = true;
    }

    internal static double SnapZoom(double value) => Math.Abs(value - 1) <= 0.025 ? 1 : value;

    internal void WheelZoom(int delta, Point anchor)
    {
        if (bitmap is null || delta == 0) return;
        zoomStart = zoom;
        zoomAnchor = anchor;
        double basis = zoomTimer.IsEnabled ? zoomTarget : zoom;
        double next = Math.Clamp(basis * Math.Pow(1.2, delta / 120.0), Math.Pow(2, ZoomSlider.Minimum), 16);
        zoomTarget = basis == 1 ? next : SnapZoom(next);
        if (!SystemParameters.ClientAreaAnimation || SystemParameters.IsRemoteSession)
        {
            ZoomTo(zoomTarget, anchor);
            return;
        }
        zoomClock.Restart();
        zoomTimer.Start();
    }

    private void AnimateZoom()
    {
        double t = Math.Min(1, zoomClock.Elapsed.TotalMilliseconds / 110);
        double value = zoomTarget + (zoomStart - zoomTarget) * Math.Pow(1 - t, 3);
        if (t >= 1) zoomTimer.Stop();
        ZoomTo(value, zoomAnchor);
    }

    private static void FadeIn(UIElement element)
    {
        if (SystemParameters.ClientAreaAnimation && !SystemParameters.IsRemoteSession)
            element.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(110))
                { FillBehavior = FillBehavior.Stop });
    }
}
