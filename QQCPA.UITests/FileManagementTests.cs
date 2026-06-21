using System;
using System.Linq;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>
/// 文件管理二级页用例：TC-FILE-01/02/04/05/07/09。
/// 破坏性用例（新建落库 TC-FILE-06、重名 TC-FILE-08）依赖 FTP，单列于 FileMgmtFtpTests。
/// </summary>
[Collection("QQCPA App")]
public class FileManagementTests : IDisposable
{
    private readonly AppFixture _fx;
    private readonly ITestOutputHelper _out;
    private FlaUI.Core.AutomationElements.Window? _win;

    public FileManagementTests(AppFixture fx, ITestOutputHelper output)
    {
        _fx = fx;
        _out = output;
    }

    private FlaUI.Core.AutomationElements.Window OpenWin()
    {
        Assert.True(_fx.LoginSucceeded, $"前置登录失败：{_fx.LaunchError}");
        _win = TestNavigator.OpenFileManagementWindow(_fx, _out);
        Assert.NotNull(_win);
        return _win!;
    }

    [Fact(DisplayName = "TC-FILE-01 目录树加载根节点服务体系")]
    public void TC_FILE_01_TreeLoads()
    {
        var win = OpenWin();
        var tree = UiHelpers.FindById(win, "FileTreeView");
        Assert.NotNull(tree);

        // 根节点"服务体系"
        var root = UiHelpers.Poll(() =>
            tree!.FindFirstDescendant(cf => cf.ByName("服务体系")), TimeSpan.FromSeconds(15));
        Assert.NotNull(root);
        UiHelpers.Capture(win, "TC-FILE-01_tree");
    }

    [Fact(DisplayName = "TC-FILE-02 列表列头正确(文件名/类型/大小/上传时间/上传人)")]
    public void TC_FILE_02_GridHeaders()
    {
        var win = OpenWin();
        var grid = UiHelpers.FindById(win, "FileGridControl");
        Assert.NotNull(grid);

        // 列头由 GridColumn Header 决定，断言关键列头存在
        string[] expected = { "文件名", "类型", "大小", "上传时间", "上传人" };
        foreach (var h in expected)
        {
            var header = UiHelpers.Poll(() =>
                win.FindFirstDescendant(cf => cf.ByName(h)), TimeSpan.FromSeconds(8));
            Assert.True(header != null, $"缺少列头: {h}");
        }
        UiHelpers.Capture(win, "TC-FILE-02_headers");
    }

    [Fact(DisplayName = "TC-FILE-04 工具栏六按钮按权限全部可见")]
    public void TC_FILE_04_ToolbarButtonsVisible()
    {
        var win = OpenWin();
        string[] buttons = { "上传", "下载", "删除", "新建文件夹", "修改", "刷新" };
        foreach (var b in buttons)
        {
            var btn = UiHelpers.Poll(() =>
                win.FindFirstDescendant(cf => cf.ByName(b)), TimeSpan.FromSeconds(8));
            Assert.True(btn != null, $"缺少工具栏按钮: {b}（liujw 应有全部权限）");
        }
        UiHelpers.Capture(win, "TC-FILE-04_toolbar");
    }

    [Fact(DisplayName = "TC-FILE-09 刷新按钮可用")]
    public void TC_FILE_09_Refresh()
    {
        var win = OpenWin();
        var refresh = UiHelpers.Poll(() =>
            win.FindFirstDescendant(cf => cf.ByName("刷新")), TimeSpan.FromSeconds(10));
        Assert.NotNull(refresh);
        refresh!.AsButton().Invoke();
        UiHelpers.Sleep(800);
        // 刷新后树仍在
        Assert.NotNull(UiHelpers.FindById(win, "FileTreeView"));
    }

    public void Dispose()
    {
        try { _win?.Close(); } catch { }
    }
}
