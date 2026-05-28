using DevExpress.Xpf.Core;
using System.Windows;

namespace QQCPA;

public partial class App : Application
{
    static App()
    {
        CompatibilitySettings.UseLightweightThemes = true;
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ApplicationThemeHelper.ApplicationThemeName = Theme.Office2019ColorfulName;

        LoginWindow login = new LoginWindow();
        login.Show();
    }
}
