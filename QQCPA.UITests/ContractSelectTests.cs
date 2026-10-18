using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Models;
using QQCPA.Views.CustomerManagement;
using QQCPA.Views.ProjectManagement;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>
/// ProjectWindow「选择合同」弹窗回归：曾因 14 行空名合同排在最前，一屏 11 行全是空白
/// （用户报「弹出空白窗口」），且搜索框一输入就抛 NullReferenceException（「不能筛选」）。
///
/// 断言落在两个真实现场上：真实 DB 里的 19827 行合同 + 真实 SelectionWindow 的渲染结果。
/// 触发方式沿用仓库既有直测基建：STA 线程建真窗口，RaiseEvent(LoadedEvent) 跑 Window_Loaded。
/// </summary>
[Collection("QQCPA Backend")]
public class ContractSelectTests
{
    private static readonly TimeSpan StaTimeout = TimeSpan.FromSeconds(240);
    private readonly ITestOutputHelper _out;

    public ContractSelectTests(ITestOutputHelper output) => _out = output;

    // ---------- TC-CONTRACTSEL-01：显示串的三种形态 ----------

    [Fact(DisplayName = "TC-CONTRACTSEL-01 合同显示串：正常拼接；空名合同给可辨认标签，不返回空")]
    public void ContractDisplay_EmptyName_GetsIdentifiableLabel()
    {
        var named = ProjectWindow.FormatContractDisplayForTest(
            new ContractBaseInfo { ContractId = 7, Name = "审计业务约定书", ContractNumber = "2024-01" });
        var namedNoNumber = ProjectWindow.FormatContractDisplayForTest(
            new ContractBaseInfo { ContractId = 8, Name = "审计业务约定书", ContractNumber = null });
        var nameless = ProjectWindow.FormatContractDisplayForTest(
            new ContractBaseInfo { ContractId = 42, Name = null, ContractNumber = null });
        var namelessWithNumber = ProjectWindow.FormatContractDisplayForTest(
            new ContractBaseInfo { ContractId = 43, Name = null, ContractNumber = "2024-02" });

        Assert.Equal("审计业务约定书(2024-01)", named);
        Assert.Equal("审计业务约定书", namedNoNumber);          // 无编号时保持原样，不加空括号
        Assert.Equal("（无名称合同 #42）", nameless);            // 修复前是 null → 列表里一整行空白
        Assert.Equal("(2024-02)", namelessWithNumber);
    }

    // ---------- TC-CONTRACTSEL-02：真窗口、真数据（选择合同） ----------

    [Fact(DisplayName = "TC-CONTRACTSEL-02 「选择合同」列表无空白行，且搜索框可用（不再抛 NRE）")]
    public void SelectContract_NoBlankRows_AndSearchWorks()
    {
        BackendSession.LoginAsTestUser();

        var r = RunOnSta(() =>
        {
            using var db = new SageLightDbContext();
            var project = db.ProjBaseInfos.AsNoTracking()
                .First(p => p.ContractId > 0);

            // 走生产路径取列表项：跑一次真 Window_Loaded 让 _contracts 落地，再调同一条构建器
            var window = new ProjectWindow(project);
            window.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
            var items = window.BuildContractSelectionItems();
            window.Close();

            var win = new SelectionWindow("选择合同", items, null);
            win.WindowStartupLocation = WindowStartupLocation.Manual;
            win.Left = 0;
            win.Top = 0;
            win.Show();
            Pump();

            var lst = (ListBox)win.FindName("LstItems")!;
            var rowsOnScreen = MeasureRowsOnScreen(lst);
            var rendered = RealizedRowTexts(lst, rowsOnScreen);
            var blankOnScreen = rendered.Count(t => t.Length == 0);

            // 空名合同必须沉底：首屏不该出现，且全部集中在尾部
            const string placeholderPrefix = "（无名称合同 #";
            var placeholders = items
                .Select((it, idx) => (it, idx))
                .Where(x => x.it.Name?.StartsWith(placeholderPrefix) == true)
                .Select(x => x.idx)
                .ToList();
            var firstPlaceholder = placeholders.Count > 0 ? placeholders[0] : -1;

            // 搜索：走 TextEdit 的 Text 属性 → 真实触发 EditValueChanged → FilterItems
            Exception? searchError = null;
            var countBefore = lst.Items.Count;
            try
            {
                ((DevExpress.Xpf.Editors.TextEdit)win.FindName("TxtSearch")!).Text = "不存在合同ZZZ";
                Pump();
            }
            catch (Exception ex) { searchError = ex; }
            var countAfterMiss = lst.Items.Count;

            var afterRestore = countBefore;
            try
            {
                ((DevExpress.Xpf.Editors.TextEdit)win.FindName("TxtSearch")!).Text = "";
                Pump();
                afterRestore = lst.Items.Count;
            }
            catch (Exception ex) { searchError ??= ex; }

            var rtb = new System.Windows.Media.Imaging.RenderTargetBitmap(
                (int)win.ActualWidth, (int)win.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(win);
            var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
            enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(rtb));
            using (var fs = System.IO.File.Create(
                System.IO.Path.Combine(TestConfig.ArtifactsDir, "contract-select-after.png"))) enc.Save(fs);

            win.Close();

            return (total: items.Count, named: items.Count(i => string.IsNullOrEmpty(i.Name)),
                    rowsOnScreen, blankOnScreen, rendered, searchError,
                    countBefore, countAfterMiss, afterRestore,
                    placeholderCount: placeholders.Count, firstPlaceholder);
        });

        _out.WriteLine($"合同总数={r.total}；显示串为空={r.named}；一屏行数={r.rowsOnScreen}；空白行={r.blankOnScreen}");
        _out.WriteLine($"首屏渲染文字 = {string.Join(" | ", r.rendered)}");
        _out.WriteLine($"搜索前={r.countBefore}；搜不存在的词={r.countAfterMiss}；清空后={r.afterRestore}");
        _out.WriteLine($"搜索异常 = {r.searchError?.ToString() ?? "<无>"}");

        Assert.Equal(0, r.named);                 // 没有任何一项的显示串为空
        Assert.True(r.rowsOnScreen > 0, "ListBox 应有可见行");
        Assert.Equal(0, r.blankOnScreen);         // 一屏之内不再有空白行 ← 用户报的「空白窗口」
        Assert.True(r.placeholderCount > 0, "库里应仍有空名合同（本用例取样前提；若已清理请一并更新）");
        Assert.True(r.firstPlaceholder >= r.rowsOnScreen,
            $"空名合同仍出现在首屏（首个位于第 {r.firstPlaceholder} 行，一屏 {r.rowsOnScreen} 行）");
        Assert.Equal(r.total - r.placeholderCount, r.firstPlaceholder);  // 且全部集中在尾部
        Assert.Null(r.searchError);               // 修复前这里是 NullReferenceException
        Assert.Equal(0, r.countAfterMiss);        // 搜不存在的词应过滤成 0 条
        Assert.Equal(r.countBefore, r.afterRestore);
    }

    // ---------- TC-CONTRACTSEL-03：查看合同（「...」按钮） ----------

    [Fact(DisplayName = "TC-CONTRACTSEL-03 「查看合同」：空名合同也能开窗，回显不再空白")]
    public void ViewContract_NamelessContract_StillOpens()
    {
        BackendSession.LoginAsTestUser();

        var r = RunOnSta<(int projectId, int contractId, string shown, string title, string? entityName)?>(() =>
        {
            using var db = new SageLightDbContext();
            // 用真项目走一遍：找一条「项目引用了空名合同」的记录（库里有 6 条）
            var project = db.ProjBaseInfos.AsNoTracking()
                .Where(p => db.ContractBaseInfos.Any(c =>
                    c.ContractId == p.ContractId && (c.Name == null || c.Name == "")))
                .FirstOrDefault();
            if (project == null) return null;

            var window = new ProjectWindow(project);
            window.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));

            // 「...」按钮的前置条件：Tag 必须是可用的 ContractId，否则点了毫无反应
            var tag = ((DevExpress.Xpf.Editors.TextEdit)window.FindName("ContractTextBox")!).Tag;
            var shown = ((DevExpress.Xpf.Editors.TextEdit)window.FindName("ContractTextBox")!).Text;

            // 按钮里做的第二件事：按 Tag 取实体再造 ContractWindow（ShowDialog 会卡住直测，故只到构造为止）
            var entity = db.ContractBaseInfos.Find((int)tag!);
            var contractWindow = new ContractWindow(entity);
            var title = contractWindow.Title;
            contractWindow.Close();
            window.Close();

            return (project.ProjectId, (int)tag!, shown, title, entity?.Name);
        });

        Assert.True(r.HasValue, "库里应存在「项目引用空名合同」的记录（现有 6 条），否则本用例的取样前提不成立");
        var v = r!.Value;
        _out.WriteLine($"项目 {v.projectId} 的合同 {v.contractId}（库中 Name={v.entityName ?? "<NULL>"}）" +
                       $"→ 回显「{v.shown}」，ContractWindow 标题「{v.title}」");

        Assert.False(string.IsNullOrWhiteSpace(v.shown), "合同回显不该是空白");
        Assert.False(string.IsNullOrWhiteSpace(v.title), "查看合同窗口不该没有标题");
    }

    // ---------- 夹具 ----------

    /// <summary>一屏能放几行（取第一个已实体化容器的高度反推）。</summary>
    private static int MeasureRowsOnScreen(ListBox lst)
    {
        for (var i = 0; i < 40; i++)
        {
            if (lst.ItemContainerGenerator.ContainerFromIndex(i) is ListBoxItem { ActualHeight: > 0 } c)
                return (int)(lst.ActualHeight / c.ActualHeight);
        }
        return 0;
    }

    /// <summary>取前 N 行已实体化容器的真实渲染文字（DisplayMemberPath 生成的是 TextBlock）。</summary>
    private static List<string> RealizedRowTexts(ListBox lst, int rows)
    {
        var texts = new List<string>();
        for (var i = 0; i < Math.Max(rows, 1); i++)
        {
            if (lst.ItemContainerGenerator.ContainerFromIndex(i) is not ListBoxItem c) continue;
            texts.Add(Descendants(c).OfType<TextBlock>().FirstOrDefault()?.Text ?? "");
        }
        return texts;
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            yield return child;
            foreach (var d in Descendants(child)) yield return d;
        }
    }

    /// <summary>把 Dispatcher 队列跑到底，让布局/渲染落地。</summary>
    private static void Pump()
    {
        var frame = new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,
            new Action(() => frame.Continue = false));
        Dispatcher.PushFrame(frame);
    }

    /// <summary>同本仓其它直测（各自持有一份，无共享基类）。</summary>
    private static T RunOnSta<T>(Func<T> action)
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
                result = action();
            }
            catch (Exception ex) { error = ex; }
            finally { done.Set(); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        if (!done.Wait(StaTimeout))
            throw new TimeoutException($"STA 线程未在 {StaTimeout.TotalSeconds:0} 秒内完成");
        if (error is not null)
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw();
        return result;
    }
}
