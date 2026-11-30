using System.Windows;

namespace RelaxPhoto;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        bool hdr = e.Args.Contains("--hdr", StringComparer.Ordinal);
        var file = e.Args.FirstOrDefault(arg => arg != "--hdr");
        var window = new MainWindow(hdr);
        if (file is not null)
            window.ContentRendered += (_, _) => window.OpenFile(file);
        window.Show();
    }
}
