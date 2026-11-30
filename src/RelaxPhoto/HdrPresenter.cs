using System.Runtime.InteropServices;
using System.Windows.Media;

namespace RelaxPhoto;

// Owns only the native resources for one photo viewport. The desktop shell and
// SDR renderer remain WPF. COM slots follow the Windows SDK interface definitions.
internal sealed unsafe partial class HdrPresenter : IDisposable
{
    private const uint Rgba16Float = 10;
    private const uint ScRgb = 1;
    private const uint Hdr10 = 12;
    private nint device;
    private nint swapChain;
    private nint context;
    private nint target;
    private nint image;
    private int bufferWidth;
    private int bufferHeight;

    internal HdrPresenter(nint window, HdrImage source, bool requireHdrOutput = true)
    {
        nint dxgiDevice = 0;
        nint adapter = 0;
        nint factory = 0;
        nint baseChain = 0;
        nint d2dDevice = 0;
        try
        {
            nint d3dDevice = 0;
            Check(D3D11CreateDevice(0, 1, 0, 0x20, null, 0, 7, &d3dDevice, null, null));
            device = d3dDevice;

            dxgiDevice = Query(device, "54ec77fa-1377-44e6-8c32-88fd5f44c84c"); // IDXGIDevice
            Check(((delegate* unmanaged[Stdcall]<nint, nint*, int>)Slot(dxgiDevice, 7))(dxgiDevice, &adapter));
            var factoryId = new Guid("50c83a1c-e072-4c48-87b0-3630fa36a6d0"); // IDXGIFactory2
            Check(((delegate* unmanaged[Stdcall]<nint, Guid*, nint*, int>)Slot(adapter, 6))(adapter, &factoryId, &factory));

            var desc = new SwapChainDescription
            {
                Format = Rgba16Float,
                SampleCount = 1,
                Usage = 0x20,
                BufferCount = 2,
                SwapEffect = 4
            };
            Check(((delegate* unmanaged[Stdcall]<nint, nint, nint, SwapChainDescription*, nint, nint, nint*, int>)
                Slot(factory, 15))(factory, device, window, &desc, 0, 0, &baseChain));
            swapChain = Query(baseChain, "94d99bdb-f1f8-4ab0-b236-7da0170edab1"); // IDXGISwapChain3

            if (requireHdrOutput && !OutputUsesHdr())
                throw new NotSupportedException("The current output is not in HDR mode.");

            uint support = 0;
            Check(((delegate* unmanaged[Stdcall]<nint, uint, uint*, int>)Slot(swapChain, 37))(swapChain, ScRgb, &support));
            if ((support & 1) == 0)
                throw new NotSupportedException("The swap chain cannot present scRGB.");
            Check(((delegate* unmanaged[Stdcall]<nint, uint, int>)Slot(swapChain, 38))(swapChain, ScRgb));

            Check(D2D1CreateDevice(dxgiDevice, 0, &d2dDevice));
            nint drawingContext = 0;
            Check(((delegate* unmanaged[Stdcall]<nint, uint, nint*, int>)Slot(d2dDevice, 4))(d2dDevice, 0, &drawingContext));
            context = drawingContext;

            var size = new PixelSize((uint)source.Width, (uint)source.Height);
            var props = new BitmapProperties { Format = Rgba16Float, Alpha = 1, DpiX = 96, DpiY = 96 };
            nint bitmap = 0;
            fixed (Half* pixels = source.Pixels)
                Check(((delegate* unmanaged[Stdcall]<nint, PixelSize, void*, uint, BitmapProperties*, nint*, int>)
                    Slot(context, 57))(context, size, pixels, (uint)source.Width * 8, &props, &bitmap));
            image = bitmap;
        }
        catch
        {
            Dispose();
            throw;
        }
        finally
        {
            Release(ref d2dDevice);
            Release(ref baseChain);
            Release(ref factory);
            Release(ref adapter);
            Release(ref dxgiDevice);
        }
    }

    internal bool OutputUsesHdr()
    {
        nint output = 0;
        nint output6 = 0;
        try
        {
            Check(((delegate* unmanaged[Stdcall]<nint, nint*, int>)Slot(swapChain, 15))(swapChain, &output));
            output6 = Query(output, "068346e8-aaec-4b84-add7-137f513f77a1"); // IDXGIOutput6
            OutputDescription desc = default;
            Check(((delegate* unmanaged[Stdcall]<nint, OutputDescription*, int>)Slot(output6, 27))(output6, &desc));
            return desc.BitsPerColor >= 10 && desc.ColorSpace == Hdr10;
        }
        finally
        {
            Release(ref output6);
            Release(ref output);
        }
    }

    internal void Draw(int width, int height, Matrix transform, int imageWidth, int imageHeight, float background)
    {
        if (width <= 0 || height <= 0)
            return;
        if (width != bufferWidth || height != bufferHeight)
            Resize(width, height);

        var matrix = new Transform((float)transform.M11, (float)transform.M12, (float)transform.M21,
            (float)transform.M22, (float)transform.OffsetX, (float)transform.OffsetY);
        var color = new Color(background, background, background, 1);
        var bounds = new Rectangle(0, 0, imageWidth, imageHeight);
        ((delegate* unmanaged[Stdcall]<nint, void>)Slot(context, 48))(context); // BeginDraw
        ((delegate* unmanaged[Stdcall]<nint, Color*, void>)Slot(context, 47))(context, &color);
        ((delegate* unmanaged[Stdcall]<nint, Transform*, void>)Slot(context, 30))(context, &matrix);
        ((delegate* unmanaged[Stdcall]<nint, nint, Rectangle*, float, uint, nint, nint, void>)
            Slot(context, 85))(context, image, &bounds, 1, 1, 0, 0); // Linear interpolation
        Check(((delegate* unmanaged[Stdcall]<nint, nint, nint, int>)Slot(context, 49))(context, 0, 0));
        Check(((delegate* unmanaged[Stdcall]<nint, uint, uint, int>)Slot(swapChain, 8))(swapChain, 0, 0));
    }

    private void Resize(int width, int height)
    {
        var setTarget = (delegate* unmanaged[Stdcall]<nint, nint, void>)Slot(context, 74);
        setTarget(context, 0);
        Release(ref target);
        Check(((delegate* unmanaged[Stdcall]<nint, uint, uint, uint, uint, uint, int>)
            Slot(swapChain, 13))(swapChain, 0, (uint)width, (uint)height, 0, 0));

        var surfaceId = new Guid("cafcb56c-6ac3-4889-bf47-9e23bbd260ec"); // IDXGISurface
        nint surface = 0;
        try
        {
            Check(((delegate* unmanaged[Stdcall]<nint, uint, Guid*, nint*, int>)
                Slot(swapChain, 9))(swapChain, 0, &surfaceId, &surface));
            var props = new BitmapProperties { Format = Rgba16Float, Alpha = 3, DpiX = 96, DpiY = 96, Options = 3 };
            nint bitmap = 0;
            Check(((delegate* unmanaged[Stdcall]<nint, nint, BitmapProperties*, nint*, int>)
                Slot(context, 62))(context, surface, &props, &bitmap));
            target = bitmap;
            setTarget(context, target);
            bufferWidth = width;
            bufferHeight = height;
        }
        finally
        {
            Release(ref surface);
        }
    }

    public void Dispose()
    {
        Release(ref image);
        Release(ref target);
        Release(ref context);
        Release(ref swapChain);
        Release(ref device);
    }

    private static void* Slot(nint instance, int index) => (*(void***)instance)[index];

    private static nint Query(nint instance, string id)
    {
        var guid = new Guid(id);
        nint value = 0;
        Check(((delegate* unmanaged[Stdcall]<nint, Guid*, nint*, int>)Slot(instance, 0))(instance, &guid, &value));
        return value;
    }

    private static void Release(ref nint instance)
    {
        if (instance == 0)
            return;
        ((delegate* unmanaged[Stdcall]<nint, uint>)Slot(instance, 2))(instance);
        instance = 0;
    }

    private static void Check(int result)
    {
        if (result < 0)
            throw new COMException($"DirectX operation failed (0x{result:X8}).", result);
    }

    [StructLayout(LayoutKind.Sequential)]
    private record struct PixelSize(uint Width, uint Height);

    [StructLayout(LayoutKind.Sequential)]
    private record struct Transform(float M11, float M12, float M21, float M22, float X, float Y);

    [StructLayout(LayoutKind.Sequential)]
    private record struct Rectangle(float Left, float Top, float Right, float Bottom);

    [StructLayout(LayoutKind.Sequential)]
    private record struct Color(float R, float G, float B, float A);

    [StructLayout(LayoutKind.Sequential)]
    private struct SwapChainDescription
    {
        internal uint Width, Height, Format, Stereo, SampleCount, SampleQuality, Usage, BufferCount,
            Scaling, SwapEffect, Alpha, Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapProperties
    {
        internal uint Format, Alpha;
        internal float DpiX, DpiY;
        internal uint Options;
        internal nint ColorContext;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct OutputDescription
    {
        private fixed char name[32];
        private fixed int desktop[4];
        private uint attached, rotation;
        private nint monitor;
        internal uint BitsPerColor, ColorSpace;
        private fixed float luminanceAndChromaticity[11];
    }

    [LibraryImport("d3d11.dll")]
    private static partial int D3D11CreateDevice(nint adapter, uint driverType, nint software, uint flags,
        uint* levels, uint levelCount, uint sdk, nint* d3dDevice, uint* level, nint* immediateContext);

    [LibraryImport("d2d1.dll")]
    private static partial int D2D1CreateDevice(nint dxgiDevice, nint properties, nint* d2dDevice);
}
