using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace RelaxPhoto;

internal partial class ViewerDialog : Window
{
    private ViewerDialog(MainWindow owner, string title, string description, string symbol)
    {
        InitializeComponent();
        Owner = owner;
        Language = owner.Language;
        Title = title;
        Icon = owner.Icon;
        foreach (var key in new[] { "Ink", "Muted", "Line", "Chrome", "MenuSurface", "Accent", "AccentPlate", "OnAccent" })
            Resources[key] = owner.Resources[key];
        Description.Text = description;
        Symbol.Text = symbol;
        Dismiss.Content = owner.Text("Cancel");
        Dismiss.IsDefault = true;
        Loaded += (_, _) =>
        {
            if (ValueInput.IsVisible)
            {
                ValueInput.Focus();
                ValueInput.SelectAll();
            }
            else Dismiss.Focus();
        };
    }

    internal static bool ConfirmRecycle(MainWindow owner, string name, BitmapSource photo)
    {
        var dialog = new ViewerDialog(owner, owner.Text("DeleteTitle"), owner.Text("DeleteConfirm"), "\uE74D");
        dialog.PhotoCard.Visibility = Visibility.Visible;
        dialog.Preview.Source = photo;
        dialog.FileLabel.Text = name;
        dialog.FileLabel.ToolTip = new System.Windows.Controls.TextBlock
        {
            Text = name, MaxWidth = 340, TextWrapping = TextWrapping.Wrap
        };
        dialog.Dimensions.Text = $"{photo.PixelWidth} × {photo.PixelHeight} px";
        dialog.Confirm.Content = owner.Text("Recycle");
        bool dark = ((SolidColorBrush)owner.Resources["Chrome"]).Color.R < 128;
        var red = new SolidColorBrush(dark ? Color.FromRgb(255, 159, 159) : Color.FromRgb(181, 33, 44));
        dialog.Symbol.Foreground = dialog.Confirm.Background = red;
        dialog.Badge.Background = new SolidColorBrush(Color.FromArgb(32, red.Color.R, red.Color.G, red.Color.B));
        return dialog.ShowDialog() == true;
    }

    internal static void Notice(MainWindow owner, string title, string message, bool about = false)
    {
        var dialog = new ViewerDialog(owner, title, message, "\uE7BA");
        if (about)
            dialog.Badge.Child = new System.Windows.Controls.Image { Source = owner.Icon };
        dialog.Confirm.Visibility = Visibility.Collapsed;
        dialog.Dismiss.Content = owner.Text("Close");
        dialog.ShowDialog();
    }

    internal static double? AskZoom(MainWindow owner, double current, CultureInfo culture)
    {
        var dialog = new ViewerDialog(owner, owner.Text("ZoomSliderLabel"), owner.Text("Percent"), "\uE71E");
        dialog.ValueInput.Visibility = Visibility.Visible;
        dialog.Confirm.Content = owner.Text("Apply");
        dialog.Confirm.IsDefault = true;
        dialog.Dismiss.IsDefault = false;
        double percent = 0;
        dialog.ValueInput.TextChanged += (_, _) =>
            dialog.Confirm.IsEnabled = double.TryParse(dialog.ValueInput.Text.Trim(), NumberStyles.AllowDecimalPoint,
                culture, out percent) && percent is >= 2 and <= 1600;
        dialog.ValueInput.Text = Math.Clamp(current * 100, 2, 1600).ToString("0.##", culture);
        return dialog.ShowDialog() == true ? percent / 100 : null;
    }

    private void Accept(object sender, RoutedEventArgs e) => DialogResult = true;

    private void DragHeading(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed) DragMove();
    }
}
