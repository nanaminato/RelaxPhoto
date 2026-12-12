using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace RelaxPhoto;

public partial class MainWindow
{
    private readonly DispatcherTimer slideTimer = new() { Interval = TimeSpan.FromSeconds(4) };

    private void OnSlides(object sender, RoutedEventArgs e) => ToggleSlides();

    private void ToggleSlides()
    {
        if (slideTimer.IsEnabled) { StopSlides(); return; }
        if (paths.Length < 2) return;
        if (!fullscreen) ToggleFullscreen();
        slideTimer.Start();
        SlideButton.SetResourceReference(ToolTipProperty, "Stop");
        SlideGlyph.Text = "Ⅱ";
    }

    private void StopSlides()
    {
        slideTimer.Stop();
        SlideButton.SetResourceReference(ToolTipProperty, "Play");
        SlideGlyph.Text = "▷";
    }

    internal void AdvanceSlide()
    {
        if (paths.Length < 2) { StopSlides(); return; }
        if (!IsActive || messageKey == "Loading" || activeMenu?.IsOpen == true) return;
        index = (index + 1) % paths.Length;
        SelectPhoto();
    }

    private ContextMenu? activeMenu;

    private ContextMenu CreateMenu(Button owner, PlacementMode placement)
    {
        var menu = new ContextMenu
        {
            PlacementTarget = owner, Placement = placement,
            Style = (Style)Resources["Flyout"],
            MinWidth = owner == MoreButton ? 256 : 192,
            MaxHeight = Math.Max(160, SystemParameters.WorkArea.Height - 32),
            HorizontalOffset = -8, VerticalOffset = placement == PlacementMode.Bottom ? -2 : 6
        };
        foreach (string key in new[] { "MenuSurface", "Line", "Accent", "Ink", "Muted", "Hover" })
            menu.Resources[key] = Resources[key];
        menu.Closed += (_, _) =>
        {
            if (owner.ContextMenu == menu) owner.ContextMenu = null;
            if (activeMenu == menu) activeMenu = null;
            if (fullscreen && showFooter) fullscreenTimer.Start();
        };
        owner.ContextMenu = menu;
        activeMenu = menu;
        return menu;
    }

    private MenuItem AddCommand(ItemsControl parent, string label, Action action,
        bool enabled = true, bool selected = false, string shortcut = "", string glyph = "")
    {
        var item = new MenuItem
        {
            Header = label, IsEnabled = enabled, IsChecked = selected,
            InputGestureText = shortcut, Tag = glyph, Style = (Style)Resources["FlyoutItem"]
        };
        item.Click += (_, _) => action();
        parent.Items.Add(item);
        return item;
    }

    private void OnMore(object sender, RoutedEventArgs e)
    {
        var menu = CreateMenu(MoreButton, PlacementMode.Bottom);
        bool file = paths.Length > 0;
        AddCommand(menu, Text("Open"), OpenDialog, shortcut: "Ctrl+O", glyph: "\uE8E5");
        AddCommand(menu, Text("OpenWith"), () => OnOpenWith(this, e), file, glyph: "\uE8A7");
        AddCommand(menu, Text("OpenLocation"), () => OnOpenLocation(this, e), file, glyph: "\uE838");
        menu.Items.Add(new Separator { Style = (Style)Resources["FlyoutDivider"] });
        AddCommand(menu, Text("CopyImage"), CopyImage, bitmap != null, shortcut: "Ctrl+C", glyph: "\uE8C8");
        AddCommand(menu, Text("CopyPath"), () => OnCopyPath(this, e), file, glyph: "\uE71B");
        AddCommand(menu, Text("Print"), () => OnPrint(this, e), bitmap != null, shortcut: "Ctrl+P", glyph: "\uE749");
        AddCommand(menu, Text("Play"), ToggleSlides, paths.Length > 1, shortcut: "F5", glyph: "\uE768");
        menu.Items.Add(new Separator { Style = (Style)Resources["FlyoutDivider"] });
        var themes = new MenuItem { Header = Text("Appearance"), Tag = "\uE790", Style = (Style)Resources["FlyoutItem"] };
        menu.Items.Add(themes);
        void SetTheme(bool? choice)
        {
            themeOverridden = choice.HasValue;
            dark = choice ?? SystemPrefersDarkTheme();
            ApplyTheme();
        }
        AddCommand(themes, Text("System"), () => SetTheme(null), selected: !themeOverridden);
        AddCommand(themes, Text("Light"), () => SetTheme(false), selected: themeOverridden && !dark);
        AddCommand(themes, Text("Dark"), () => SetTheme(true), selected: themeOverridden && dark);
        AddCommand(themes, Text("AutoColor"), () => { autoColor = !autoColor; UpdateBackdrop(); }, selected: autoColor);
        var languages = new MenuItem { Header = Text("ChooseLanguage"), Tag = "\uE774", Style = (Style)Resources["FlyoutItem"] };
        menu.Items.Add(languages);
        AddLanguages(languages);
        AddCommand(menu, Text("About"), () => ViewerDialog.Notice(this, Text("About"),
            $"RelaxPhoto {typeof(MainWindow).Assembly.GetName().Version?.ToString(3)}\n{RuntimeInformation.FrameworkDescription}",
            about: true), glyph: "\uE946");
        menu.IsOpen = true;
    }

    private void OnZoomMenu(object sender, RoutedEventArgs e)
    {
        var menu = CreateMenu(ZoomMenuButton, PlacementMode.Top);
        AddCommand(menu, Text("Fit"), () => ResetView(true), selected: fit);
        AddCommand(menu, Text("Actual"), () => ResetView(false));
        menu.Items.Add(new Separator { Style = (Style)Resources["FlyoutDivider"] });
        foreach (int percent in new[] { 25, 50, 75, 100, 125, 150, 200, 400, 800 })
            AddCommand(menu, $"{percent}%", () => ZoomToCenter(percent / 100d),
                selected: !fit && Math.Abs(zoom * 100 - percent) < 0.001);
        AddCommand(menu, Text("Custom"), CustomZoom);
        menu.IsOpen = true;
    }

    private void CustomZoom()
    {
        if (ViewerDialog.AskZoom(this, zoom, displayCulture) is double value)
            ZoomToCenter(value);
    }

    private BitmapSource? VisiblePhoto() => bitmap is null || quarterTurns == 0 ? bitmap :
        new TransformedBitmap(bitmap, new RotateTransform(quarterTurns * 90));

    private void CopyImage()
    {
        try
        {
            if (VisiblePhoto() is { } image) Clipboard.SetImage(image);
        }
        catch (Exception error) when (IsImageError(error) || error is ExternalException) { ActionFailed(); }
    }

    private void OnPrint(object sender, RoutedEventArgs e)
    {
        if (bitmap is null) return;
        StopSlides();
        try
        {
            var image = VisiblePhoto()!;
            var name = Path.GetFileName(paths[index]);
            var dialog = new PrintDialog();
            if (dialog.ShowDialog() != true) return;
            double width = dialog.PrintableAreaWidth, height = dialog.PrintableAreaHeight;
            double scale = Math.Min(width / image.PixelWidth, height / image.PixelHeight);
            double w = image.PixelWidth * scale, h = image.PixelHeight * scale;
            var page = new DrawingVisual();
            using (var drawing = page.RenderOpen())
                drawing.DrawImage(image, new Rect((width - w) / 2, (height - h) / 2, w, h));
            dialog.PrintVisual(page, name);
        }
        catch (Exception error) when (IsImageError(error) || error is System.Printing.PrintSystemException
            or System.ComponentModel.Win32Exception)
        { ActionFailed(); }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct OpenAsInfo { public string File; public nint Class; public uint Flags; }

    [DllImport("shell32.dll", ExactSpelling = true)]
    private static extern int SHOpenWithDialog(nint owner, ref OpenAsInfo info);

    private void OnOpenWith(object sender, RoutedEventArgs e)
    {
        if (paths.Length == 0) return;
        var info = new OpenAsInfo { File = paths[index], Flags = 4 }; // OAIF_EXEC, no registration request
        int result = SHOpenWithDialog(new WindowInteropHelper(this).Handle, ref info);
        if (result < 0 && result != unchecked((int)0x800704C7)) ActionFailed();
    }

    private void ActionFailed() => ViewerDialog.Notice(this, Title, Text("ActionFailed"));
}
