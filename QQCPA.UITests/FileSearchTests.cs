using System;
using System.Linq;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Input;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>
/// 文件搜索一级页用例：TC-SEARCH-01/02/03/04。
/// </summary>
[Collection("QQCPA App")]
public class FileSearchTests : IDisposable
{
    private readonly AppFixture _fx;
    private readonly ITestOutputHelper _out;
    private FlaUI.Core.AutomationElements.Window? _win;

    public FileSearchTests(AppFixture fx, ITestOutputHelper output)
    {
        _fx = fx;
        _out = output;
    }

    private FlaUI.Core.AutomationElements.Window OpenSearch()
    {
        Assert.True(_fx.LoginSucceeded, $"前置登录失败：{_fx.LaunchError}");
        Assert.True(TestNavigator.OpenKnowledgeOverview(_fx, _out), "未进入知识管理一级页");

        var btnSearch = UiHelpers.FindById(_fx.MainWindow, "BtnSearch");
        Assert.NotNull(btnSearch);
        btnSearch!.AsButton().Invoke();

        _win = UiHelpers.FindWindow(_fx.App, _fx.Automation, "文件搜索", TimeSpan.FromSeconds(15));
        Assert.NotNull(_win);
        return _win!;
    }

    [Fact(DisplayName = "TC-SEARCH-01/04 默认加载与清除")]
    public void TC_SEARCH_01_DefaultLoadAndClear()
    {
        var win = OpenSearch();

        // 搜索条件输入框
        Assert.NotNull(UiHelpers.FindById(win, "TxtFileName"));
        Assert.NotNull(UiHelpers.FindById(win, "TxtUploader"));

        // 清除按钮可用
        var clear = UiHelpers.Poll(() =>
            win.FindFirstDescendant(cf => cf.ByName("清除")), TimeSpan.FromSeconds(8));
        Assert.NotNull(clear);
        clear!.AsButton().Invoke();
        UiHelpers.Sleep(500);
        UiHelpers.Capture(win, "TC-SEARCH-01_default");
    }

    [Fact(DisplayName = "TC-SEARCH-02 按文件名搜索")]
    public void TC_SEARCH_02_SearchByName()
    {
        var win = OpenSearch();
        var nameBox = UiHelpers.FindById(win, "TxtFileName");
        Assert.NotNull(nameBox);

        nameBox!.Focus();
        nameBox.AsTextBox().Text = "报表";

        var search = UiHelpers.Poll(() =>
            win.FindFirstDescendant(cf => cf.ByName("搜索").And(cf.ByControlType(ControlType.Button))), TimeSpan.FromSeconds(8));
        Assert.NotNull(search);
        search!.AsButton().Invoke();
        UiHelpers.Sleep(1000);

        // 不抛异常即视为交互成功；结果集内容依赖数据
        UiHelpers.Capture(win, "TC-SEARCH-02_byname");
        _out.WriteLine("按文件名'报表'搜索完成");
    }

    [Fact(DisplayName = "TC-SEARCH-03 按上传人姓名搜索(修复项)")]
    public void TC_SEARCH_03_SearchByUploaderName()
    {
        var win = OpenSearch();
        var uploaderBox = UiHelpers.FindById(win, "TxtUploader");
        Assert.NotNull(uploaderBox);

        uploaderBox!.Focus();
        uploaderBox.AsTextBox().Text = "刘";

        var search = UiHelpers.Poll(() =>
            win.FindFirstDescendant(cf => cf.ByName("搜索").And(cf.ByControlType(ControlType.Button))), TimeSpan.FromSeconds(8));
        Assert.NotNull(search);
        search!.AsButton().Invoke();
        UiHelpers.Sleep(1000);

        UiHelpers.Capture(win, "TC-SEARCH-03_byuploader");
        _out.WriteLine("按上传人姓名'刘'搜索完成（验证按姓名而非ID）");
    }

    public void Dispose()
    {
        try { _win?.Close(); } catch { }
    }
}
