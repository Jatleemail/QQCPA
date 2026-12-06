using DevExpress.Xpf.Core;
using QQCPA.Config;
using QQCPA.Helpers;
using System;
using System.Diagnostics;
using System.Windows;

namespace QQCPA;

public partial class App : Application
{
    /// <summary>
    /// 自定义入口（Velopack 官方 WPF 接线）：必须先跑 VelopackApp.Build().Run()，
    /// 它处理安装/更新钩子并在更新应用期间接管退出；之后才启动 WPF 应用。
    /// csproj 已把 App.xaml 改为 Page 并设 StartupObject=QQCPA.App，因此这里就是 Main。
    /// </summary>
    [STAThread]
    private static void Main(string[] args)
    {
        Velopack.VelopackApp.Build().Run();
        App app = new();
        app.InitializeComponent();
        app.Run();
    }

    static App()
    {
        CompatibilitySettings.UseLightweightThemes = true;

        // 全局给按钮挂 DevExpress 内置 SVG 图标（按按钮文案匹配），详见 ButtonIconHelper。
        // 必须在任何窗口创建之前注册，注册后窗口/页面的按钮无需再逐个写 Glyph。
        ButtonIconHelper.Register();
    }

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ApplicationThemeHelper.ApplicationThemeName = Theme.Office2019ColorfulName;

        // 初始化配置（匹配老系统 DataConfigModel / AppConfigModel）
        InitializeConfigs();

        // 启动时强制更新检查（设计 2026-12-06 §5.3）：
        // CheckSkipped（开发直跑）/ NoUpdate / CheckFailed（断网，fail-open）都进登录；
        // UpdateRequired 时弹强制更新窗，用户无法跳过。
        var outcome = await Services.UpdateChecker.CheckAsync();
        if (outcome.Kind == Services.UpdateCheckKind.UpdateRequired)
        {
            var manager = new Velopack.UpdateManager(Services.UpdateChecker.ResolveFeedUrl(
                System.Configuration.ConfigurationManager.AppSettings["Update:FeedUrl"]));
            new ForcedUpdateWindow(manager, outcome.Target).ShowDialog();
            Shutdown();
            return;
        }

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
