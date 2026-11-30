using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace RelaxPhoto;

internal static partial class Photo
{
    internal const long CacheBudget = 256L * 1024 * 1024;
    private const long MaxPixels = 40_000_000;
    private const int MaxDimension = 16_384;

    internal static BitmapSource Decode(string path, CancellationToken token, long byteLimit = long.MaxValue,
        string? displayProfile = null) => DecodeViewerImage(path, token, byteLimit, displayProfile, false).Sdr;

    internal static (BitmapSource Sdr, HdrImage? Hdr) DecodeViewerImage(string path,
        CancellationToken token, long byteLimit, string? displayProfile, bool retainHdr)
    {
        token.ThrowIfCancellationRequested();
        using var stream = OpenImage(path);
        var decoder = OpenDecoder(stream);
        var frame = CheckedFrame(decoder);
        if ((long)frame.PixelWidth * frame.PixelHeight * 4 > byteLimit)
            throw new InvalidDataException("The image exceeds the prefetch memory budget.");

        token.ThrowIfCancellationRequested();
        var transform = OrientationTransform(ReadOrientation(frame));
        // WIC JPEG XR with floating-point channels uses linear scRGB. Integer input
        // stays on the SDR/ICC path even if the file uses a JPEG XR extension.
        if (decoder is WmpBitmapDecoder && HdrImage.Decode(frame, transform, retainHdr, token) is { } hdr)
            return (DisplayColor.ConvertSrgb(hdr.Sdr, displayProfile), hdr.Hdr);

        BitmapSource pixels = new FormatConvertedBitmap(DisplayColor.Convert(frame, displayProfile),
            PixelFormats.Pbgra32, null, 0);
        if (!transform.Value.IsIdentity)
            pixels = new TransformedBitmap(pixels, transform);

        // Materialize while the stream is open, including for lazy third-party WIC codecs.
        var result = new CachedBitmap(pixels, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        result.Freeze();
        token.ThrowIfCancellationRequested();
        return (result, null);
    }

    internal static PhotoProperties ReadProperties(string path)
    {
        using var stream = new BufferedStream(OpenImage(path));
        var frame = CheckedFrame(OpenDecoder(stream));
        DateTime? taken = null;
        try
        {
            if (frame.Metadata is BitmapMetadata metadata &&
                DateTime.TryParse(metadata.DateTaken, CultureInfo.CurrentCulture, DateTimeStyles.AllowWhiteSpaces, out var date))
                taken = date;
        }
        catch (Exception error) when (error is NotSupportedException or ArgumentException or COMException or FileFormatException)
        {
        }
        bool quarterTurn = ReadOrientation(frame) is >= 5 and <= 8;
        return new PhotoProperties(stream.Length, File.GetLastWriteTime(path), taken,
            quarterTurn ? frame.PixelHeight : frame.PixelWidth, quarterTurn ? frame.PixelWidth : frame.PixelHeight,
            quarterTurn ? frame.DpiY : frame.DpiX, quarterTurn ? frame.DpiX : frame.DpiY, frame.Format.BitsPerPixel);
    }

    internal static BitmapSource DecodeThumbnail(string path)
    {
        using var stream = OpenImage(path);
        var frame = CheckedFrame(OpenDecoder(stream));
        int orientation = ReadOrientation(frame);
        bool limitWidth = frame.PixelWidth >= frame.PixelHeight;

        using var pixels = OpenImage(path);
        var thumbnail = new BitmapImage();
        thumbnail.BeginInit();
        thumbnail.StreamSource = pixels;
        thumbnail.CacheOption = BitmapCacheOption.OnLoad;
        thumbnail.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
        if (limitWidth)
            thumbnail.DecodePixelWidth = Math.Min(frame.PixelWidth, 128);
        else
            thumbnail.DecodePixelHeight = Math.Min(frame.PixelHeight, 128);
        thumbnail.EndInit();

        BitmapSource result = orientation == 1 ? thumbnail : new TransformedBitmap(thumbnail, OrientationTransform(orientation));
        result.Freeze();
        return result;
    }

    private static FileStream OpenImage(string path)
    {
        var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        if (stream.Length <= 256L * 1024 * 1024)
            return stream;
        stream.Dispose();
        throw new ImageLimitException("FileLimit");
    }

    private static BitmapDecoder OpenDecoder(Stream stream) => BitmapDecoder.Create(stream,
        BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None);

    private static BitmapFrame CheckedFrame(BitmapDecoder decoder)
    {
        var frame = decoder.Frames[0];
        if (frame.PixelWidth > MaxDimension || frame.PixelHeight > MaxDimension ||
            (long)frame.PixelWidth * frame.PixelHeight > MaxPixels)
            throw new ImageLimitException("PixelLimit");
        return frame;
    }

    private static int ReadOrientation(BitmapFrame frame)
    {
        try
        {
            if (frame.Metadata is BitmapMetadata metadata)
            {
                foreach (var query in new[] { "/app1/ifd/{ushort=274}", "/ifd/{ushort=274}", "/eXIf/ifd/{ushort=274}" })
                {
                    if (metadata.ContainsQuery(query) && metadata.GetQuery(query) is ushort orientation)
                        return orientation;
                }
            }
        }
        catch (Exception error) when (error is NotSupportedException or ArgumentException or COMException or FileFormatException)
        {
            // A malformed or unsupported metadata block need not prevent display.
        }

        return 1;
    }

    internal static Transform OrientationTransform(int orientation) => orientation switch
    {
        2 => new ScaleTransform(-1, 1),
        3 => new RotateTransform(180),
        4 => new ScaleTransform(1, -1),
        5 => new MatrixTransform(0, 1, 1, 0, 0, 0),
        6 => new RotateTransform(90),
        7 => new MatrixTransform(0, -1, -1, 0, 0, 0),
        8 => new RotateTransform(270),
        _ => Transform.Identity
    };

    internal static string[] Browse(string path, CancellationToken token)
    {
        var directory = Path.GetDirectoryName(path)!;
        var paths = new List<string>();
        foreach (var candidate in Directory.EnumerateFiles(directory))
        {
            token.ThrowIfCancellationRequested();
            if (Path.GetExtension(candidate).ToLowerInvariant() is
                ".jpg" or ".jpeg" or ".jfif" or ".png" or ".bmp" or ".gif" or ".tif" or ".tiff" or ".webp"
                or ".jxr" or ".wdp" or ".hdp")
                paths.Add(candidate);
        }

        if (!paths.Contains(path, StringComparer.Ordinal) &&
            !paths.Contains(path, StringComparer.OrdinalIgnoreCase))
            paths.Add(path);
        paths.Sort(ComparePaths);
        return paths.ToArray();
    }

    internal static int ComparePaths(string left, string right)
    {
        int order = StrCmpLogicalW(Path.GetFileName(left), Path.GetFileName(right));
        return order != 0 ? order : StringComparer.Ordinal.Compare(left, right);
    }

    [LibraryImport("shlwapi.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int StrCmpLogicalW(string left, string right);
}

internal sealed class ImageLimitException(string resourceKey) : IOException
{
    internal string ResourceKey { get; } = resourceKey;
}

internal sealed record PhotoProperties(long Bytes, DateTime Modified, DateTime? Taken, int Width, int Height,
    double DpiX, double DpiY, int BitDepth);
