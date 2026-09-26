using QQCPA.Config;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Views.ProjectManagement;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>需求：项目信息列表第一列勾选框 —— 老系统 ProjectCheckBox 的现代化复刻。
///
/// 行为规格（设计 2026-09-24，与老系统语义对照）：
/// 1. 仅「未开始」行可勾（老系统 StatusIsEnable 门禁，ProjectDataConverter.cs:151）；
/// 2. 表头三态全选（老系统注释掉的全选的正式补全）：部分勾=不定，只勾可勾行；
/// 3. 有勾选行 → 批量删除走老系统同款存储过程 spDeleteProjectByProjectID，
///    确认框明确列出全部将删项目（修正老系统「确认框只报焦点行、勾选行被静默连带删」的误删隐患）；
/// 4. 无勾选 → 回退焦点行删除，沿用老系统工具栏门禁（未开始/进行中可删，其余拒绝）。
///
/// 直测模式同 ProjectListPageOpenWindowTests：STA + 真窗口（虚拟化网格未 Show 无实体格）；
/// 本机无合成输入 → 勾选框翻转用自动化 Peer Toggle，表头点击用 RaiseEvent(ClickEvent)。
/// 自清理：唯一前缀建测试项目，构造器/Dispose 双清残留。</summary>
[Collection("QQCPA Backend")]
public sealed class ProjectListPageCheckboxTests : IDisposable
{
    private const string Prefix = "UITEST_勾选删除_";

    // 取自真实项目的有效字典/外键值（同 ProjectCrudTests）
    private const byte InstitutionId = 1;
    private const int ServiceTypeId = 5;
    private const short ReferenceId = 1;
    private const string Annual = "2022";

    private static readonly TimeSpan StaTimeout = TimeSpan.FromSeconds(90);
    private readonly ITestOutputHelper _out;
    private readonly SysUser _user;
    private readonly Func<string, bool> _origConfirm;
    private readonly Action<string> _origNotice;

    public ProjectListPageCheckboxTests(ITestOutputHelper output)
    {
        _out = output;
        _user = BackendSession.LoginAsTestUser();
        Session.CurrentModuleId = BackendSession.ProjectModuleId;
        // 静态缝先留底，Dispose 还原（同 LauncherScope 模式，不还原会污染同集合后续用例）
        _origConfirm = ProjectListPage.ConfirmDelete;
        _origNotice = ProjectListPage.ShowDeleteNotice;
        CleanupLeftovers();
        _out.WriteLine($"登录用户 {_user.Name} UserID={_user.UserId}, NotStart={StatusOf("NotStart")}, " +
                       $"Process={StatusOf("Process")}, Complete={StatusOf("Complete")}");
    }

    public void Dispose()
    {
        ProjectListPage.ConfirmDelete = _origConfirm;
        ProjectListPage.ShowDeleteNotice = _origNotice;
        CleanupLeftovers();
    }

    [Fact(DisplayName = "TC-PLIST-CB-01 仅「未开始」行 CanSelect=true，其余状态不可勾")]
    public void RowGate_OnlyNotStartSelectable()
    {
        var a = CreateProject(_user, StatusOf("NotStart"), "未开始");
        var b = CreateProject(_user, StatusOf("Process"), "进行中");

        var observed = RunOnSta(async () =>
        {
            var rows = await WaitForRowsAsync(new ProjectListPage());
            return (a: rows.FirstOrDefault(r => r.Name == a.Name),
                    b: rows.FirstOrDefault(r => r.Name == b.Name));
        });

        Assert.NotNull(observed.a);
        Assert.True(observed.a!.CanSelect, $"未开始行应可勾：{a.Name}");
        Assert.NotNull(observed.b);
        Assert.False(observed.b!.CanSelect, $"进行中行不可勾（老系统 StatusIsEnable 门禁）：{b.Name}");
        _out.WriteLine($"CanSelect 门禁：未开始行={observed.a.CanSelect}，进行中行={observed.b.CanSelect} ✓");
    }

    [Fact(DisplayName = "TC-PLIST-CB-02 行勾选框：未开始行可用可翻转，进行中行禁用")]
    public void RowCheckbox_RenderGateAndToggle()
    {
        var a = CreateProject(_user, StatusOf("NotStart"), "未开始");
        var b = CreateProject(_user, StatusOf("Process"), "进行中");

        var observed = RunOnSta(async () =>
        {
            var page = new ProjectListPage();
            var rows = await WaitForRowsAsync(page);
            var window = new Window { Width = 1600, Height = 900, ShowActivated = false, Content = page };
            window.Show();
            try
            {
                await Task.Delay(1200);   // 首屏渲染（新项目按 CreateTime 倒序排最前，必在首屏）

                var cbA = RowCheckbox(page, a.Name);
                var cbB = RowCheckbox(page, b.Name);

                // 翻转走自动化 Peer（本机无合成输入），路径仍是真实的 IsChecked 翻转 → TwoWay 绑定回行模型
                Toggle(cbA);
                await Task.Delay(200);
                var afterOn = (rowA: rows.First(r => r.Name == a.Name).IsSelected, visual: cbA.IsChecked);

                Toggle(cbA);
                await Task.Delay(200);
                var afterOff = rows.First(r => r.Name == a.Name).IsSelected;

                return (cbAEnabled: cbA.IsEnabled, cbBEnabled: cbB.IsEnabled, afterOn, afterOff);
            }
            finally { window.Close(); }
        });

        Assert.True(observed.cbAEnabled, "未开始行的勾选框应可用");
        Assert.False(observed.cbBEnabled, "进行中行的勾选框应禁用（CanSelect 绑定）");
        Assert.True(observed.afterOn.rowA && observed.afterOn.visual == true,
            "翻转后行模型与视觉勾选框都应为勾");
        Assert.False(observed.afterOff, "再翻转应回清");
        _out.WriteLine($"勾选框：未开始行 Enabled={observed.cbAEnabled}，进行中行 Enabled={observed.cbBEnabled}，" +
                       $"翻转链路行模型↔视觉 ✓");
    }

    [Fact(DisplayName = "TC-PLIST-CB-03 表头全选三态：部分勾=不定，全选只勾可勾行")]
    public void SelectAllHeader_ThreeStateAndOnlySelectable()
    {
        var a = CreateProject(_user, StatusOf("NotStart"), "未开始一");
        var c = CreateProject(_user, StatusOf("NotStart"), "未开始二");
        var b = CreateProject(_user, StatusOf("Process"), "进行中");

        var observed = RunOnSta(async () =>
        {
            var page = new ProjectListPage();
            var rows = await WaitForRowsAsync(page);
            var window = new Window { Width = 1600, Height = 900, ShowActivated = false, Content = page };
            window.Show();
            try
            {
                await Task.Delay(1200);
                var header = FindHeaderCheckbox(page)
                    ?? throw new InvalidOperationException("没找到表头全选框（HeaderTemplate 未渲染）");
                var rowA = rows.First(r => r.Name == a.Name);
                var rowC = rows.First(r => r.Name == c.Name);
                var rowB = rows.First(r => r.Name == b.Name);

                var initial = header.IsChecked;

                // 部分勾：两个可勾行勾一个（单可勾行时部分勾即全勾，构不出不定态，故需要第二行）
                rowA.IsSelected = true;   // INPC → 视觉勾选框 Checked → 表头刷新为「不定」
                await Task.Delay(200);
                var afterPartial = header.IsChecked;

                RaiseClick(header);       // 全选
                await Task.Delay(200);
                var afterAll = (a: rowA.IsSelected, c: rowC.IsSelected, b: rowB.IsSelected,
                                header: header.IsChecked);

                RaiseClick(header);       // 再点 → 全清
                await Task.Delay(200);
                var afterClear = (a: rowA.IsSelected, header: header.IsChecked);

                return (initial, afterPartial, afterAll, afterClear);
            }
            finally { window.Close(); }
        });

        Assert.False(observed.initial == true, "初始无勾选，表头不应为勾");
        Assert.Null(observed.afterPartial);       // 2 可勾行勾 1 → 三态「不定」
        Assert.True(observed.afterAll.a, "全选后未开始行一应为勾");
        Assert.True(observed.afterAll.c, "全选后未开始行二应为勾");
        Assert.False(observed.afterAll.b, "全选不得勾选不可勾（进行中）行");
        Assert.True(observed.afterAll.header == true, "全勾后表头应为勾");
        Assert.False(observed.afterClear.a, "再点应全清");
        Assert.False(observed.afterClear.header == true, "全清后表头不应为勾");
        _out.WriteLine("表头三态：空 → 勾 1/2 可勾行(不定) → 全选(只勾可勾行) → 全清 ✓");
    }

    [Fact(DisplayName = "TC-PLIST-CB-04 勾选行批量删除：确认列全部名单，SP 实删，列表重载")]
    public void DeleteButton_ConsumesCheckedRows_ThroughStoredProcedure()
    {
        var d = CreateProject(_user, StatusOf("NotStart"), "批量一");
        var e = CreateProject(_user, StatusOf("NotStart"), "批量二");
        var confirms = new List<string>();
        ProjectListPage.ConfirmDelete = msg => { confirms.Add(msg); return true; };

        var observed = RunOnSta(async () =>
        {
            var page = new ProjectListPage();
            var rows = await WaitForRowsAsync(page);
            rows.First(r => r.Name == d.Name).IsSelected = true;
            rows.First(r => r.Name == e.Name).IsSelected = true;

            page.DeleteSelectedOrFocused();

            // LoadData 是 async void：轮询到重载落地（两个名字都从列表消失）
            for (var i = 0; i < 300 && GridRows(page).Any(r => r.Name == d.Name || r.Name == e.Name); i++)
                await Task.Delay(50);
            var gone = !GridRows(page).Any(r => r.Name == d.Name || r.Name == e.Name);
            return gone;
        });

        Assert.Single(confirms);
        Assert.Contains("2", confirms[0]);
        Assert.Contains(d.Name, confirms[0]);
        Assert.Contains(e.Name, confirms[0]);
        Assert.True(observed, "删除后列表重载应不再含被删项目");
        using (var db = new SageLightDbContext())
        {
            Assert.Null(db.ProjBaseInfos.Find(d.Id));
            Assert.Null(db.ProjBaseInfos.Find(e.Id));
        }
        _out.WriteLine($"批量删除：确认消息「{confirms[0]}」；SP 实删 {d.Id},{e.Id}；列表已重载 ✓");
    }

    [Fact(DisplayName = "TC-PLIST-CB-05 无勾选回退焦点行：进行中可删，完成状态拒绝")]
    public void DeleteButton_FallbackFocusedRow_StatusGate()
    {
        var f = CreateProject(_user, StatusOf("Process"), "焦点删");
        var g = CreateProject(_user, StatusOf("Complete"), "拒绝删");
        var confirms = new List<string>();
        var notices = new List<string>();
        ProjectListPage.ConfirmDelete = msg => { confirms.Add(msg); return true; };
        ProjectListPage.ShowDeleteNotice = notices.Add;

        var observed = RunOnSta(async () =>
        {
            var page = new ProjectListPage();
            var grid = page.ProjectGridForTest;
            var rows = await WaitForRowsAsync(page);

            // 第一腿：进行中行（老系统工具栏门禁 NotStart/Process 允许删）
            FocusRow(grid, rows, f.Name);
            page.DeleteSelectedOrFocused();
            for (var i = 0; i < 300 && GridRows(page).Any(r => r.Name == f.Name); i++)
                await Task.Delay(50);
            var fGone = !GridRows(page).Any(r => r.Name == f.Name);

            // 第二腿：完成状态行 → 拒绝（不确认、不删）
            var freshRows = GridRows(page).ToList();
            FocusRow(grid, freshRows, g.Name);
            page.DeleteSelectedOrFocused();
            await Task.Delay(300);
            var gStillHere = GridRows(page).Any(r => r.Name == g.Name);

            return (fGone, gStillHere, confirmCount: confirms.Count, noticeCount: notices.Count);
        });

        Assert.True(observed.fGone, "进行中行应被删除（老系统工具栏门禁允许）");
        Assert.Single(confirms);
        Assert.Contains(f.Name, confirms[0]);
        Assert.True(observed.gStillHere, "完成状态行应仍在列表中");
        Assert.Equal(1, observed.confirmCount);
        Assert.Equal(1, observed.noticeCount);
        Assert.Contains(g.Name, notices[0]);
        Assert.Contains("不允许删除", notices[0]);
        using (var db = new SageLightDbContext())
        {
            Assert.Null(db.ProjBaseInfos.Find(f.Id));
            Assert.NotNull(db.ProjBaseInfos.Find(g.Id));
        }
        _out.WriteLine($"回退焦点行：进行中={f.Name} 已删；完成={g.Name} 被拒（「{notices[0]}」）✓");
    }

    #region 测试脚手架

    /// <summary>状态字典取值（DataConfig.xml FlowStatus）。缺键 = 测试前置不成立，直接炸。</summary>
    private static short StatusOf(string key) =>
        (short)(DataConfigModel.Instance.ProjectStatus.GetValueOrDefault(key)?.DatabaseValue
            ?? throw new InvalidOperationException($"DataConfig.xml 缺少 FlowStatus/{key}，测试前置不成立"));

    /// <summary>建一个测试项目（同 ProjectCrudTests 新增分支的字段），返回自增 ID 与名称。</summary>
    private static (int Id, string Name) CreateProject(SysUser user, short status, string suffix)
    {
        var name = $"{Prefix}{suffix}-{Guid.NewGuid().ToString("N").Substring(0, 8)}";
        using var db = new SageLightDbContext();
        var p = new ProjBaseInfo
        {
            Name = name,
            InstitutionId = InstitutionId,
            ServiceTypeId = ServiceTypeId,
            ReferenceId = ReferenceId,
            Annual = Annual,
            Description = "勾选删除直测",
            TransationGuid = Guid.NewGuid().ToString().ToUpper(),
            CreateTime = DateTime.Now,
            BeginTime = DateTime.Now,
            Status = status,
            CreateUserId = user.UserId
        };
        db.ProjBaseInfos.Add(p);
        db.SaveChanges();
        return (p.ProjectId, name);
    }

    /// <summary>清残留（本前缀的测试项目没有子表数据，EF 直删即可）。</summary>
    private static void CleanupLeftovers()
    {
        using var db = new SageLightDbContext();
        var leftovers = db.ProjBaseInfos.Where(p => p.Name!.StartsWith(Prefix)).ToList();
        if (leftovers.Count == 0) return;
        db.ProjBaseInfos.RemoveRange(leftovers);
        db.SaveChanges();
    }

    private static List<ProjectListRow> GridRows(ProjectListPage page) =>
        (page.ProjectGridForTest.ItemsSource as IEnumerable<ProjectListRow> ?? Enumerable.Empty<ProjectListRow>()).ToList();

    /// <summary>等 LoadData 落地（async void）：ItemsSource 出行且含测试前缀行。</summary>
    private static async Task<List<ProjectListRow>> WaitForRowsAsync(ProjectListPage page)
    {
        for (var i = 0; i < 300; i++)
        {
            var rows = GridRows(page);
            if (rows.Count > 0 && rows.Any(r => r.Name!.StartsWith(Prefix)))
                return rows;
            await Task.Delay(50);
        }
        throw new InvalidOperationException("LoadData 未在 15 秒内落地，取不到行");
    }

    private static void FocusRow(DevExpress.Xpf.Grid.GridControl grid, List<ProjectListRow> rows, string name)
    {
        var index = rows.FindIndex(r => r.Name == name);
        if (index < 0) throw new InvalidOperationException($"行不在列表中，无法聚焦：{name}");
        grid.View.FocusedRowHandle = grid.GetRowHandleByListIndex(index);
    }

    /// <summary>按行名定位该行第一列的勾选框：名称格 → CellsControl → 第 0 格 → 模板 CheckBox。</summary>
    private static System.Windows.Controls.CheckBox RowCheckbox(ProjectListPage page, string rowName)
    {
        var nameCell = FindCellTextBlock(page.ProjectGridForTest, rowName)
            ?? throw new InvalidOperationException($"没找到已渲染行「{rowName}」的名称格");
        var firstCell = RowCells(nameCell).FirstOrDefault()
            ?? throw new InvalidOperationException("行内没有第一列格子（勾选列）");
        return Descendants(firstCell).OfType<System.Windows.Controls.CheckBox>().FirstOrDefault()
            ?? throw new InvalidOperationException("第一列格子里没有勾选框（XAML 未挂 DisplayTemplate）");
    }

    private static System.Windows.Controls.CheckBox? FindHeaderCheckbox(ProjectListPage page) =>
        Descendants(page).OfType<System.Windows.Controls.CheckBox>()
            .FirstOrDefault(c => c.Name == "SelectAllCheckBox");

    /// <summary>翻转勾选框：自动化 Peer 的 Toggle 走的是控件真实翻转路径（本机无合成输入）。</summary>
    private static void Toggle(System.Windows.Controls.CheckBox cb)
    {
        System.Windows.Automation.Peers.AutomationPeer peer =
            System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(cb)
            ?? new System.Windows.Automation.Peers.CheckBoxAutomationPeer(cb);
        ((System.Windows.Automation.Provider.IToggleProvider)peer).Toggle();
    }

    /// <summary>抬一次 Click 路由事件（表头全选框的处理器挂在 XAML 上，RaiseEvent 即真实派发）。</summary>
    private static void RaiseClick(System.Windows.Controls.CheckBox cb) =>
        cb.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, cb));

    /// <summary>在渲染树里按文本找名称格里的 TextBlock（行名全局唯一，文本即可定位）。</summary>
    private static TextBlock? FindCellTextBlock(DevExpress.Xpf.Grid.GridControl root, string text) =>
        Descendants(root).OfType<TextBlock>().FirstOrDefault(tb => tb.Text == text);

    /// <summary>该行各列的格子（按列序）。实测结构：CellsControl → OrdinaryStackVisibleIndexPanel → 每列一个。</summary>
    private static List<DependencyObject> RowCells(DependencyObject cellContent)
    {
        var cellsControl = cellContent;
        while (cellsControl is not null && cellsControl.GetType().Name != "CellsControl")
            cellsControl = VisualTreeHelper.GetParent(cellsControl);
        if (cellsControl is null)
            throw new InvalidOperationException("没找到单元格宿主的 CellsControl，取不到该行的格子");

        var panel = VisualChildren(cellsControl).FirstOrDefault()
            ?? throw new InvalidOperationException("CellsControl 没有子元素");
        return VisualChildren(panel).ToList();
    }

    private static IEnumerable<DependencyObject> VisualChildren(DependencyObject node)
    {
        var count = VisualTreeHelper.GetChildrenCount(node);
        for (var i = 0; i < count; i++) yield return VisualTreeHelper.GetChild(node, i);
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        foreach (var child in VisualChildren(root))
        {
            yield return child;
            foreach (var grand in Descendants(child)) yield return grand;
        }
    }

    private T RunOnSta<T>(Func<Task<T>> action)
    {
        Exception? error = null;
        T result = default!;
        using var done = new ManualResetEventSlim(false);
        var thread = new Thread(() =>
        {
            try
            {
                var dispatcher = Dispatcher.CurrentDispatcher;
                SynchronizationContext.SetSynchronizationContext(
                    new DispatcherSynchronizationContext(dispatcher));
                var task = action();
                var frame = new DispatcherFrame();
                _ = task.ContinueWith(_ => frame.Continue = false, CancellationToken.None,
                    TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
                if (!task.IsCompleted) Dispatcher.PushFrame(frame);
                result = task.GetAwaiter().GetResult();
            }
            catch (Exception ex) { error = ex; }
            finally { done.Set(); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        if (!done.Wait(StaTimeout))
            throw new TimeoutException($"STA 线程未在 {StaTimeout.TotalSeconds:0} 秒内完成");
        if (error is not null) throw new InvalidOperationException("STA 动作抛出", error);
        return result;
    }

    #endregion
}
