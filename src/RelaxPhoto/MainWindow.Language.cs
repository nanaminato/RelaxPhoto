using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace RelaxPhoto;

public partial class MainWindow
{
    private static readonly (string Tag, string Name)[] Languages =
    [
        ("zh-Hans", "简体中文"), ("zh-Hant", "繁體中文"), ("en", "English"), ("ja", "日本語"), ("ko", "한국어")
    ];

    internal static string SystemLanguage(CultureInfo culture)
    {
        for (var current = culture; current.Name.Length != 0; current = current.Parent)
            if (Languages.Any(language => language.Tag == current.Name))
                return current.Name;
        return culture.TwoLetterISOLanguageName == "zh" ? "zh-Hans" : "en";
    }

    private string? ReadPreference()
    {
        try
        {
            if (File.Exists(preferenceFile))
            {
                var tag = File.ReadAllText(preferenceFile).Trim();
                if (Languages.Any(language => language.Tag == tag)) return tag;
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Trace.WriteLine(error.Message);
        }
        return null;
    }

    private void SelectLanguage(string? tag)
    {
        ApplyLanguage(tag);
        try
        {
            if (tag is null)
            {
                if (File.Exists(preferenceFile)) File.Delete(preferenceFile);
                return;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(preferenceFile)!);
            File.WriteAllText(preferenceFile, tag);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Trace.WriteLine(error.Message);
            ActionFailed();
        }
    }

    private void AddLanguages(ItemsControl parent)
    {
        AddCommand(parent, Text("System"), () => SelectLanguage(null), selected: preferredLanguage is null);
        parent.Items.Add(new Separator { Style = (Style)Resources["FlyoutDivider"] });
        foreach (var (tag, name) in Languages)
            AddCommand(parent, name, () => SelectLanguage(tag), selected: preferredLanguage == tag);
    }

    private void OnLanguage(object sender, RoutedEventArgs e)
    {
        var menu = CreateMenu(LanguageButton, PlacementMode.Bottom);
        AddLanguages(menu);
        menu.IsOpen = true;
    }
}
