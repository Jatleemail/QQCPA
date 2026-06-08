using DevExpress.Xpf.Core;
using QQCPA.Config;
using System.Diagnostics;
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

        // 初始化配置（匹配老系统 DataConfigModel / AppConfigModel）
        InitializeConfigs();

        LoginWindow login = new LoginWindow();
        login.Show();
    }

    /// <summary>
    /// 加载 DataConfig.xml 和 AppConfig.xml（匹配老系统 App.xaml.cs 的初始化流程）
    /// </summary>
    private static void InitializeConfigs()
    {
        // 触发单例初始化，加载 XML 配置
        var dataConfig = DataConfigModel.Instance;
        var appConfig = AppConfigModel.Instance;

        Debug.WriteLine($"[App] DataConfig: {dataConfig.ModuleIDByPage.Count} page modules, " +
                        $"{dataConfig.ProjectStatus.Count} project statuses, " +
                        $"{dataConfig.RoleDictionary.Count} roles");
        Debug.WriteLine($"[App] AppConfig: Customer={appConfig.CustomerName}, " +
                        $"BBS={appConfig.BbsForumURL}");
    }
}
