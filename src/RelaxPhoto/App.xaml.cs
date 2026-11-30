using System.Windows;

namespace RelaxPhoto;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var window = new MainWindow();
        if (e.Args.Length > 0)
            window.ContentRendered += (_, _) => window.OpenFile(e.Args[0]);
        window.Show();
    }
}