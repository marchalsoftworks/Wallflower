using System.Windows;

namespace IIgsWallpaperStudio;

public partial class App : System.Windows.Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        StudioTheme.Initialize();
        base.OnStartup(e);
    }
}
