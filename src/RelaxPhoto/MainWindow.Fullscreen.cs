using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;

namespace RelaxPhoto;

public partial class MainWindow
{
    private readonly DispatcherTimer fullscreenTimer = new() { Interval = TimeSpan.FromSeconds(2) };
    private bool showFooter, showNavigation;

    // WindowChrome can clip a maximized borderless HWND to the work area without
    // reducing its WPF client size. Keep layout inside the visible intersection.
    private void UpdateWorkArea()
    {
        if (fullscreen || WindowState != WindowState.Maximized || PresentationSource.FromVisual(this) is null)
        {
            Shell.Margin = default;
            return;
        }
        var work = DisplayColor.WorkArea(new WindowInteropHelper(this).Handle);
        if (work.IsEmpty) return;
        var start = PointFromScreen(work.TopLeft);
        var end = PointFromScreen(work.BottomRight);
        Shell.Margin = new Thickness(Math.Max(0, start.X), Math.Max(0, start.Y),
            Math.Max(0, ActualWidth - end.X), Math.Max(0, ActualHeight - end.Y));
    }

    internal void TrackFullscreenPointer(Point point)
    {
        if ((!fullscreen && WindowState != WindowState.Maximized) || dragPoint is not null || !IsActive)
            return;

        bool hadFooter = showFooter, hadNavigation = showNavigation;
        const double edge = 36;
        double rightEdge = ActualWidth - Shell.Margin.Right - (DetailsPanel.IsVisible ? DetailsPanel.ActualWidth : 0);
        if (fullscreen && point.Y >= ActualHeight - edge)
            showFooter = true;
        else if (paths.Length > 1 && (point.X <= Shell.Margin.Left + edge || (point.X <= rightEdge && point.X >= rightEdge - edge)))
            showNavigation = true;

        if (!showFooter && !showNavigation)
            return;

        if (hadFooter != showFooter || hadNavigation != showNavigation)
        {
            UpdateViewerControls();
            if (!hadFooter && showFooter) FadeIn(Footer);
            if (!hadNavigation && showNavigation) { FadeIn(PreviousButton); FadeIn(NextButton); }
        }
        fullscreenTimer.Stop();
        fullscreenTimer.Start();
    }

    private void HideFullscreenControls(bool force = false)
    {
        fullscreenTimer.Stop();
        if (!fullscreen && !force && !showNavigation)
            return;

        showFooter = !force && showFooter && (Footer.IsMouseOver || Footer.IsMouseCaptureWithin || activeMenu?.IsOpen == true);
        showNavigation = !force && showNavigation && (PreviousButton.IsMouseOver || NextButton.IsMouseOver);
        if (fullscreen && !showFooter && Footer.IsKeyboardFocusWithin)
            Keyboard.ClearFocus();
        UpdateViewerControls();
    }

    private void UpdateViewerControls()
    {
        // Native HDR child windows paint above WPF. Reserve space only on that path.
        bool immersive = fullscreen || WindowState == WindowState.Maximized;
        bool overlay = immersive && hdrHost is null;
        SlideButton.IsEnabled = paths.Length > 1;
        Grid.SetRow(Footer, fullscreen && overlay ? 1 : 2);
        Grid.SetColumn(Viewport, overlay ? 0 : 1);
        Grid.SetColumnSpan(Viewport, overlay ? 3 : 1);
        Footer.Visibility = (fullscreen ? showFooter : WindowState == WindowState.Maximized || paths.Length > 0)
            ? Visibility.Visible : Visibility.Collapsed;
        PreviousButton.Visibility = NextButton.Visibility = paths.Length > 1 && (!immersive || showNavigation)
            ? Visibility.Visible : Visibility.Collapsed;
    }
}
