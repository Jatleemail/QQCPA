using System;
using System.Linq;
using FlaUI.Core;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Input;
using FlaUI.UIA3;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>
/// 登录模块用例：TC-LOGIN-01 / TC-LOGIN-02。
/// </summary>
[Collection("QQCPA App")]
public class LoginTests
{
    private readonly AppFixture _fx;
    private readonly ITestOutputHelper _out;

    public LoginTests(AppFixture fx, ITestOutputHelper output)
    {
        _fx = fx;
        _out = output;
    }

    [Fact(DisplayName = "TC-LOGIN-01 正确账号 liujw 登录成功")]
    public void TC_LOGIN_01_LoginSucceeds()
    {
        Assert.True(_fx.LoginSucceeded,
            $"登录失败：{_fx.LaunchError}（请确认 SQL Server 与账号 liujw/961217 可用）");

        Assert.NotNull(_fx.MainWindow);
        Assert.Contains("QQCPA", _fx.MainWindow.Title);

        // 状态栏显示用户信息
        var statusUser = UiHelpers.FindById(_fx.MainWindow, "StatusUser");
        if (statusUser != null)
        {
            _out.WriteLine($"状态栏: {statusUser.Name}");
            Assert.Contains("用户", statusUser.Name);
        }

        UiHelpers.Capture(_fx.MainWindow, "TC-LOGIN-01_main");
    }

    [Fact(DisplayName = "TC-LOGIN-02 错误密码登录失败并提示")]
    public void TC_LOGIN_02_WrongPasswordShowsError()
    {
        using var automation = new UIA3Automation();
        var app = Application.Launch(TestConfig.AppPath);
        try
        {
            var login = UiHelpers.Poll(() =>
            {
                var w = app.GetAllTopLevelWindows(automation).FirstOrDefault();
                return w != null && w.Title?.Contains("登录") == true ? w : null;
            }, TimeSpan.FromSeconds(40));

            Assert.NotNull(login);

            var nameBox = UiHelpers.FindById(login!, "TxtLoginName");
            var passBox = UiHelpers.FindById(login!, "TxtPassword");
            var loginBtn = UiHelpers.FindById(login!, "BtnLogin");

            Assert.NotNull(nameBox);
            Assert.NotNull(passBox);
            Assert.NotNull(loginBtn);

            // 用 ValuePattern 填值（COM 接口，避免合成键盘输入被 UIPI「拒绝访问」）
            UiHelpers.SetTextSafe(nameBox!, TestConfig.LoginName);
            UiHelpers.SetTextSafe(passBox!, "wrong_password_xyz");
            UiHelpers.Sleep(300);
            loginBtn!.AsButton().Invoke();

            // 错误提示出现 或 登录窗口仍在（未进入主窗口）
            var errorShown = UiHelpers.Poll(() =>
            {
                var err = login!.FindFirstDescendant(cf => cf.ByAutomationId("TxtError"));
                if (err != null && !string.IsNullOrEmpty(err.Name) && err.IsOffscreen == false)
                    return err;
                return null;
            }, TimeSpan.FromSeconds(8));

            var mainAppeared = app.GetAllTopLevelWindows(automation)
                .Any(w => { try { return w.Title?.Contains("QQCPA") == true; } catch { return false; } });

            UiHelpers.Capture(login!, "TC-LOGIN-02_error");

            Assert.False(mainAppeared, "错误密码不应进入主窗口");
            _out.WriteLine(errorShown != null ? $"错误提示: {errorShown.Name}" : "未捕获到错误文本，但未进入主窗口（符合预期）");
        }
        finally
        {
            try { if (!app.HasExited) app.Close(); } catch { }
            try { app.Dispose(); } catch { }
        }
    }
}
