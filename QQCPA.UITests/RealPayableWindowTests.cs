using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DevExpress.Xpf.Core;
using DevExpress.Xpf.Editors;
using DevExpress.Xpf.Grid;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Models;
using QQCPA.Views.FinanceManagement;
using Xunit;
using Window = System.Windows.Window;

namespace QQCPA.UITests;

/// <summary>
/// 实付窗口行内操作与图标回归：
///   · 工具栏（新增/修改/删除/保存/取消）与「插入」都有 SVG 图标
///   · 行内「编辑」把该行载入拆分窗口表单
///   · 行内「删除」确认后从暂存明细移除
/// </summary>
[Collection("QQCPA Backend")]
public sealed class RealPayableWindowTests
{
    public RealPayableWindowTests()
    {
        TestConfigBootstrap.Ensure();
        BackendSession.LoginAsTestUser();
    }

    [Fact(DisplayName = "TC-PAYABLE-UI-01 工具栏与插入按钮都有图标")]
    public void TC_PAYABLE_UI_01_ToolbarAndInsert_HaveGlyphs()
    {
        var missing = RunOnSta(() =>
        {
            var wnd = new RealPayableWindow(moduleCode: BackendSession.PayableModuleId);
            try
            {
                var names = new[]
                {
                    "BtnToolbarCreate", "BtnToolbarModify", "BtnToolbarDelete",
                    "BtnToolbarSave", "BtnToolbarCancel", "BtnInsertDetail"
                };
                return names.Where(n => Find<SimpleButton>(wnd, n).Glyph == null).ToList();
            }
            finally { wnd.Close(); }
        });

        Assert.True(missing.Count == 0, "以下按钮缺少图标：" + string.Join(", ", missing));
    }

    [Fact(DisplayName = "TC-PAYABLE-UI-02 行内编辑预载所选明细到表单")]
    public void TC_PAYABLE_UI_02_EditRow_PreloadsForm()
    {
        var target = PickProjectWithPayable();
        var result = RunOnSta(() =>
        {
            var split = new HasPayableSplitWindow(2000m, new List<FinaHasPayable>
            {
                new() { HasPayableId = 88, ContractId = target.ContractId, ProjectId = target.ProjectId,
                        Title = "行A", Amount = 800m, Description = "说明A" }
            });
            split.BeginEditAt(0);
            return (Amount: Find<TextEdit>(split, "TxtRowAmount").Text,
                    Title: Find<TextEdit>(split, "TxtRowTitle").Text,
                    Desc: Find<TextEdit>(split, "TxtRowDesc").Text,
                    Button: Find<SimpleButton>(split, "BtnAddOrUpdate").Content?.ToString());
        });

        Assert.Equal("800.00", result.Amount);
        Assert.Equal("行A", result.Title);
        Assert.Equal("说明A", result.Desc);
        Assert.Equal("保存修改", result.Button);
    }

    [Fact(DisplayName = "TC-PAYABLE-UI-03 行内删除确认后移除明细")]
    public void TC_PAYABLE_UI_03_DeleteRow_RemovesPendingDetail()
    {
        var target = PickProjectWithPayable();

        // 先清掉前序用例可能泄漏的本进程模态框，再按「确认删除」正文精确等待，
        // 确保点到的是本次删除的确认框（是），而不是桌面上任意 #32770。
        MessageBoxWatcher.DismissExisting();
        using var watcher = new MessageBoxWatcher("确定要删除已付信息", preferredButtonText: "是");

        var remaining = RunOnSta(() =>
        {
            var wnd = new RealPayableWindow(moduleCode: BackendSession.PayableModuleId);
            wnd.ApplySplitResultForTest(new List<FinaHasPayable>
            {
                new() { ContractId = target.ContractId, ProjectId = target.ProjectId, Title = "行A", Amount = 500m },
                new() { ContractId = target.ContractId, ProjectId = target.ProjectId, Title = "行B", Amount = 1500m }
            });
            wnd.Show();
            wnd.UpdateLayout();

            Assert.True(Find<SimpleButton>(wnd, "BtnInsertDetail").IsEnabled,
                "新建态应处于编辑状态");

            var grid = Find<GridControl>(wnd, "hasPayableGrid");
            var view = grid.View as TableView;
            var rowElement = view?.GetRowElementByRowHandle(0);
            if (rowElement == null) throw new Exception("已付信息第 0 行未实体化");

            var deleteButton = Descendants(rowElement).OfType<SimpleButton>()
                .FirstOrDefault(b => Equals(b.ToolTip, "删除"));
            if (deleteButton == null) throw new Exception("未找到行内删除按钮");

            deleteButton.RaiseEvent(new RoutedEventArgs(
                System.Windows.Controls.Primitives.ButtonBase.ClickEvent));

            var rows = (List<RealPayableWindow.HasPayableDisplay>)grid.ItemsSource;
            wnd.Close();
            return rows.Count;
        });

        Assert.True(watcher.Detected,
            "未捕获到行内删除确认框；最近看到的弹窗：" + MessageBoxWatcher.LastSeenDialog);
        Assert.Equal(1, remaining);
    }

    private static (int ContractId, int ProjectId) PickProjectWithPayable()
    {
        using var db = new SageLightDbContext();
        var projectId = db.ContractPayables.Where(p => p.ProjectId > 0)
            .GroupBy(p => p.ProjectId)
            .Select(g => new { ProjectId = (int)g.Key!, Amount = g.Sum(x => x.Amount ?? 0) })
            .OrderByDescending(x => x.Amount)
            .Select(x => x.ProjectId)
            .First();
        var project = db.ProjBaseInfos.AsNoTracking().First(p => p.ProjectId == projectId);
        return (project.ContractId, project.ProjectId);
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

    private static T Find<T>(Window window, string name) where T : class
        => (window.FindName(name) as T)
           ?? throw new InvalidOperationException($"窗口 {window.GetType().Name} 里找不到控件 {name}");

    private static T RunOnSta<T>(Func<T> action)
    {
        T result = default!;
        Exception? error = null;
        using var done = new ManualResetEventSlim(false);
        var thread = new Thread(() =>
        {
            try
            {
                var dispatcher = System.Windows.Threading.Dispatcher.CurrentDispatcher;
                SynchronizationContext.SetSynchronizationContext(
                    new System.Windows.Threading.DispatcherSynchronizationContext(dispatcher));
                result = action();
            }
            catch (Exception ex) { error = ex; }
            finally { done.Set(); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        if (!done.Wait(TimeSpan.FromSeconds(60)))
        {
            // 超时后确保不把模态框泄漏给后续用例（否则整轮测试都会连带挂死）。
            try { MessageBoxWatcher.DismissExisting(); } catch { }
            throw new TimeoutException(
                "STA 线程未在 60 秒内完成（可能是确认对话框未被关闭）；最近弹窗：" +
                MessageBoxWatcher.LastSeenDialog);
        }
        if (error != null)
            throw new InvalidOperationException("STA 线程执行失败：" + error.Message, error);
        return result;
    }
}
