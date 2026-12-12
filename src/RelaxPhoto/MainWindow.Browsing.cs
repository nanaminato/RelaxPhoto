using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace RelaxPhoto;

public partial class MainWindow
{
    private void OnDelete(object sender, RoutedEventArgs e) => DeleteCurrentPhoto();

    private void DeleteCurrentPhoto()
    {
        StopSlides();
        if (!DeleteButton.IsEnabled || paths.Length == 0)
            return;

        string path = paths[index];
        if (VisiblePhoto() is not { } photo || !ViewerDialog.ConfirmRecycle(this, Path.GetFileName(path), photo))
            return;

        try
        {
            if (!RecycleBin.MoveFile(path, new WindowInteropHelper(this).Handle))
            {
                ShowDeleteFailure();
                return;
            }
        }
        catch (Exception error) when (IsImageError(error))
        {
            ShowDeleteFailure();
            return;
        }

        int removedIndex = Array.FindIndex(paths, item => StringComparer.Ordinal.Equals(item, path));
        if (removedIndex < 0)
            return;
        paths = paths.Where((_, position) => position != removedIndex).ToArray();
        cache.Remove(path);
        thumbnailCache.Remove(path);
        if (paths.Length > 0)
        {
            index = Math.Min(removedIndex, paths.Length - 1);
            SelectPhoto();
            return;
        }

        StopSlides();
        fileSummary = "";
        tint = null;
        UpdateBackdrop();
        selection?.Cancel();
        stripRequest?.Cancel();
        RemoveHdrHost();
        index = 0;
        bitmap = null;
        Picture.Source = null;
        photoProperties = null;
        filmstripOpen = detailsOpen = false;
        Thumbnails.Children.Clear();
        UpdatePanelVisibility();
        PhotoTitle.Text = Title;
        Status.Text = "";
        ZoomLabel.Text = "—";
        SetMessage("Empty");
        Refresh();
    }

    private void ShowDeleteFailure() =>
        ViewerDialog.Notice(this, Text("DeleteTitle"), Text("DeleteFailed"));

    private void OnFilmstrip(object sender, RoutedEventArgs e)
    {
        filmstripOpen = !filmstripOpen;
        UpdatePanelVisibility();
        if (filmstripOpen) FadeIn(Filmstrip);
        LoadFilmstrip();
    }

    private void OnDetails(object sender, RoutedEventArgs e)
    {
        detailsOpen = !detailsOpen;
        DetailsFeedback.Text = "";
        DateEditor.Visibility = Visibility.Collapsed;
        UpdatePanelVisibility();
        RenderProperties();
        if (detailsOpen)
        {
            FadeIn(DetailsPanel);
            LoadProperties();
        }
    }

    private static void SetSelected(Button button, bool selected)
    {
        if (Equals(button.Tag, selected))
            return;
        button.Tag = selected;
        button.SetResourceReference(BackgroundProperty, selected ? "AccentPlate" : "TransparentPlate");
        button.SetResourceReference(ForegroundProperty, selected ? "Accent" : "Ink");
    }

    private void UpdatePanelVisibility()
    {
        SetSelected(StripButton, filmstripOpen);
        SetSelected(DetailsButton, detailsOpen);
        Filmstrip.Visibility = filmstripOpen && !fullscreen ? Visibility.Visible : Visibility.Collapsed;
        DetailsPanel.Visibility = detailsOpen && !fullscreen ? Visibility.Visible : Visibility.Collapsed;
        StripButton.SetResourceReference(ToolTipProperty, filmstripOpen ? "HideFilmstrip" : "ShowFilmstrip");
    }

    private async void LoadFilmstrip()
    {
        stripRequest?.Cancel();
        Thumbnails.Children.Clear();
        if (!filmstripOpen || paths.Length == 0)
            return;

        using var request = new CancellationTokenSource();
        stripRequest = request;
        var token = request.Token;
        var files = paths;
        int current = index;
        int count = Math.Min(7, files.Length);
        int start = Math.Clamp(current - count / 2, 0, files.Length - count);
        var images = new Image[count];
        for (int i = 0; i < count; i++)
            images[i] = AddThumbnailButton(start + i, files[start + i], start + i == current);
        selectedThumbnail = current - start;
        CenterStrip();
        try
        {
            foreach (int i in Enumerable.Range(start, count).OrderBy(i => Math.Abs(i - current)))
            {
                var thumb = images[i - start];
                var preview = await ReadThumbnail(files[i], token);
                if (token.IsCancellationRequested)
                    return;
                if (preview is not null)
                    thumb.Source = preview;
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
        }
        finally
        {
            if (ReferenceEquals(stripRequest, request))
                stripRequest = null;
        }
    }

    private Image AddThumbnailButton(int target, string path, bool selected)
    {
        var image = new Image { Width = 90, Height = 66, Stretch = Stretch.UniformToFill, Clip = new RectangleGeometry(new Rect(0, 0, 90, 66), 4, 4) };
        var button = new Button
        {
            Content = new Border { Width = 90, Height = 66, Child = image, ClipToBounds = true },
            Width = 96,
            Height = 72,
            Padding = new Thickness(2),
            Margin = new Thickness(2, 0, 2, 1),
            ToolTip = Path.GetFileName(path)
        };
        if (selected)
            button.SetResourceReference(BorderBrushProperty, "Accent");
        button.Click += (_, _) =>
        {
            if (target == index)
                return;
            index = target;
            SelectPhoto();
        };
        Thumbnails.Children.Add(button);
        return image;
    }

    private async Task<BitmapSource?> ReadThumbnail(string path, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (thumbnailCache.TryGetValue(path, out var cached))
            return cached;

        await decoder.WaitAsync(token);
        try
        {
            var preview = await Task.Run(() => Photo.DecodeThumbnail(path), token);
            token.ThrowIfCancellationRequested();
            if (thumbnailCache.Count >= 40)
                thumbnailCache.Remove(thumbnailCache.Keys.First());
            thumbnailCache[path] = preview;
            return preview;
        }
        catch (Exception error) when (IsImageError(error))
        {
            return null;
        }
        finally
        {
            decoder.Release();
        }
    }

    private async void LoadProperties()
    {
        if (paths.Length == 0 || selection is null || photoProperties is not null)
            return;
        string path = paths[index];
        var token = selection.Token;
        try
        {
            var result = await Task.Run(() => Photo.ReadProperties(path), token);
            if (!token.IsCancellationRequested)
            {
                photoProperties = result;
                RenderProperties();
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
        }
        catch (Exception error) when (IsImageError(error))
        {
            if (!token.IsCancellationRequested)
                DetailsFeedback.Text = Text("DetailsUnavailable");
        }
    }

    private void RenderProperties()
    {
        if (paths.Length == 0)
            return;
        string path = paths[index];
        DetailsName.Text = Path.GetFileName(path);
        DetailsLocation.Text = path;
        DetailsDate.Text = "—";
        DetailsSize.Text = "—";
        EditDateButton.IsEnabled = photoProperties is not null && Photo.CanEditCapturedTime(path);
        if (photoProperties is not { } info)
            return;

        DetailsDate.Text = string.Format(displayCulture, Text("ModifiedDate"), info.Modified);
        if (info.Taken is { } taken)
            DetailsDate.Text = string.Format(displayCulture, Text("TakenDate"), taken) + Environment.NewLine + DetailsDate.Text;
        UpdateFileSummary(path, info.Bytes);
        DetailsSize.Text = string.Format(displayCulture, Text("SizeValues"), info.Width, info.Height, info.Bytes,
            info.DpiX, info.DpiY, info.BitDepth);
    }

    private void OnCopyPath(object sender, RoutedEventArgs e)
    {
        if (paths.Length == 0)
            return;
        try
        {
            Clipboard.SetText(paths[index]);
            DetailsFeedback.Text = Text("PathCopied");
        }
        catch (ExternalException)
        {
            if (DetailsPanel.IsVisible) DetailsFeedback.Text = Text("ActionFailed");
            else ActionFailed();
        }
    }

    private void OnOpenLocation(object sender, RoutedEventArgs e)
    {
        if (paths.Length == 0)
            return;
        try
        {
            var start = new ProcessStartInfo("explorer.exe", $"/select,\"{paths[index]}\"");
            using var explorer = Process.Start(start);
        }
        catch (System.ComponentModel.Win32Exception)
        {
            if (DetailsPanel.IsVisible) DetailsFeedback.Text = Text("ActionFailed");
            else ActionFailed();
        }
    }

    private const string CaptureTimeFormat = "yyyy-MM-dd HH:mm:ss";

    private void OnEditDate(object sender, RoutedEventArgs e)
    {
        if (paths.Length == 0 || photoProperties is not { } info || !Photo.CanEditCapturedTime(paths[index]))
            return;
        TakenInput.Text = info.Taken?.ToString(CaptureTimeFormat, CultureInfo.InvariantCulture) ?? "";
        DateEditor.Visibility = Visibility.Visible;
        DetailsFeedback.Text = "";
        TakenInput.Focus();
        TakenInput.SelectAll();
    }

    private void OnDateKey(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key != System.Windows.Input.Key.Enter) return;
        e.Handled = true;
        OnSaveDate(sender, e);
    }

    private void OnCancelDate(object sender, RoutedEventArgs e)
    {
        DateEditor.Visibility = Visibility.Collapsed;
        DetailsFeedback.Text = "";
        EditDateButton.Focus();
    }

    private async void OnSaveDate(object sender, RoutedEventArgs e)
    {
        if (paths.Length == 0 || photoProperties is null || !SaveDateButton.IsEnabled)
            return;
        if (!DateTime.TryParseExact(TakenInput.Text, CaptureTimeFormat, CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeLocal, out var taken))
        {
            DetailsFeedback.Text = Text("InvalidDate");
            return;
        }
        var selected = selection;
        string path = paths[index];
        DateEditor.IsEnabled = SaveDateButton.IsEnabled = false;
        Refresh();
        try
        {
            var properties = await Task.Run(() => Photo.UpdateCapturedTime(path, taken));
            if (ReferenceEquals(selection, selected))
            {
                photoProperties = properties;
                DateEditor.Visibility = Visibility.Collapsed;
                RenderProperties();
                DetailsFeedback.Text = Text("DateSaved");
            }
        }
        catch (Exception error) when (IsImageError(error))
        {
            Trace.WriteLine($"RelaxPhoto capture time edit failed: {error.Message}");
            if (ReferenceEquals(selection, selected))
                DetailsFeedback.Text = Text("ActionFailed");
        }
        finally
        {
            DateEditor.IsEnabled = SaveDateButton.IsEnabled = true;
            if (IsLoaded)
                Refresh();
        }
    }
}
