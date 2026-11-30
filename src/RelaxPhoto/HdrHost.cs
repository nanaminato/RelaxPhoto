using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Media;

namespace RelaxPhoto;

internal sealed partial class HdrHost : HwndHost
{
    private HdrImage? source;
    private readonly bool requireHdr;
    private HdrPresenter? presenter;
    internal bool IsHdrOutput { get; private set; }

    internal HdrHost(HdrImage image, bool requireHdr = true)
    {
        source = image;
        this.requireHdr = requireHdr;
        Focusable = false;
        IsHitTestVisible = false;
    }

    internal bool Draw(Matrix transform, int imageWidth, int imageHeight, float background)
    {
        if (Handle == 0)
            return true;

        try
        {
            if (source is not null)
            {
                presenter = new HdrPresenter(Handle, source, requireHdr);
                source = null;
            }

            IsHdrOutput = presenter?.OutputUsesHdr() == true;
            if (presenter is null || (requireHdr && !IsHdrOutput))
                return false;
            if (GetClientRect(Handle, out var client) != 0)
                presenter.Draw(client.Right, client.Bottom, transform, imageWidth, imageHeight, background);
            return true;
        }
        catch (Exception error) when (error is COMException or NotSupportedException or EntryPointNotFoundException)
        {
            Trace.WriteLine($"RelaxPhoto HDR fallback: {error.Message}");
            return false;
        }
    }

    protected override HandleRef BuildWindowCore(HandleRef parent)
    {
        nint child = CreateWindowEx(0, "STATIC", "", 0x40000000, 0, 0, 1, 1, parent.Handle, 0, 0, 0);
        if (child == 0)
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastPInvokeError());
        return new HandleRef(this, child);
    }

    protected override void DestroyWindowCore(HandleRef hwnd)
    {
        presenter?.Dispose();
        presenter = null;
        source = null;
        DestroyWindow(hwnd.Handle);
    }

    protected override nint WndProc(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        if (msg == 0x0084) // WM_NCHITTEST
        {
            handled = true;
            return -1; // HTTRANSPARENT gives the parent viewport pointer input.
        }
        return base.WndProc(hwnd, msg, wParam, lParam, ref handled);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ClientRect
    {
        private int left, top;
        internal int Right, Bottom;
    }

    [LibraryImport("user32.dll", EntryPoint = "CreateWindowExW", StringMarshalling = StringMarshalling.Utf16,
        SetLastError = true)]
    private static partial nint CreateWindowEx(uint extendedStyle, string className, string windowName,
        uint style, int x, int y, int width, int height, nint parent, nint menu, nint instance, nint parameter);

    [LibraryImport("user32.dll")]
    private static partial int DestroyWindow(nint hwnd);

    [LibraryImport("user32.dll")]
    private static partial int GetClientRect(nint hwnd, out ClientRect rect);
}
