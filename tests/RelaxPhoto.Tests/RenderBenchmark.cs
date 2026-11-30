using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using RelaxPhoto;

internal static class RenderBenchmark
{
    internal static int Run(string[] args)
    {
        if (args is not ["--render-benchmark", "wpf" or "direct2d", "3840" or "7680"])
        {
            Console.Error.WriteLine("Usage: --render-benchmark wpf|direct2d 3840|7680");
            return 2;
        }

        bool direct2D = args[1] == "direct2d";
        int width = int.Parse(args[2]);
        int height = width * 9 / 16;
        var viewport = new Grid { ClipToBounds = true, Background = Brushes.Black };
        var layer = new Canvas();
        viewport.Children.Add(layer);
        var window = new Window { Width = 1100, Height = 720, Content = viewport, Title = "RelaxPhoto render benchmark" };
        window.Show();
        Flush();
        try
        {
            var dpi = VisualTreeHelper.GetDpi(viewport);
            using var process = Process.GetCurrentProcess();
            process.Refresh();
            long baseline = process.WorkingSet64;
            var frameTime = new double[120];
            var dispatchTime = new double[120];
            int frame = 0;
            double previous = 0;
            long sampledPeak = 0;
            TimeSpan cpuStart = default;
            var timer = new Stopwatch();
            var pump = new DispatcherFrame();
            var timeout = new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
            var replay = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(16.67) };
            timeout.Tick += (_, _) => pump.Continue = false;

            var wpf = direct2D ? null : new Image { Source = CreateWpfImage(width, height), Width = width, Height = height };
            var transform = new MatrixTransform();
            using var host = direct2D ? new HdrHost(CreateFloatImage(width, height), requireHdr: false) : null;
            var preparation = Stopwatch.StartNew();
            if (host is not null)
                viewport.Children.Add(host);
            else
            {
                wpf!.RenderTransform = transform;
                RenderOptions.SetBitmapScalingMode(wpf, BitmapScalingMode.HighQuality);
                layer.Children.Add(wpf);
            }
            Flush();
            Draw(0);
            Flush();
            preparation.Stop();

            replay.Tick += OnRendering;
            try
            {
                timer.Start();
                timeout.Start();
                replay.Start();
                Dispatcher.PushFrame(pump);
            }
            finally
            {
                timeout.Stop();
                replay.Stop();
                replay.Tick -= OnRendering;
            }

            if (frame != 150)
                throw new InvalidOperationException($"Expected 150 rendering callbacks. Received {frame}.");

            process.Refresh();
            Console.WriteLine($"{args[1]} {width}x{height}: viewport {viewport.ActualWidth * dpi.DpiScaleX:F0}x{viewport.ActualHeight * dpi.DpiScaleY:F0} px, WPF tier {RenderCapability.Tier >> 16}");
            Console.WriteLine($"Setup and first draw {preparation.Elapsed.TotalMilliseconds:F1} ms; callback spacing p50/p95 {Percentile(frameTime, 0.5):F2}/{Percentile(frameTime, 0.95):F2} ms");
            Console.WriteLine($"App submission p50/p95 {Percentile(dispatchTime, 0.5):F3}/{Percentile(dispatchTime, 0.95):F3} ms; process CPU {(process.TotalProcessorTime - cpuStart).TotalMilliseconds:F0} ms");
            Console.WriteLine($"Working set growth after warmup {sampledPeak - baseline} bytes; sampled absolute peak {sampledPeak} bytes");
            return 0;

            void OnRendering(object? sender, EventArgs e)
            {
                double now = timer.Elapsed.TotalMilliseconds;
                if (frame == 30)
                    cpuStart = process.TotalProcessorTime;
                var submit = Stopwatch.StartNew();
                Draw(frame + 1);
                if (frame >= 30)
                {
                    frameTime[frame - 30] = now - previous;
                    dispatchTime[frame - 30] = submit.Elapsed.TotalMilliseconds;
                    if (frame % 10 == 0 || frame == 149)
                    {
                        process.Refresh();
                        sampledPeak = Math.Max(sampledPeak, process.WorkingSet64);
                    }
                }
                previous = now;
                frame++;
                if (frame == 150)
                    pump.Continue = false;
            }

            void Draw(int step)
            {
                double fit = Math.Min(viewport.ActualWidth * dpi.DpiScaleX / width,
                    viewport.ActualHeight * dpi.DpiScaleY / height);
                double zoom = fit + (1 - fit) * (1 - Math.Cos(step * 0.08)) / 2;
                var pixelMatrix = new Matrix(zoom, 0, 0, zoom,
                    (viewport.ActualWidth * dpi.DpiScaleX - width * zoom) / 2 + Math.Sin(step * 0.06) * 100,
                    (viewport.ActualHeight * dpi.DpiScaleY - height * zoom) / 2);
                if (host is not null)
                {
                    if (host.Handle == 0 || !host.Draw(pixelMatrix, width, height, 0))
                        throw new InvalidOperationException("Direct2D frame was not submitted.");
                }
                else
                {
                    pixelMatrix.Scale(1 / dpi.DpiScaleX, 1 / dpi.DpiScaleY);
                    transform.Matrix = pixelMatrix;
                }
            }
        }
        finally
        {
            window.Close();
        }
    }

    private static BitmapSource CreateWpfImage(int width, int height)
    {
        var pixels = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int i = (y * width + x) * 4;
                pixels[i] = (byte)(x ^ y);
                pixels[i + 1] = (byte)y;
                pixels[i + 2] = (byte)x;
                pixels[i + 3] = 255;
            }
        }
        var source = BitmapSource.Create(width, height, 96, 96, PixelFormats.Pbgra32, null, pixels, width * 4);
        source.Freeze();
        return source;
    }

    private static HdrImage CreateFloatImage(int width, int height)
    {
        var pixels = new Half[width * height * 4];
        var linear = Enumerable.Range(0, 256).Select(value =>
        {
            double encoded = value / 255.0;
            return (Half)(encoded < 0.04045 ? encoded / 12.92 : Math.Pow((encoded + 0.055) / 1.055, 2.4));
        }).ToArray();
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int i = (y * width + x) * 4;
                pixels[i] = linear[(byte)x];
                pixels[i + 1] = linear[(byte)y];
                pixels[i + 2] = linear[(byte)(x ^ y)];
                pixels[i + 3] = (Half)1;
            }
        }
        return new HdrImage(width, height, pixels);
    }

    private static double Percentile(double[] values, double percentile)
    {
        Array.Sort(values);
        return values[(int)Math.Ceiling(values.Length * percentile) - 1];
    }

    private static void Flush() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
}
