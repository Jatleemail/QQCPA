using DevExpress.Xpf.Core;
using QQCPA.Config;
using QQCPA.Helpers;
using System.Diagnostics;
using System.Windows;

namespace QQCPA;

public partial class App : Application
{
    static App()
    {
        CompatibilitySettings.UseLightweightThemes = true;

        // 全局给按钮挂 DevExpress 内置 SVG 图标（按按钮文案匹配），详见 ButtonIconHelper。
        // 必须在任何窗口创建之前注册，注册后窗口/页面的按钮无需再逐个写 Glyph。
        ButtonIconHelper.Register();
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
