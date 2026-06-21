using System;
using System.Diagnostics;
using System.Linq;
using FlaUI.Core;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Input;
using FlaUI.Core.WindowsAPI;
using FlaUI.UIA3;
using Xunit;

namespace QQCPA.UITests;

/// <summary>
/// 应用级 fixture：整个测试集合只启动一次 QQCPA.exe 并用 liujw 登录，
/// 之后所有用例共享主窗口，避免重复登录。
/// </summary>
public sealed class AppFixture : IDisposable
{
    public Application App { get; private set; } = null!;
    public UIA3Automation Automation { get; private set; } = null!;
    public Window MainWindow { get; private set; } = null!;

    /// <summary>登录是否成功；若失败（如数据库不可用），用例可据此 Skip。</summary>
    public bool LoginSucceeded { get; private set; }
    public string? LaunchError { get; private set; }

    public AppFixture()
    {
        try
        {
            // 启动前清理可能残留的 QQCPA 进程（上一轮模态对话框未关导致进程泄漏，
            // 残留僵死窗口会让本轮 UIA 操作"拒绝访问"）。
            KillStrayProcesses();

            Automation = new UIA3Automation();
            App = Application.Launch(TestConfig.AppPath);

            // 等待登录窗口
            var loginWindow = UiHelpers.Poll(() =>
            {
                var w = App.GetAllTopLevelWindows(Automation).FirstOrDefault();
                return w != null && w.Title?.Contains("登录") == true ? w : null;
            }, TimeSpan.FromSeconds(40));

            if (loginWindow == null)
            {
                LaunchError = "未找到登录窗口";
                return;
            }

            DoLogin(loginWindow);

            // 等待主窗口出现
            MainWindow = UiHelpers.Poll(() =>
            {
                var w = App.GetAllTopLevelWindows(Automation)
                    .FirstOrDefault(x =>
                    {
                        try { return x.Title?.Contains("QQCPA") == true; }
                        catch { return false; }
                    });
                return w;
            }, TimeSpan.FromSeconds(40))!;

            LoginSucceeded = MainWindow != null;
            if (!LoginSucceeded)
                LaunchError = "登录后未出现主窗口（可能账号/数据库问题）";
        }
        catch (Exception ex)
        {
            LaunchError = ex.Message;
        }
    }

    private void DoLogin(Window loginWindow)
    {
        var nameBox = UiHelpers.FindById(loginWindow, "TxtLoginName")
                      ?? UiHelpers.FindByType(loginWindow, ControlType.Edit);
        var passBox = UiHelpers.FindById(loginWindow, "TxtPassword");
        var loginBtn = UiHelpers.FindById(loginWindow, "BtnLogin")
                       ?? UiHelpers.FindByName(loginWindow, "登  录");

        // 用户名：优先 ValuePattern（COM 接口，不受 UIPI 输入隔离限制）
        if (nameBox != null)
            UiHelpers.SetTextSafe(nameBox, TestConfig.LoginName);

        // 密码：PasswordBox 通常不暴露 ValuePattern，回退键盘输入。
        // 键盘输入是合成输入，在前台存在更高完整性级别窗口时可能"拒绝访问"，
        // 故先把登录窗口强制置前，降低 UIPI 拦截概率。
        if (passBox != null)
        {
            try { loginWindow.SetForeground(); } catch { }
            UiHelpers.Sleep(200);
            if (!UiHelpers.SetTextSafe(passBox, TestConfig.Password))
            {
                try
                {
                    passBox.Focus();
                    Keyboard.Type(TestConfig.Password);
                }
                catch (Exception ex)
                {
                    LaunchError = $"密码输入失败（UIPI 输入隔离？）：{ex.Message}";
                }
            }
        }

        UiHelpers.Sleep(300);
        loginBtn?.AsButton().Invoke();
    }

    public void Dispose()
    {
        try { Automation?.Dispose(); } catch { }
        try
        {
            if (App != null && !App.HasExited)
                App.Close();
        }
        catch { }
        try { App?.Dispose(); } catch { }
        // 兜底：强杀任何残留 QQCPA 进程，避免影响下一轮测试
        KillStrayProcesses();
    }

    /// <summary>强制结束所有残留的 QQCPA 进程（被测程序进程名为 QQCPA）。</summary>
    private static void KillStrayProcesses()
    {
        try
        {
            foreach (var p in Process.GetProcessesByName("QQCPA"))
            {
                try { p.Kill(true); p.WaitForExit(2000); } catch { }
            }
        }
        catch { }
    }
}

[CollectionDefinition("QQCPA App")]
public sealed class AppCollection : ICollectionFixture<AppFixture> { }
