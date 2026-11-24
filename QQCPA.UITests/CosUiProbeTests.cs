using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using Xunit;
using Xunit.Abstractions;
using FlaUIWindow = FlaUI.Core.AutomationElements.Window;

namespace QQCPA.UITests;

/// <summary>
/// COS L2 UI E2E 的「先探针」：在已登录的 QQCPA 主窗口里逐面板导航，
/// 用 FlaUI 找上传/下载/删除/新建文件夹相关控件，把它们的
/// AutomationId、UIA Name、ControlType、ClassName、Invoke 支持、可见性
/// 打到 ITestOutputHelper（同时落一份到 artifacts 目录，便于整理矩阵）。
///
/// **本文件只导航，不点任何写操作按钮**：不清空业务字段、不上传、不下载、不删除、不新建。
/// 唯一会改变应用状态的探测动作有两类，均无业务写入：
/// ① 知识库搜索页把文件名框写一个哨兵串后点「清除」，用「清除是否生效」判定
///    DevExpress BarButtonItem 的 UIA Invoke 到底会不会触发 ItemClick；
/// ② 项目列表页尝试选中第一行 / 点「新增」，目的只是让右列（群聊 + 文件管理）展开；
///    探针会如实记录这条路径在本机是否可用（见「探针结果」矩阵）。
///
/// 为什么需要探针：本仓已多次证实 DevExpress <c>BarButtonItem</c> 的 ItemClick 无法被
/// UIA 触发（见 BackendSession / KnowledgeUploadTabUiTests / FileMgmtFtpTests 注释），
/// 而普通 WPF Button / DevExpress SimpleButton 可以。L2 用例必须按「控件可点性」决定走
/// 真实点击还是「导航渲染断言 + 进程内直调同一服务层」的降级路径
/// （先例 ChatFolderUploadE2ETests 的进程内 ChatUploadManager 模式）。
///
/// 探针结果矩阵见 docs/superpowers/plans/2026-11-24-cos-test-automation.md 末尾「探针结果」节。
/// 2026-11-24 更正：上文「无法被 UIA 触发」的旧前提已被本探针自身结论推翻（「清除」的
/// ItemClick 确被触发）；保留原文仅为记录探针缘起，勿据此判定控件不可点。
/// </summary>
[Collection("QQCPA App")]
[Trait("Category", "CosUiProbe")]
public class CosUiProbeTests
{
    private readonly AppFixture _fx;
    private readonly ITestOutputHelper _out;
    private readonly List<string> _lines = new();

    public CosUiProbeTests(AppFixture fx, ITestOutputHelper output)
    {
        _fx = fx;
        _out = output;
    }

    private void RequireLogin()
        => Assert.True(_fx.LoginSucceeded, $"前置登录失败（探针需要已登录的主窗口）：{_fx.LaunchError}");

    // ================= 探针 1：知识库「上传」Tab + BarButtonItem 可点性判定 =================

    [Fact(DisplayName = "PROBE-01 知识库上传 Tab（文件搜索窗口）控件可点性")]
    public void Probe_KnowledgeUploadTab()
    {
        RequireLogin();

        Assert.True(TestNavigator.OpenKnowledgeOverview(_fx, _out), "未能进入知识管理一级页");

        var btnSearch = UiHelpers.FindById(_fx.MainWindow, "BtnSearch", TimeSpan.FromSeconds(10));
        Assert.NotNull(btnSearch);
        btnSearch!.AsButton().Invoke();

        var win = UiHelpers.FindWindowAnywhere(_fx.App, _fx.Automation, "文件搜索", TimeSpan.FromSeconds(15));
        Assert.NotNull(win);
        try
        {
            // 「搜索」页签里「清除」是 BarButtonItem：先写哨兵串再点清除，清除生效与否
            // 直接回答「BarButtonItem 的 UIA Invoke 会不会触发 ItemClick」。
            ProbeBarItemInvokeByClear(win!, "知识库上传Tab");

            DumpTabs(win!, "知识库上传Tab");
            var selected = SelectTab(win!, "上传");
            _out.WriteLine($"切到「上传」页签：{(selected ? "成功" : "未找到页签（控件可能仍在树中但未激活）")}");
            UiHelpers.Sleep(500);

            ProbeById(win!, "知识库上传Tab", "目录树", "KnowledgeUploadTree");
            ProbeById(win!, "知识库上传Tab", "文件列表", "KnowledgeUploadGrid");

            // 工具栏按钮（Content 文本即 UIA Name）；BarButtonItem 会呈现为 Button/LightweightBarItemLinkControl。
            foreach (var label in new[] { "返回", "上传文件", "上传文件夹", "下载", "删除", "新建文件夹", "刷新" })
                ProbeByName(win!, "知识库上传Tab", label, label);

            // 断言导航可用（窗口与页签都在）
            Assert.NotEmpty(SafeFindAll(win!, cf => cf.ByAutomationId("KnowledgeUploadGrid")));
        }
        finally
        {
            Flush("Probe_KnowledgeUploadTab");
            CloseWindowSafely(win!);
        }
    }

    // ================= 探针 2：知识管理「文件管理」窗口 =================

    [Fact(DisplayName = "PROBE-02 知识管理 文件管理窗口控件可点性")]
    public void Probe_FileManagementWindow()
    {
        RequireLogin();

        var win = TestNavigator.OpenFileManagementWindow(_fx, _out);
        Assert.NotNull(win);
        try
        {
            ProbeById(win!, "文件管理窗口", "目录树", "FileTreeView");
            ProbeById(win!, "文件管理窗口", "文件列表", "FileGridControl");

            // 工具栏（FileManagementPage）：上传 / 下载 / 删除 / 新建文件夹 / 修改 / 刷新
            foreach (var label in new[] { "上传", "下载", "删除", "新建文件夹", "修改", "刷新" })
                ProbeByName(win!, "文件管理窗口", label, label);

            Assert.NotEmpty(SafeFindAll(win!, cf => cf.ByAutomationId("FileGridControl")));
        }
        finally
        {
            Flush("Probe_FileManagementWindow");
            CloseWindowSafely(win!);
        }
    }

    // ================= 探针 3：项目文件面板 =================

    [Fact(DisplayName = "PROBE-03 项目右列·文件管理面板控件可点性（UIA 路径 + 进程内兜底）")]
    public void Probe_ProjectFilePanel()
    {
        RequireLogin();

        var listWin = TestNavigator.OpenProjectListPage(_fx, _out);
        Assert.NotNull(listWin);
        FlaUIWindow? projectWin = null;
        try
        {
            WaitProjectListLoaded(listWin!, "项目文件面板", TimeSpan.FromSeconds(60));

            // (a) 已保存项目路径：需要先选中一行让右列展开。DevExpress 网格是否对 UIA 暴露行？
            DumpControlTypeHistogram(listWin!, "项目文件面板");
            var rowSelected = TrySelectFirstRow(listWin!, "项目文件面板");
            _out.WriteLine($"[项目文件面板] 选中项目行：{(rowSelected ? "成功" : "失败（网格对 UIA 未暴露可选中行）")}");

            // (b) 替代入口：点「新增」打开「新增项目」窗，新建态右列默认停在文件管理页签。
            var createBtn = UiHelpers.FindById(listWin!, "CreateButton", TimeSpan.FromSeconds(10));
            Assert.NotNull(createBtn);
            _out.WriteLine($"[项目文件面板] 「新增」按钮：type={Safe(() => createBtn!.ControlType.ToString())}, " +
                           $"class={Safe(() => createBtn!.ClassName)}, invoke={SafeBool(() => createBtn!.Patterns.Invoke.IsSupported)}, " +
                           $"enabled={SafeBool(() => createBtn!.IsEnabled)}");
            createBtn!.AsButton().Invoke();

            projectWin = WaitForProjectWindow(TimeSpan.FromSeconds(15), "项目文件面板");
            if (projectWin != null)
            {
                DumpTabs(projectWin, "项目文件面板");
                SelectTab(projectWin, "文件管理");
                UiHelpers.Sleep(800);

                // ProjectFilePanel 的工具栏是 DevExpress SimpleButton，x:Name 即 UIA AutomationId。
                ProbeById(projectWin, "项目文件面板", "上传文件", "UploadFileBtn");
                ProbeById(projectWin, "项目文件面板", "上传文件夹", "UploadFolderBtn");
                ProbeById(projectWin, "项目文件面板", "下载", "DownloadBtn");
                ProbeById(projectWin, "项目文件面板", "删除", "DeleteBtn");
                ProbeById(projectWin, "项目文件面板", "刷新", "RefreshBtn");
                ProbeById(projectWin, "项目文件面板", "返回上级", "UpBtn");
                ProbeById(projectWin, "项目文件面板", "文件列表", "FileGrid");

                // 新建态面板没有「新建文件夹」按钮（源码事实）：确认一下，供 L2 降级策略引用。
                ProbeByName(projectWin, "项目文件面板", "新建文件夹", "新建文件夹");
            }
            else
            {
                AddRow("项目文件面板", "UIA 路径", "-",
                    "项目列表网格 0 行；「新增」后 15s 未出现「新增项目」窗", "不可达", "-",
                    null, null, null, 0);
            }
        }
        finally
        {
            if (projectWin != null) CloseWindowSafely(projectWin);
            CloseWindowSafely(listWin!);
        }

        // (c) 进程内兜底：直接构造 ProjectFilePanel，报告 x:Name 控件的真实 WPF 类型。
        // 这不是 UIA 证据，但能证明工具条入口是普通按钮（UIA 可点性的前置条件），
        // 对应 L2 降级路径「进程内直调 ChatUploadManager / ChatFileService」。
        var controls = RunOnSta(() =>
        {
            TestConfigBootstrap.Ensure();
            var panel = new QQCPA.Controls.ProjectFilePanel();
            return new[]
            {
                Describe("上传文件", panel.FindName("UploadFileBtn")),
                Describe("上传文件夹", panel.FindName("UploadFolderBtn")),
                Describe("下载", panel.FindName("DownloadBtn")),
                Describe("删除", panel.FindName("DeleteBtn")),
                Describe("刷新", panel.FindName("RefreshBtn")),
                Describe("返回上级", panel.FindName("UpBtn")),
                Describe("文件列表", panel.FindName("FileGrid")),
            };
        });
        foreach (var c in controls)
            AddRow("项目文件面板(进程内)", c.Label, c.Name, "-", c.Type, c.ClassName, null, null, c.Enabled, 1);

        // 断言兜底路径本身可用：至少工具条按钮都被找到（否则降级策略也无从落地）。
        Assert.Contains(controls, c => c.Label == "上传文件" && c.Type != "(未找到)");
        Assert.Contains(controls, c => c.Label == "文件列表" && c.Type != "(未找到)");

        Flush("Probe_ProjectFilePanel");
    }

    // ================= 探针 4：群聊面板 =================

    [Fact(DisplayName = "PROBE-04 项目右列·群聊面板控件可点性（UIA 路径 + 进程内兜底）")]
    public void Probe_ChatPanel()
    {
        RequireLogin();

        // (a) 已保存项目路径：选中项目行 → 右列展开 → 群聊页签。
        var listWin = TestNavigator.OpenProjectListPage(_fx, _out);
        Assert.NotNull(listWin);
        try
        {
            WaitProjectListLoaded(listWin!, "群聊面板", TimeSpan.FromSeconds(60));
            DumpControlTypeHistogram(listWin!, "群聊面板");
            var selected = TrySelectFirstRow(listWin!, "群聊面板");
            _out.WriteLine($"[群聊面板] 选中项目行：{(selected ? "成功" : "失败（网格对 UIA 未暴露可选中行）")}");

            var revealed = selected && UiHelpers.Poll(() =>
                listWin!.FindFirstDescendant(cf => cf.ByName("群聊"))
                ?? listWin!.FindFirstDescendant(cf => cf.ByName("文件管理")),
                TimeSpan.FromSeconds(15)) != null;
            _out.WriteLine($"[群聊面板] 右列页签出现：{(revealed ? "是" : "否")}");

            if (revealed)
            {
                SelectTab(listWin!, "群聊");
                UiHelpers.Sleep(800);
                ProbeById(listWin!, "群聊面板(UIA)", "上传文件", "UploadFileBtn");
                ProbeById(listWin!, "群聊面板(UIA)", "上传文件夹", "UploadFolderBtn");
                ProbeById(listWin!, "群聊面板(UIA)", "发送", "SendBtn");
                ProbeById(listWin!, "群聊面板(UIA)", "消息输入框", "MsgInput");
            }
            else
            {
                AddRow("群聊面板", "UIA 路径", "-", "项目列表网格 0 行 / 行无 SelectionItem", "不可达", "-",
                    null, null, null, 0);
            }
        }
        finally
        {
            CloseWindowSafely(listWin!);
        }

        // (b) 进程内兜底：直接构造 ProjectChatPanel，报告 x:Name 控件的真实 WPF 类型。
        // 新建窗路径（SetChatAvailable(false)）会把群聊面板折叠，UIA 同样看不到内容，
        // 故这里不再打开「新增项目」窗，只验证控件本身的类型。
        var controls = RunOnSta(() =>
        {
            TestConfigBootstrap.Ensure();
            var panel = new QQCPA.Controls.ProjectChatPanel();
            return new[]
            {
                Describe("上传文件", panel.FindName("UploadFileBtn")),
                Describe("上传文件夹", panel.FindName("UploadFolderBtn")),
                Describe("发送", panel.FindName("SendBtn")),
                Describe("消息输入框", panel.FindName("MsgInput")),
            };
        });
        foreach (var c in controls)
            AddRow("群聊面板(进程内)", c.Label, c.Name, "-", c.Type, c.ClassName, null, null, c.Enabled, 1);

        Assert.Contains(controls, c => c.Label == "上传文件" && c.Type != "(未找到)");
        Assert.Contains(controls, c => c.Label == "发送" && c.Type != "(未找到)");

        Flush("Probe_ChatPanel");
    }

    // ================= 导航 / 探测辅助 =================

    /// <summary>
    /// 判定 DevExpress BarButtonItem 可点性：在搜索页文件名框写哨兵串 → Invoke「清除」→
    /// 看输入框是否被清空。清空 = ItemClick 真被触发；未清空 = UIA Invoke 只是报支持但不执行处理器。
    /// 这是纯 UI 字段操作，无业务写入。
    /// </summary>
    private void ProbeBarItemInvokeByClear(FlaUIWindow win, string tag)
    {
        const string sentinel = "COS-Probe-Sentinel";
        var box = UiHelpers.FindById(win, "TxtFileName", TimeSpan.FromSeconds(10));
        if (box == null)
        {
            AddRow(tag, "「清除」BarButtonItem 判定", "TxtFileName", "未找到输入框", "-", "-", null, null, null, 0);
            return;
        }

        // SetTextSafe 会吞异常并返回 false；必须先断言写入成功，否则「清除后为空」可能只是
        // 一开始就没写进去的假象，会把「ItemClick 未触发」误判成「触发」。
        var setOk = UiHelpers.SetTextSafe(box, sentinel);
        UiHelpers.Sleep(300);
        var before = ReadText(box);
        _out.WriteLine($"[{tag}] 清除判定·写入：SetTextSafe={setOk}, TxtFileName='{before}'");
        AddRow(tag, "清除判定·写入", "TxtFileName", $"SetTextSafe={setOk}, before='{before}'", "-", "-",
            null, null, null, 1);
        Assert.True(setOk, "SetTextSafe 写入哨兵串失败（ValuePattern/文本回退都不可用），无法判定 ItemClick");
        Assert.Equal(sentinel, before);

        var clear = SafeFindAll(win, cf => cf.ByName("清除"))
            .FirstOrDefault(el => Safe(() => el.ControlType.ToString()) == "Button");
        if (clear == null)
        {
            AddRow(tag, "「清除」BarButtonItem 判定", "(按名)", "清除", "(未找到)", "-", null, null, null, 0);
            return;
        }

        _out.WriteLine($"[{tag}] 「清除」元素：type={Safe(() => clear.ControlType.ToString())}, " +
                       $"class={Safe(() => clear.ClassName)}, invoke={SafeBool(() => clear.Patterns.Invoke.IsSupported)}");
        try { clear.AsButton().Invoke(); }
        catch (Exception ex) { _out.WriteLine($"[{tag}] 「清除」Invoke 抛异常：{ex.GetType().Name}: {ex.Message}"); }

        var cleared = false;
        var after = before;
        for (var i = 0; i < 50 && !cleared; i++)
        {
            after = ReadText(box);
            cleared = after.Length == 0;
            if (!cleared) Thread.Sleep(100);
        }
        _out.WriteLine($"[{tag}] 清除判定结果：ItemClick {(cleared ? "被触发（输入框已清空）" : "未触发（输入框仍为哨兵串）")}");
        AddRow(tag, "BarButtonItem Invoke 判定", "(按名)", "清除（判定用）",
            Safe(() => clear.ControlType.ToString()), Safe(() => clear.ClassName),
            SafeBool(() => clear.Patterns.Invoke.IsSupported), null, null, 1);
        AddRow(tag, "清除判定·清除后", "TxtFileName", $"before='{before}', after='{after}'", "-", "-",
            null, null, null, 1);
        AddRow(tag, "判定结果", "-", cleared ? "ItemClick 触发" : "ItemClick 未触发", "-", "-", null, null, null, 1);
    }

    /// <summary>读输入框当前值（ValuePattern 优先）。</summary>
    private static string ReadText(AutomationElement el)
    {
        try
        {
            return el.Patterns.Value.IsSupported
                ? el.Patterns.Value.Pattern.Value
                : el.AsTextBox().Text;
        }
        catch { return "<err>"; }
    }

    /// <summary>
    /// 等项目列表「数据加载完成」：以 BusyIndicator 不可见 + DataCountText 已写上「共 N 条」为准。
    /// 大列表是同步内存映射，加载期间 UI 线程不回消息，UIA Invoke 的点击会排队不执行。
    /// </summary>
    private bool WaitProjectListLoaded(FlaUIWindow win, string tag, TimeSpan timeout)
    {
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed < timeout)
        {
            var busy = SafeFindFirst(win, cf => cf.ByAutomationId("BusyIndicator"));
            var busyVisible = busy != null && SafeBool(() => busy.IsOffscreen) == false;
            var count = SafeFindFirst(win, cf => cf.ByAutomationId("DataCountText"));
            var countText = count == null ? "" : Safe(() => count.Name ?? "");
            if (!busyVisible && countText.Contains("共"))
            {
                _out.WriteLine($"[{tag}] 项目列表已加载：{countText}（{sw.Elapsed.TotalSeconds:0.0}s）");
                return true;
            }
            Thread.Sleep(500);
        }
        _out.WriteLine($"[{tag}] 等待项目列表加载超时（{timeout.TotalSeconds:0}s）");
        return false;
    }

    /// <summary>
    /// 轮询项目窗：同时记录所有顶层窗口标题（诊断 UIA 为什么找不到），并顺手关掉
    /// 装载失败时弹出的「错误/提示」消息框（否则模态框会把后续探针一起卡住）。
    /// </summary>
    private FlaUIWindow? WaitForProjectWindow(TimeSpan timeout, string tag)
    {
        var deadline = DateTime.UtcNow + timeout;
        var seenTitles = new HashSet<string>();
        while (DateTime.UtcNow < deadline)
        {
            try
            {
                var windows = _fx.App.GetAllTopLevelWindows(_fx.Automation).ToList();
                foreach (var w in windows)
                {
                    var title = Safe(() => w.Title ?? "");
                    if (seenTitles.Add(title))
                        _out.WriteLine($"[{tag}] 顶层窗口：'{title}'");
                }

                var match = windows.FirstOrDefault(w =>
                {
                    var t = Safe(() => w.Title ?? "");
                    return t.Contains("新增项目") || t.Contains("项目信息");
                });
                if (match != null) return match;

                var dialog = windows.FirstOrDefault(w =>
                {
                    var t = Safe(() => w.Title ?? "");
                    return t.Contains("错误") || t.Contains("提示") || t.Contains("异常") || t.Contains("失败");
                });
                if (dialog != null)
                {
                    var text = Safe(() => dialog.FindAllDescendants(cf => cf.ByControlType(ControlType.Text))
                        .FirstOrDefault()?.Name ?? "");
                    _out.WriteLine($"[{tag}] 出现消息框：'{Safe(() => dialog.Title)}' 正文：{text}");
                    try { UiHelpers.DismissDialog(_fx.App, _fx.Automation, "错误", TimeSpan.FromSeconds(1)); } catch { }
                    try { UiHelpers.DismissDialog(_fx.App, _fx.Automation, "提示", TimeSpan.FromSeconds(1)); } catch { }
                }
            }
            catch (Exception ex)
            {
                _out.WriteLine($"[{tag}] 枚举顶层窗口异常：{ex.GetType().Name}: {ex.Message}");
            }
            Thread.Sleep(1000);
        }
        return null;
    }

    /// <summary>
    /// 尝试选中项目列表第一行：只认 UIA SelectionItem / GridPattern 的「真选中」，
    /// 不把一次鼠标 Click 当成成功（本机网格行根本没有暴露，Click 会误命中编辑器的 ButtonInfo）。
    /// </summary>
    private bool TrySelectFirstRow(FlaUIWindow win, string panelTag)
    {
        var rows = SafeFindAll(win, cf => cf.ByControlType(ControlType.DataItem));
        _out.WriteLine($"[{panelTag}] UIA DataItem 数={rows.Count}");
        foreach (var row in rows.Take(3))
            _out.WriteLine($"[{panelTag}]   DataItem：name={Safe(() => row.Name)}, class={Safe(() => row.ClassName)}, SelectionItem={SafeBool(() => row.Patterns.SelectionItem.IsSupported)}");

        foreach (var row in rows)
        {
            try
            {
                if (row.Patterns.SelectionItem.IsSupported)
                {
                    row.Patterns.SelectionItem.Pattern.Select();
                    return true;
                }
            }
            catch (Exception ex)
            {
                _out.WriteLine($"[{panelTag}] 行 SelectionItem.Select 失败：{ex.Message}");
            }
        }

        var gridEl = SafeFindFirst(win, cf => cf.ByControlType(ControlType.DataGrid))
                     ?? SafeFindFirst(win, cf => cf.ByControlType(ControlType.Table));
        if (gridEl != null)
        {
            try
            {
                var grid = gridEl.AsGrid();
                _out.WriteLine($"[{panelTag}] UIA 网格行数={Safe(() => grid.RowCount.ToString())}");
                grid.Select(0);
                return true;
            }
            catch (Exception ex)
            {
                _out.WriteLine($"[{panelTag}] Grid.Select(0) 失败：{ex.GetType().Name}: {ex.Message}");
            }

            // 兜底：直接取首行元素走 SelectionItem（FlaUI 的 Grid.Select 内部可能取不到行）。
            try
            {
                var row0 = gridEl.AsGrid().GetRowByIndex(0);
                _out.WriteLine($"[{panelTag}] GetRowByIndex(0)：{(row0 == null ? "null" : $"class={Safe(() => row0.ClassName)}, offscreen={SafeBool(() => row0.IsOffscreen)}")}");
                if (row0 != null && SafeBool(() => row0.Patterns.SelectionItem.IsSupported) == true)
                {
                    row0.Patterns.SelectionItem.Pattern.Select();
                    return true;
                }
            }
            catch (Exception ex)
            {
                _out.WriteLine($"[{panelTag}] GetRowByIndex(0) 失败：{ex.GetType().Name}: {ex.Message}");
            }
        }
        return false;
    }

    private void CloseWindowSafely(FlaUIWindow win)
    {
        try { win.Close(); } catch { }
        UiHelpers.Sleep(300);
        // 关窗可能弹「提示」消息框（未保存报告的兜底）；尽力关闭，失败不阻断探针。
        try { UiHelpers.DismissDialog(_fx.App, _fx.Automation, "提示", TimeSpan.FromSeconds(2)); } catch { }
    }

    // ================= 探针输出 =================

    private void ProbeById(AutomationElement root, string panel, string control, string automationId)
    {
        var found = SafeFindAll(root, cf => cf.ByAutomationId(automationId));
        if (found.Count == 0)
        {
            AddRow(panel, control, automationId, "(未找到)", "-", "-", null, null, null, 0);
            return;
        }
        foreach (var el in found)
            AddRow(panel, control, automationId, Safe(() => el.Name ?? ""), Safe(() => el.ControlType.ToString()),
                Safe(() => el.ClassName ?? ""), SafeBool(() => el.Patterns.Invoke.IsSupported),
                SafeBool(() => el.IsOffscreen), SafeBool(() => el.IsEnabled), found.Count);
    }

    /// <summary>
    /// 按 UIA Name（即按钮 Content / 文本）查找。DevExpress BarButtonItem 的 UIA 呈现类型
    /// 正是本探针要回答的问题，所以不按控件类型过滤，而是把同名元素全部列出并记录类型。
    /// </summary>
    private void ProbeByName(AutomationElement root, string panel, string control, string name)
    {
        var found = SafeFindAll(root, cf => cf.ByName(name));
        if (found.Count == 0)
        {
            AddRow(panel, control, "(按名)", name, "(未找到)", "-", null, null, null, 0);
            return;
        }
        // 同名元素通常包括按钮本身与其内容 TextBlock；限制前 6 条，避免噪声淹没矩阵。
        foreach (var el in found.Take(6))
            AddRow(panel, control, "(按名)", name, Safe(() => el.ControlType.ToString()),
                Safe(() => el.ClassName ?? ""), SafeBool(() => el.Patterns.Invoke.IsSupported),
                SafeBool(() => el.IsOffscreen), SafeBool(() => el.IsEnabled), found.Count);
    }

    private void DumpTabs(AutomationElement root, string panelTag)
    {
        var tabs = SafeFindAll(root, cf => cf.ByControlType(ControlType.TabItem));
        _out.WriteLine($"[{panelTag}] UIA TabItem 数={tabs.Count}");
        foreach (var t in tabs)
            _out.WriteLine($"[{panelTag}]   页签：name={Safe(() => t.Name)}, class={Safe(() => t.ClassName)}, selected={SafeBool(() => t.AsTabItem().IsSelected)}");
        AddRow(panelTag, "页签集合", "(TabItem)", string.Join("、", tabs.Select(t => Safe(() => t.Name))),
            "TabItem×" + tabs.Count, "-", null, null, null, tabs.Count);
    }

    /// <summary>把窗口里出现的 UIA 控件类型按数量排序打出来，便于判断 DevExpress 控件是否成树。</summary>
    private void DumpControlTypeHistogram(AutomationElement root, string panelTag)
    {
        try
        {
            var all = root.FindAllDescendants();
            var histogram = all.GroupBy(el => Safe(() => el.ControlType.ToString()))
                .OrderByDescending(g => g.Count()).Take(15)
                .Select(g => $"{g.Key}×{g.Count()}");
            _out.WriteLine($"[{panelTag}] UIA 控件类型分布：{string.Join("，", histogram)}");
            AddRow(panelTag, "控件类型分布", "-", "-", string.Join("，", histogram), "-", null, null, null, all.Length);
        }
        catch (Exception ex)
        {
            _out.WriteLine($"[{panelTag}] 控件类型分布枚举失败：{ex.Message}");
        }
    }

    private static bool SelectTab(FlaUIWindow win, string header)
    {
        var tab = SafeFindAll(win, cf => cf.ByControlType(ControlType.TabItem))
            .FirstOrDefault(t => Safe(() => t.Name) == header);
        if (tab != null)
        {
            try { tab.AsTabItem().Select(); return true; } catch { }
        }

        // 兜底：按名字找任何支持 SelectionItem 的元素（DevExpress 可能不暴露为 TabItem）
        foreach (var el in SafeFindAll(win, cf => cf.ByName(header)))
        {
            try
            {
                if (el.Patterns.SelectionItem.IsSupported)
                {
                    el.Patterns.SelectionItem.Pattern.Select();
                    return true;
                }
            }
            catch { }
        }
        return false;
    }

    /// <summary>进程内兜底：读取控件的真实 WPF 类型（不作为 UIA 证据，只说明入口是不是普通按钮）。</summary>
    private static (string Label, string Name, string Type, string ClassName, bool? Enabled) Describe(
        string label, object? control)
    {
        if (control is not FrameworkElement fe)
            return (label, "-", "(未找到)", "-", null);
        return (label, fe.Name, fe.GetType().Name, fe.GetType().FullName ?? "-", fe.IsEnabled);
    }

    /// <summary>在 STA 线程上执行（WPF 控件构造需要；与 KnowledgeUploadTabUiTests 同构）。</summary>
    private static T RunOnSta<T>(Func<T> action)
    {
        Exception? error = null;
        T result = default!;
        using var done = new ManualResetEventSlim(false);
        var thread = new Thread(() =>
        {
            try { result = action(); }
            catch (Exception ex) { error = ex; }
            finally { done.Set(); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        if (!done.Wait(TimeSpan.FromSeconds(120)))
            throw new TimeoutException("STA 线程未在 120 秒内完成");
        if (error is not null)
            ExceptionDispatchInfo.Capture(error).Throw();
        return result;
    }

    private void AddRow(string panel, string control, string automationId, string name, string type,
        string className, bool? invoke, bool? offscreen, bool? enabled, int matchCount)
    {
        var line = $"| {panel} | {control} | {automationId} | {name} | {type} | {className} | " +
                   $"Invoke={Fmt(invoke)} | Offscreen={Fmt(offscreen)} | Enabled={Fmt(enabled)} | 命中={matchCount} |";
        _lines.Add(line);
        _out.WriteLine(line);
    }

    private static string Fmt(bool? value) => value switch
    {
        true => "是",
        false => "否",
        null => "-",
    };

    private static string Safe(Func<string> read)
    {
        try { return read() ?? ""; }
        catch { return "<err>"; }
    }

    private static bool? SafeBool(Func<bool> read)
    {
        try { return read(); }
        catch { return null; }
    }

    private static List<AutomationElement> SafeFindAll(AutomationElement root,
        Func<FlaUI.Core.Conditions.ConditionFactory, FlaUI.Core.Conditions.ConditionBase> condition)
    {
        try { return root.FindAllDescendants(condition).ToList(); }
        catch { return new List<AutomationElement>(); }
    }

    private static AutomationElement? SafeFindFirst(AutomationElement root,
        Func<FlaUI.Core.Conditions.ConditionFactory, FlaUI.Core.Conditions.ConditionBase> condition)
    {
        try { return root.FindFirstDescendant(condition); }
        catch { return null; }
    }

    /// <summary>把本次探针的行写入 artifacts 目录（测试运行产物，不入库），便于整理可点性矩阵。</summary>
    private void Flush(string testName)
    {
        try
        {
            Directory.CreateDirectory(TestConfig.ArtifactsDir);
            var path = Path.Combine(TestConfig.ArtifactsDir, $"CosUiProbe_{testName}.txt");
            File.WriteAllText(path, string.Join(Environment.NewLine, _lines));
            _out.WriteLine($"探针明细已写入：{path}");
        }
        catch (Exception ex)
        {
            _out.WriteLine($"探针明细写文件失败（不影响测试）：{ex.Message}");
        }
    }
}
