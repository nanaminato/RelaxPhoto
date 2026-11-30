using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace RelaxPhoto;

internal sealed record HdrImage(int Width, int Height, Half[] Pixels)
{
    internal static (BitmapSource Sdr, HdrImage? Hdr)? Decode(BitmapFrame frame, Transform orientation,
        bool retainHdr, CancellationToken token)
    {
        if (frame.Format != PixelFormats.Rgba128Float && frame.Format != PixelFormats.Prgba128Float &&
            frame.Format != PixelFormats.Rgb128Float)
            return null;

        var straight = new FormatConvertedBitmap(frame, PixelFormats.Rgba128Float, null, 0);
        BitmapSource oriented = orientation.Value.IsIdentity ? straight : new TransformedBitmap(straight, orientation);
        int width = oriented.PixelWidth;
        int height = oriented.PixelHeight;
        var sdr = new byte[checked(width * height * 4)];
        var hdr = retainHdr ? new Half[sdr.Length] : null;
        var row = new float[width * 4];
        double peak = 0;
        for (int y = 0; y < height; y++)
        {
            token.ThrowIfCancellationRequested();
            oriented.CopyPixels(new Int32Rect(0, y, width, 1), row, width * 16, 0);
            for (int x = 0; x < width * 4; x += 4)
            {
                int i = y * width * 4 + x;
                double r = Channel(row[x]);
                double g = Channel(row[x + 1]);
                double b = Channel(row[x + 2]);
                double a = Math.Clamp(Channel(row[x + 3]), 0, 1);
                if (a > 0)
                    peak = Math.Max(peak, Math.Max(r, Math.Max(g, b)));
                if (hdr is not null)
                {
                    hdr[i] = (Half)(r * a);
                    hdr[i + 1] = (Half)(g * a);
                    hdr[i + 2] = (Half)(b * a);
                    hdr[i + 3] = (Half)a;
                }

                double brightest = Math.Max(r, Math.Max(g, b));
                double scale = brightest > 0.75
                    ? (0.75 + 0.25 * (brightest - 0.75) / (brightest - 0.5)) / brightest
                    : 1;
                sdr[i] = EncodeSrgb(b * scale, a);
                sdr[i + 1] = EncodeSrgb(g * scale, a);
                sdr[i + 2] = EncodeSrgb(r * scale, a);
                sdr[i + 3] = (byte)Math.Round(a * 255);
            }
        }

        var preview = BitmapSource.Create(width, height, 96, 96, PixelFormats.Pbgra32, null, sdr, width * 4);
        preview.Freeze();
        return (preview, hdr is not null && peak > 1.01 ? new HdrImage(width, height, hdr) : null);
    }

    private static double Channel(float value) => float.IsNaN(value) ? 0 : Math.Clamp(value, -0.5, 125);

    private static byte EncodeSrgb(double linear, double alpha)
    {
        linear = Math.Clamp(linear, 0, 1);
        double encoded = linear <= 0.0031308 ? linear * 12.92 : 1.055 * Math.Pow(linear, 1 / 2.4) - 0.055;
        return (byte)Math.Round(encoded * alpha * 255);
    }
}