using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media.Imaging;

namespace RelaxPhoto;

internal static partial class Photo
{
    internal static bool CanEditCapturedTime(string path) =>
        Path.GetExtension(path).ToLowerInvariant() is ".jpg" or ".jpeg" or ".jfif" or ".tiff" or ".tif" or ".png";

    internal static PhotoProperties UpdateCapturedTime(string path, DateTime taken)
    {
        if (!CanEditCapturedTime(path))
            throw new NotSupportedException();

        string stagedPath = Path.Combine(Path.GetDirectoryName(path)!,
            $".relaxphoto-{Guid.NewGuid():N}{Path.GetExtension(path)}");
        using var original = new BufferedStream(OpenImage(path));
        long originalLength = original.Length;
        DateTime modified = File.GetLastWriteTimeUtc(path);
        bool created = false;
        try
        {
            using (var staged = new FileStream(stagedPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                created = true;
                original.CopyTo(staged);
            }

            WriteWindowsCaptureDate(stagedPath, taken);
            var properties = ReadProperties(stagedPath);
            if (properties.Taken != taken)
                throw new InvalidDataException("The updated capture time did not round-trip through WIC.");

            original.Position = 0;
            using (var staged = new BufferedStream(OpenImage(stagedPath)))
                VerifyPixels(original, staged);

            // Retain the filesystem modification date. Only the photo's capture date should change.
            File.SetLastWriteTimeUtc(stagedPath, modified);
            original.Dispose();
            var current = new FileInfo(path);
            if (current.Length != originalLength || current.LastWriteTimeUtc != modified)
                throw new IOException("The original file changed during verification.");
            File.Move(stagedPath, path, overwrite: true);
            return properties with { Modified = modified.ToLocalTime() };
        }
        finally
        {
            if (created)
                File.Delete(stagedPath);
        }
    }

    private static void VerifyPixels(Stream original, Stream staged)
    {
        var before = OpenDecoder(original).Frames;
        var after = OpenDecoder(staged).Frames;
        if (before.Count != after.Count)
            throw new InvalidDataException("The metadata handler changed the frame count.");

        long remaining = MaxPixels;
        for (int i = 0; i < before.Count; i++)
        {
            var left = before[i];
            var right = after[i];
            int width = left.PixelWidth;
            int height = left.PixelHeight;
            remaining -= (long)width * height;
            if (remaining < 0 || width > MaxDimension || height > MaxDimension ||
                width != right.PixelWidth || height != right.PixelHeight || left.Format != right.Format ||
                left.DpiX != right.DpiX || left.DpiY != right.DpiY ||
                ReadOrientation(left) != ReadOrientation(right))
                throw new InvalidDataException("The metadata handler changed image geometry or exceeded verification limits.");
            var leftPalette = left.Palette?.Colors;
            var rightPalette = right.Palette?.Colors;
            if ((leftPalette is null) != (rightPalette is null) ||
                (leftPalette is not null && rightPalette is not null && !leftPalette.SequenceEqual(rightPalette)))
                throw new InvalidDataException("The metadata handler changed the color palette.");

            int stride = checked((width * left.Format.BitsPerPixel + 7) / 8);
            const int rows = 16;
            var leftPixels = new byte[stride * rows];
            var rightPixels = new byte[stride * rows];
            for (int y = 0; y < height; y += rows)
            {
                int currentRows = Math.Min(rows, height - y);
                var region = new Int32Rect(0, y, width, currentRows);
                left.CopyPixels(region, leftPixels, stride, 0);
                right.CopyPixels(region, rightPixels, stride, 0);
                int length = stride * currentRows;
                if (!leftPixels.AsSpan(0, length).SequenceEqual(rightPixels.AsSpan(0, length)))
                    throw new InvalidDataException("The metadata handler changed decoded image pixels.");
            }
        }
    }

    private static unsafe void WriteWindowsCaptureDate(string path, DateTime taken)
    {
        int initialization = CoInitializeEx(0, 0);
        // An already-initialized STA is also suitable for the shell property store.
        if (initialization != unchecked((int)0x80010106)) // RPC_E_CHANGED_MODE
            Marshal.ThrowExceptionForHR(initialization);

        nint store = 0;
        try
        {
            var iid = new Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"); // IPropertyStore
            Marshal.ThrowExceptionForHR(SHGetPropertyStoreFromParsingName(path, 0, 2, &iid, &store)); // GPS_READWRITE
            var key = new PropertyKey(new Guid("14b81da1-0135-4d31-96d9-6cbfc9671a99"), 36867);
            var value = new FileTimeVariant { Type = 64, FileTime = taken.ToFileTime() }; // VT_FILETIME
            var slots = *(void***)store;
            var setValue = (delegate* unmanaged[Stdcall]<nint, PropertyKey*, FileTimeVariant*, int>)slots[6];
            var commit = (delegate* unmanaged[Stdcall]<nint, int>)slots[7];
            Marshal.ThrowExceptionForHR(setValue(store, &key, &value));
            Marshal.ThrowExceptionForHR(commit(store));
        }
        finally
        {
            if (store != 0)
                Marshal.Release(store);
            if (initialization >= 0)
                CoUninitialize();
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private record struct PropertyKey(Guid Format, uint Id);

    [StructLayout(LayoutKind.Explicit, Size = 24)]
    private struct FileTimeVariant
    {
        [FieldOffset(0)] internal ushort Type;
        [FieldOffset(8)] internal long FileTime;
    }

    [LibraryImport("shell32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static unsafe partial int SHGetPropertyStoreFromParsingName(string path, nint bindingContext, uint flags,
        Guid* iid, nint* store);

    [LibraryImport("ole32.dll")]
    private static partial int CoInitializeEx(nint reserved, uint flags);

    [LibraryImport("ole32.dll")]
    private static partial void CoUninitialize();
}
