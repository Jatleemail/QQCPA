using QQCPA.Controls;
using QQCPA.Views.ProjectManagement;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>spec 2026-09-19B §6 / TC-PLIST-*：列表页右列的接线。
/// 列表页构造期就会 LoadData（真库查询），故沿用后端集合串行跑。</summary>
[Collection("QQCPA Backend")]
public class ProjectListPageRightColumnTests
{
    private static readonly TimeSpan StaTimeout = TimeSpan.FromSeconds(90);
    private readonly ITestOutputHelper _out;

    public ProjectListPageRightColumnTests(ITestOutputHelper output)
    {
        _out = output;
        TestConfigBootstrap.Ensure();
    }

    [Fact(DisplayName = "TC-PLIST-01 页面构造（离线）不抛；加载落地后右列仍折叠、未准备群聊，群聊模式为 EagerOnSelect")]
    public void Construct_Offline_SteadyStateStaysCollapsed()
    {
        BackendSession.LoginAsTestUser();
        // 必须用泵版 RunOnSta：同步版会在构造器返回时立刻返回，读到的只是**加载前**的瞬时状态
        // ——那样的断言对本用例要钉的东西（加载后右列不得自动打开）结构性失明，改前改后都绿。
        var observed = RunOnSta(async () =>
        {
            var page = new ProjectListPage();
            var grid = page.ProjectGridForTest;

            // 等 LoadData 落地。这一条门就够：赋值 ItemsSource 之后该续体**不再有 await**，
            // 会一口气跑到 finally 结束（dispatcher 回调之间不互相抢占），故我们**看见** ItemsSource
            // 非空时，finally 里的恢复已经跑完 —— 读到的就是稳态，不是瞬时态。
            for (var i = 0; i < 300 && grid.ItemsSource is null; i++)
                await Task.Delay(50);
            if (grid.ItemsSource is null)
                throw new InvalidOperationException("LoadData 未在 15 秒内落地，读不到稳态");

            // 再让出一拍（**不是**「等 bug 出现」，是一次有序性保证）：切换器的接力在 `Task.Yield()`
            // 之后才跑，而那一刻它的续体已经排在 dispatcher 队列里，故这一个 delay 的续体（50ms 后才入队）
            // 必然排在它后面 → activate 一定已跑过。没有这一拍，下面「群聊已准备」只能区分「还没轮到」，
            // 分不出「没有发生」——而本用例要断言的恰恰是后者。
            await Task.Delay(50);

            return (chatMode: page.RightColumnForTest.ChatLoadMode,
                    visibility: page.RightColumnForTest.Visibility,
                    current: page.RightColumnForTest.CurrentProjectId,
                    // 自动展开的真正伤害是 EagerOnSelect 下替首行项目 prepare/入群：
                    // 这一项只有「什么都没准备」才为 0。
                    chatPrepared: page.RightColumnForTest.ChatPanel.CurrentProjectIdForTest,
                    focusedHandle: grid.View.FocusedRowHandle,
                    hasRows: (grid.ItemsSource as IEnumerable<ProjectListRow>)?.Any() == true);
        });

        _out.WriteLine($"加载落地后的稳态：visibility={observed.visibility} current={observed.current} " +
                       $"群聊已准备={observed.chatPrepared} FocusedRowHandle={observed.focusedHandle} " +
                       $"有行={observed.hasRows}");

        Assert.Equal(ChatLoadMode.EagerOnSelect, observed.chatMode);
        // 加载落地后仍折叠：DXGrid 隐式聚焦首行不得驱动右列（spec §6.1）。
        // 会红的情形：去掉 LoadData 里的 `_suppressFocusEvents++`（实测：稳态变 Visible）。
        Assert.Equal(Visibility.Collapsed, observed.visibility);
        Assert.Equal(0, observed.current);
        // 会红的情形：同上（实测：稳态下群聊已准备 = 首行项目的 ProjectId）。
        Assert.Equal(0, observed.chatPrepared);
        // 复位被真的执行了：`RestoreRightColumnAfterReload` 的 else 支路把焦点行设成 -1，
        // 而不是留在 DXGrid 隐式聚焦的第 0 行（spec §6.1 的原意：把「谁都没选」变成确定状态）。
        // 用 `!= 0` 而**不是** `== -1`：-1 是 DevExpress 的内部哨兵取值，本仓没有别处依赖它，
        // 钉住「不是首行」这个语义即可。会红的情形：删掉 `ProjectGridView.FocusedRowHandle = -1;`
        //（实测：句柄变成 0，即行看着被选中而右列是折叠的）。
        Assert.NotEqual(0, observed.focusedHandle);
        // 前置（非本用例的主张）：库里确有行，否则上面三项是「没东西可选」换来的，说明不了问题。
        Assert.True(observed.hasRows, "库里没有项目行，本用例的折叠断言失去意义");
    }

    [Fact(DisplayName = "TC-PLIST-02 选中一行 → 右列指向该行的项目并展开")]
    public void FocusedRow_PointsRightColumnAtThatProject()
    {
        BackendSession.LoginAsTestUser();
        var observed = RunOnSta(async () =>
        {
            var page = new ProjectListPage();
            var grid = page.ProjectGridForTest;

            // 1) 等 LoadData 落地（门同 TC-PLIST-01：赋值 ItemsSource 后续体一口气跑到 finally 结束）。
            //    本重载在 PushFrame 里泵消息，故 DB 查询的续体有机会跑（同步版 RunOnSta 里它永不跑）。
            for (var i = 0; i < 300 && grid.ItemsSource is null; i++)
                await Task.Delay(50);
            if (grid.ItemsSource is not IEnumerable<ProjectListRow> source)
                throw new InvalidOperationException("LoadData 未在 15 秒内落地，无法驱动选中");
            var rows = source.ToList();

            // 2) 记录**起点**：句柄与项目都要与下面选中的目标不同，否则设焦点行不触发事件、
            //    断言会假通过（本用例初版正因起点与目标同为隐式聚焦的首行而假通过过一次）。
            var beforeHandle = grid.View.FocusedRowHandle;
            var before = page.RightColumnForTest.CurrentProjectId;
            var beforeVisibility = page.RightColumnForTest.Visibility;

            // 3) 选中一行——真实路径：设焦点行 → DevExpress 触发 FocusedRowChanged → 页面 handler。
            //    用列表索引→行句柄转换（与 RestoreRightColumnAfterReload 同一 API，不假设「句柄 == 索引」）。
            //    目标行必须「句柄与起点不同」（保证事件真的触发）且「项目与起点不同」（保证断言不是本来就对）。
            var targetIndex = -1;
            for (var i = 0; i < rows.Count; i++)
            {
                if (grid.GetRowHandleByListIndex(i) == beforeHandle) continue;
                if (rows[i].ProjectId == before) continue;
                targetIndex = i; break;
            }
            if (targetIndex < 0)
                throw new InvalidOperationException("找不到「句柄与当前不同、项目也不同的行」，无法驱动选中");
            var targetHandle = grid.GetRowHandleByListIndex(targetIndex);
            grid.View.FocusedRowHandle = targetHandle;
            var focused = grid.GetFocusedRow() as ProjectListRow;
            if (focused is null || focused.ProjectId != rows[targetIndex].ProjectId)
                throw new InvalidOperationException(
                    $"设焦点行未生效：handle={targetHandle}，GetFocusedRow={focused?.ProjectId.ToString() ?? "null"}");

            // 切换器是「让出一拍的接力」（spec §4.5）：焦点事件返回时激活还在飞行中，故轮询等它落地
            for (var i = 0; i < 300 && page.RightColumnForTest.CurrentProjectId != focused.ProjectId; i++)
                await Task.Delay(50);
            var afterSelect = (focusedId: focused.ProjectId,
                               current: page.RightColumnForTest.CurrentProjectId,
                               visibility: page.RightColumnForTest.Visibility);

            // 4) 清空焦点行 → handler 的「焦点行不是 ProjectListRow」支路：右列必须收起、切换器归零。
            //    起点句柄此刻是有效句柄，故这次一定触发事件（不是空操作）。
            //    （边界：spec §6.4 第 3 条「行已消失 → CloseAsync」的代码在 RestoreRightColumnAfterReload
            //     的 else 支路，**没有**用例覆盖——本步走的是 handler 的支路，不是那一段。见报告。）
            grid.View.FocusedRowHandle = -1;
            for (var i = 0; i < 300
                    && (page.RightColumnForTest.Visibility != Visibility.Collapsed
                        || page.RightColumnForTest.CurrentProjectId != 0); i++)
                await Task.Delay(50);
            var afterClear = (visibility: page.RightColumnForTest.Visibility,
                              current: page.RightColumnForTest.CurrentProjectId);

            return (before, beforeHandle, beforeVisibility, afterSelect, afterClear);
        });

        _out.WriteLine($"选中前：current={observed.before} handle={observed.beforeHandle} " +
                       $"visibility={observed.beforeVisibility}；" +
                       $"选中 {observed.afterSelect.focusedId} 后：current={observed.afterSelect.current} " +
                       $"visibility={observed.afterSelect.visibility}；" +
                       $"清空焦点行后：visibility={observed.afterClear.visibility} current={observed.afterClear.current}");

        // 右列**实际**切到了焦点行的项目。会红的情形：handler 没挂上（XAML 少 FocusedRowChanged，变异 B 实测红）、
        // handler 只写可见性不写切换器、切换器没被推——三者都让 current 停在选中的起点值。
        Assert.Equal(observed.afterSelect.focusedId, observed.afterSelect.current);
        // 整列真的展开。会红的情形：handler 漏写可见性，或可见性写成 Collapsed/隐藏。
        Assert.Equal(Visibility.Visible, observed.afterSelect.visibility);
        // 清空焦点行 → 右列收起。会红的情形：handler 的「不是 ProjectListRow」支路没写可见性，
        // 或漏了 CloseAsync（后者由下一项 current==0 钉住）。
        Assert.Equal(Visibility.Collapsed, observed.afterClear.visibility);
        Assert.Equal(0, observed.afterClear.current);
    }

    [Fact(DisplayName = "TC-PLIST-03 右列列宽归宿主：折叠时列宽 0（表格拿满），选中后 300")]
    public void RightColumn_ColumnWidth_FollowsVisibility()
    {
        BackendSession.LoginAsTestUser();
        // 本用例测的是**布局**（列宽），不是渲染：本机 RDP 不渲染，但 WPF 的
        // Measure/Arrange 在未 Show 的树上照常跑（实测可行），故列宽可判。
        // 仍**不可**验证的部分：分隔条的拖拽本身（需合成鼠标输入）—— 留给人工验收。
        var observed = RunOnSta(async () =>
        {
            // (1) 折叠态 = XAML 初值。列宽必须是 0：固定列不会因子元素 Collapsed 而消失，
            //     若把 300 写在列上而不随可见性归零，未选中行时表格也会被挖走 300px（实测 1300）。
            var collapsedPage = new ProjectListPage();
            var collapsedGrid = (Grid)collapsedPage.FindName("RootGrid")!;
            collapsedPage.Measure(new Size(1600, 900));
            collapsedPage.Arrange(new Rect(0, 0, 1600, 900));

            // (2) 展开态：走**真实路径**（等 LoadData 落地 → 设焦点行 → 等切换器落地），
            //     不是直接把 Visibility 设成 Visible —— 后者绕开 SetRightColumnVisible，
            //     列宽仍会是 0，测不到「列宽与可见性一起切」这条产品行为。
            var page = new ProjectListPage();
            var grid = page.ProjectGridForTest;
            for (var i = 0; i < 300 && grid.ItemsSource is null; i++)
                await Task.Delay(50);
            if (grid.ItemsSource is not IEnumerable<ProjectListRow> source)
                throw new InvalidOperationException("LoadData 未在 15 秒内落地，无法驱动选中");

            var rows = source.ToList();
            var beforeHandle = grid.View.FocusedRowHandle;
            var before = page.RightColumnForTest.CurrentProjectId;
            var targetIndex = -1;
            for (var i = 0; i < rows.Count; i++)
            {
                if (grid.GetRowHandleByListIndex(i) == beforeHandle) continue;
                if (rows[i].ProjectId == before) continue;
                targetIndex = i; break;
            }
            if (targetIndex < 0)
                throw new InvalidOperationException("找不到「句柄与当前不同、项目也不同的行」，无法驱动选中");

            grid.View.FocusedRowHandle = grid.GetRowHandleByListIndex(targetIndex);
            var focused = grid.GetFocusedRow() as ProjectListRow;
            for (var i = 0; i < 300
                    && page.RightColumnForTest.CurrentProjectId != focused!.ProjectId; i++)
                await Task.Delay(50);

            page.Measure(new Size(1600, 900));
            page.Arrange(new Rect(0, 0, 1600, 900));
            var shownGrid = (Grid)page.FindName("RootGrid")!;

            return (collapsedRight: collapsedGrid.ColumnDefinitions[4].ActualWidth,
                    collapsedTable: collapsedGrid.ColumnDefinitions[2].ActualWidth,
                    shownRight: shownGrid.ColumnDefinitions[4].ActualWidth,
                    shownTable: shownGrid.ColumnDefinitions[2].ActualWidth,
                    current: page.RightColumnForTest.CurrentProjectId,
                    visibility: page.RightColumnForTest.Visibility);
        });

        _out.WriteLine($"折叠：右列={observed.collapsedRight} 表格={observed.collapsedTable}；" +
                       $"展开：右列={observed.shownRight} 表格={observed.shownTable} " +
                       $"current={observed.current} vis={observed.visibility}");

        // 折叠：列宽 0，表格拿满（1600 = 我传入的测量宽度）。
        // 会红的情形：把 XAML 的列宽写成 300（实测：折叠时表格变 1300）。
        Assert.Equal(0, observed.collapsedRight);
        Assert.Equal(1600, observed.collapsedTable);
        // 展开：列宽 300（spec §4.1 的取值），表格让出 300 + 3px 分隔条。
        // 会红的情形：删掉 SetRightColumnVisible 里的列宽赋值（实测：列宽仍是 0、表格仍是 1600），
        // 或把宽度写回控件自己的 Width（无 Width 时 Auto 列取内容宽度 = 407，实测）。
        Assert.Equal(Visibility.Visible, observed.visibility);
        Assert.Equal(300, observed.shownRight);
        Assert.Equal(1297, observed.shownTable);
    }

    [Fact(DisplayName = "TC-PLIST-04 列表页右列默认停在「群聊」：点一行项目看到的就是群聊")]
    public void ListPage_DefaultsToChatTab()
    {
        BackendSession.LoginAsTestUser();
        var observed = RunOnSta(async () =>
        {
            var page = new ProjectListPage();
            var grid = page.ProjectGridForTest;

            // 接线点就在构造期（InitRightColumn 是宿主声明策略的地方），这一项是那行调用的直接证据。
            // 会红的情形：删掉 InitRightColumn 里的 SelectChatTab() —— 回落到控件构造器的默认（文件管理）。
            var chatTabAtConstruct = page.RightColumnForTest.IsChatTabSelected;

            // 稳态再断言一次：XAML 解析期 DXTabControl 会选中**声明在前**的群聊页签，若有人把「默认页签」
            // 重新交给解析期决定（删掉控件构造器里改回 FileTabItem 的那行），编辑窗会跟着变——那条由
            // TC-PRCOL-01 钉住；这里钉的是列表页在整段加载流程之后仍是群聊。
            for (var i = 0; i < 300 && grid.ItemsSource is null; i++)
                await Task.Delay(50);
            if (grid.ItemsSource is not IEnumerable<ProjectListRow> source)
                throw new InvalidOperationException("LoadData 未在 15 秒内落地，读不到稳态");
            var afterLoad = page.RightColumnForTest.IsChatTabSelected;

            // 走真实路径点一行：焦点行变化 → 右列展开（与 TC-PLIST-02 同一条路径）。用户看得见的那一刻，
            // 选中的必须是「群聊」——这才是需求原文「点击一行项目时默认打开群聊」的落点。
            var rows = source.ToList();
            var beforeHandle = grid.View.FocusedRowHandle;
            var before = page.RightColumnForTest.CurrentProjectId;
            var targetIndex = -1;
            for (var i = 0; i < rows.Count; i++)
            {
                if (grid.GetRowHandleByListIndex(i) == beforeHandle) continue;
                if (rows[i].ProjectId == before) continue;
                targetIndex = i; break;
            }
            if (targetIndex < 0)
                throw new InvalidOperationException("找不到「句柄与当前不同、项目也不同的行」，无法驱动选中");

            grid.View.FocusedRowHandle = grid.GetRowHandleByListIndex(targetIndex);
            var focused = grid.GetFocusedRow() as ProjectListRow;
            for (var i = 0; i < 300
                    && page.RightColumnForTest.CurrentProjectId != focused!.ProjectId; i++)
                await Task.Delay(50);

            return (chatTabAtConstruct,
                    afterLoad,
                    afterRowClick: page.RightColumnForTest.IsChatTabSelected,
                    current: page.RightColumnForTest.CurrentProjectId,
                    focusedId: focused!.ProjectId,
                    visibility: page.RightColumnForTest.Visibility);
        });

        _out.WriteLine($"构造期群聊页签={observed.chatTabAtConstruct}；加载后={observed.afterLoad}；" +
                       $"点行后={observed.afterRowClick}" +
                       $"（current={observed.current} vis={observed.visibility}）");

        Assert.True(observed.chatTabAtConstruct);   // 默认页签 = 群聊（列表页宿主策略）
        Assert.True(observed.afterLoad);            // 加载流程不得把它切走
        // 前置（非本用例的主张）：点行真的生效了，否则最后那条是「什么都没发生」换来的。
        Assert.Equal(observed.focusedId, observed.current);
        Assert.Equal(Visibility.Visible, observed.visibility);
        Assert.True(observed.afterRowClick);        // 点行看到的就是群聊
    }

    [Fact(DisplayName = "TC-PLIST-05 项目编号/项目名称两列 Width=Auto 按内容自适应，其余列列宽不动")]
    public void NumberAndNameColumns_AutoFitContent()
    {
        BackendSession.LoginAsTestUser();
        // 本用例两半，缺一不可：
        //   ① 结构（无需渲染）：这两列 Width 是 Auto，其余列仍是各自的固定宽度。
        //   ② 行为（**需要真渲染**）：滚到最长的那一行，列的实际宽度装得下该行完整文本。
        // ② 非得建窗不可：DXGrid 是虚拟化网格，未 Show 的树上没有实体行，Auto 列量不到内容——
        // 实测未渲染时两列都停在 120 兜底值，挂进真窗口后才变成 155/454（同一次实测）。
        // 因此这是全仓第一个建窗的用例；本机（RDP 会话）实测可渲染，三次运行数值一致。
        // Auto 列按**已渲染**的行量宽，而不是全量 20524 行——这是选定的机制（见下），
        // 故必须把最长的那一行滚进视野再量，直接读首屏宽度是量不到它的。
        var observed = RunOnSta(async () =>
        {
            var page = new ProjectListPage();
            var grid = page.ProjectGridForTest;
            for (var i = 0; i < 300 && grid.ItemsSource is null; i++)
                await Task.Delay(50);
            if (grid.ItemsSource is not IEnumerable<ProjectListRow> source)
                throw new InvalidOperationException("LoadData 未在 15 秒内落地，量不到列宽");

            var number = grid.Columns.First(c => c.FieldName == "ProjectNumber");
            var name = grid.Columns.First(c => c.FieldName == "Name");
            var structure = (numberAuto: number.Width.IsAuto,
                             nameAuto: name.Width.IsAuto,
                             others: string.Join("，", grid.Columns
                                 .Where(c => c != number && c != name)
                                 .Select(c => $"{c.Header}={c.ActualWidth:0.#}")));

            var rows = source.ToList();
            var longestNumber = rows.MaxBy(r => r.ProjectNumber.Length)!;
            var longestName = rows.MaxBy(r => r.Name.Length)!;

            var window = new Window
            {
                Width = 1600, Height = 900, ShowActivated = false, Content = page
            };
            window.Show();
            try
            {
                await Task.Delay(1000);          // 首屏渲染 + Auto 列的自适应
                grid.View.FocusedRowHandle = grid.GetRowHandleByListIndex(rows.IndexOf(longestNumber));
                await Task.Delay(600);
                page.UpdateLayout();
                var numberWidth = number.ActualWidth;

                grid.View.FocusedRowHandle = grid.GetRowHandleByListIndex(rows.IndexOf(longestName));
                await Task.Delay(600);
                page.UpdateLayout();
                var nameWidth = name.ActualWidth;

                return (structure, numberWidth, nameWidth,
                        numberText: longestNumber.ProjectNumber,
                        numberTextWidth: MeasureTextWidth(longestNumber.ProjectNumber, grid),
                        nameLen: longestName.Name.Length,
                        nameTextWidth: MeasureTextWidth(longestName.Name, grid));
            }
            finally { window.Close(); }
        });

        _out.WriteLine($"结构：编号 Width.IsAuto={observed.structure.numberAuto} " +
                       $"名称 Width.IsAuto={observed.structure.nameAuto}；其余列：{observed.structure.others}");
        _out.WriteLine($"滚到最长编号行（「{observed.numberText}」需 {observed.numberTextWidth:0.#}px）→ 列宽 " +
                       $"{observed.numberWidth:0.#}px；滚到最长名称行（{observed.nameLen} 字需 " +
                       $"{observed.nameTextWidth:0.#}px）→ 列宽 {observed.nameWidth:0.#}px");

        // 会红的情形：把两列写回固定宽 130/200（本用例初版实测：130 < 168.3、200 ≪ 534.9，两列都截断）。
        Assert.True(observed.structure.numberAuto);
        Assert.True(observed.structure.nameAuto);
        // 「其余列列宽不动」是本需求被批准的边界（只加宽这两列）。写成逐列等值比对而不是「大致不变」：
        // 会红的情形：打开 TableView.BestFitModeOnSourceChange —— 实测它会把全部列按内容重排
        //（状态 80→34、项目助理 100→899），那超出授权。
        // 2026-09-28：新增「子服务类型」列（服务类型的子级，固定宽 120），此处随之补上——
        // 它仍是固定宽、不参与自适应，原边界不变。
        // 2026-11-16：删除「节点」列（其信息并入「状态」列的流程节点显示），边界随列表同步。
        Assert.Equal("=40，状态=110，报告修改=80，业务人员=90，服务类型=100，子服务类型=120，开始日期=100，项目经理=80，项目助理=100",
                     observed.structure.others);
        // 行为：最长的那一行滚进视野后，列宽要装得下它的完整文本。
        // 会红的情形：把 Width 写回固定值（列宽不再随内容变）；或把 Auto 列改成不量内容。
        Assert.True(observed.numberWidth >= observed.numberTextWidth,
            $"项目编号列 {observed.numberWidth:0.#}px 装不下「{observed.numberText}」的 {observed.numberTextWidth:0.#}px");
        Assert.True(observed.nameWidth >= observed.nameTextWidth,
            $"项目名称列 {observed.nameWidth:0.#}px 装不下最长的 {observed.nameLen} 字（{observed.nameTextWidth:0.#}px）");
    }

    /// <summary>用**网格自己**的字体量文本宽度：DXGrid 的列自适应也拿单元格字体量（实测单元格是
    /// Microsoft YaHei UI 12），同一把尺子才有可比性——换字体量出来的数会偏大或偏小，断言就成了假的。</summary>
    private static double MeasureTextWidth(string text, System.Windows.Controls.Control grid)
    {
        var probe = new TextBlock
        {
            Text = text,
            FontFamily = grid.FontFamily,
            FontSize = grid.FontSize,
            FontStyle = grid.FontStyle,
            FontWeight = grid.FontWeight
        };
        probe.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return probe.DesiredSize.Width;
    }

    private T RunOnSta<T>(Func<T> action)
    {
        Exception? error = null;
        T result = default!;
        using var done = new ManualResetEventSlim(false);
        var thread = new Thread(() =>
        {
            try
            {
                var dispatcher = Dispatcher.CurrentDispatcher;
                SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));
                var task = Task.FromResult(action());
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

    /// <summary>与上面同构，只是动作本身是异步的：任务未完成时 PushFrame 泵消息，
    /// 使 DispatcherSynchronizationContext 上的续体（DB 查询回填、切换器的接力）得以推进。
    /// 选中行为必须走这一版——同步版里 LoadData 的续体与切换器都永远不会跑。</summary>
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
}
