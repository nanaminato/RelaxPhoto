using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace RelaxPhoto;

internal static partial class DisplayColor
{
    internal static BitmapSource Convert(BitmapFrame frame, string? displayProfile)
    {
        ColorContext? embedded = null;
        try
        {
            embedded = frame.ColorContexts?.FirstOrDefault();
        }
        catch (Exception error) when (IsProfileError(error))
        {
            // WIC can reject a corrupt color context while still decoding its pixels.
        }

        if (displayProfile is null && embedded is null)
            return frame;

        var srgb = new ColorContext(PixelFormats.Bgra32);
        if (displayProfile is not null)
        {
            try
            {
                var destination = new ColorContext(new Uri(displayProfile));
                return TryTransform(frame, embedded ?? srgb, destination) ??
                    TryTransform(frame, srgb, destination) ??
                    TryTransform(frame, embedded, srgb) ?? frame;
            }
            catch (Exception error) when (IsProfileError(error))
            {
                // Retry against sRGB if the monitor profile cannot be used.
            }
        }

        return TryTransform(frame, embedded, srgb) ?? frame;
    }

    internal static BitmapSource ConvertSrgb(BitmapSource source, string? displayProfile)
    {
        if (displayProfile is null)
            return source;

        try
        {
            var straight = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
            var destination = new ColorContext(new Uri(displayProfile));
            var converted = new ColorConvertedBitmap(straight, new ColorContext(PixelFormats.Bgra32),
                destination, PixelFormats.Bgra32);
            var premultiplied = new FormatConvertedBitmap(converted, PixelFormats.Pbgra32, null, 0);
            var cached = new CachedBitmap(premultiplied, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            cached.Freeze();
            return cached;
        }
        catch (Exception error) when (IsProfileError(error))
        {
            return source;
        }
    }

    private static BitmapSource? TryTransform(BitmapFrame frame, ColorContext? source, ColorContext destination)
    {
        if (source is null)
            return null;
        // Indexed PNG/GIF and many RGB codec outputs need an explicit straight-alpha
        // format for WIC's color transform. Keep native CMYK data for its own profile.
        BitmapSource pixels = frame.Format == PixelFormats.Cmyk32 ? frame :
            new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0);
        try
        {
            return new ColorConvertedBitmap(pixels, source, destination, PixelFormats.Bgra32);
        }
        catch (Exception error) when (IsProfileError(error))
        {
            return null;
        }
    }

    private static bool IsProfileError(Exception error) =>
        error is IOException or ArgumentException or InvalidOperationException or NotSupportedException
            or COMException or UnauthorizedAccessException or FileFormatException;

    internal static nint GetMonitor(nint window) => MonitorFromWindow(window, 2); // MONITOR_DEFAULTTONEAREST

    internal static unsafe System.Windows.Rect WorkArea(nint window)
    {
        var info = new MonitorInfo { Size = (uint)sizeof(MonitorInfo) };
        if (GetMonitorInfo(GetMonitor(window), &info) == 0)
            return System.Windows.Rect.Empty;
        return new System.Windows.Rect(info.Work[0], info.Work[1],
            info.Work[2] - info.Work[0], info.Work[3] - info.Work[1]);
    }

    internal static unsafe string? GetProfile(nint monitor)
    {
        var info = new MonitorInfo { Size = (uint)sizeof(MonitorInfo) };
        if (monitor == 0 || GetMonitorInfo(monitor, &info) == 0)
            return null;

        var dc = CreateDC("DISPLAY", new string(info.Device), 0, 0);
        if (dc == 0)
            return null;

        try
        {
            uint length = 1024;
            char* path = stackalloc char[(int)length];
            if (GetICMProfile(dc, ref length, path) == 0)
                return null;

            var profile = new string(path);
            return Path.IsPathFullyQualified(profile) ? profile : null;
        }
        finally
        {
            DeleteDC(dc);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private unsafe struct MonitorInfo
    {
        internal uint Size;
        private fixed int monitor[4];
        internal fixed int Work[4];
        private uint flags;
        internal fixed char Device[32];
    }

    [LibraryImport("user32.dll")]
    private static partial nint MonitorFromWindow(nint window, uint flags);

    [LibraryImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
    private static unsafe partial int GetMonitorInfo(nint monitor, MonitorInfo* info);

    [LibraryImport("gdi32.dll", EntryPoint = "CreateDCW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint CreateDC(string driver, string device, nint port, nint devMode);

    [LibraryImport("gdi32.dll", EntryPoint = "GetICMProfileW")]
    private static unsafe partial int GetICMProfile(nint dc, ref uint length, char* filename);

    [LibraryImport("gdi32.dll")]
    private static partial int DeleteDC(nint dc);
}
