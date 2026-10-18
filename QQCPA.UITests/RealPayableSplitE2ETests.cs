using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using DevExpress.Xpf.Core;
using DevExpress.Xpf.Editors;
using DevExpress.Xpf.Grid;
using FlaUI.Core.AutomationElements;
using Window = System.Windows.Window;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Services;
using QQCPA.Views.FinanceManagement;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>
/// 实付「新建 + 付款拆分」端到端直测（TC-PAYSPLIT-E2E-01），对齐老系统
/// PayableInfoWindow + HasPayableWindow 流程：
/// 新建实付 → 真实驱动 HasPayableSplitWindow（项目→合同自动带出、项目应付校验）
/// → 注入暂存明细 → 保存（主表 + 明细 diff 落库）。
///
/// 测试数据按用户要求保留，便于手工查看。
/// </summary>
[Collection("QQCPA Backend")]
public sealed class RealPayableSplitE2ETests
{
    private static readonly TimeSpan StaTimeout = TimeSpan.FromSeconds(180);
    private readonly ITestOutputHelper _out;

    public RealPayableSplitE2ETests(ITestOutputHelper output)
    {
        TestConfigBootstrap.Ensure();
        _out = output;
        BackendSession.LoginAsTestUser();
    }

    [Fact(DisplayName = "TC-PAYSPLIT-E2E-01 新建实付并拆分到两个待付款项目（真实窗口 + 真实库，数据保留）")]
    public async Task TC_PAYSPLIT_E2E_01_CreatePayableAndSplitToTwoProjects()
    {
        Session.CurrentModuleId = BackendSession.PayableModuleId;
        Assert.True(Session.CanCreate(Session.CurrentModuleId), "liujw 应有付款管理新增权限");

        var targets = PickTwoProjectsWithPayable();
        var proj1 = targets[0];
        var proj2 = targets[1];
        Assert.True(proj1.ProjectId != proj2.ProjectId, "拆分目标必须是两个不同项目");
        Assert.True(proj1.Remaining > 0 && proj2.Remaining > 0, "拆分目标必须仍需付款（应付余额 > 0）");

        var amount1 = Math.Min(1500m, Math.Floor(proj1.Remaining));
        var amount2 = Math.Min(500m, Math.Floor(proj2.Remaining));
        Assert.True(amount1 > 0 && amount2 > 0, "两个项目都应有足够的应付余额");
        var total = amount1 + amount2;

        const string title = "测试付款";
        const string description = "自动化测试-付款拆分";
        var serial = "PAYTEST-" + DateTime.Now.ToString("yyyyMMddHHmmss") + "-" + Guid.NewGuid().ToString("N")[..4];

        _out.WriteLine($"拆分目标：项目 {proj1.ProjectId}（合同 {proj1.ContractId}，还可付 {proj1.Remaining:F2}）分配 {amount1:F2}；" +
                       $"项目 {proj2.ProjectId}（合同 {proj2.ContractId}，还可付 {proj2.Remaining:F2}）分配 {amount2:F2}；合计 {total:F2}");

        using var cts = new CancellationTokenSource();
        var dismissTask = Task.Run(() => DismissDesktopMessageBox(
            new[] { "提示", "拆分错误" }, TimeSpan.FromSeconds(60), cts.Token));

        try
        {
            var ui = RunOnSta(() =>
            {
                var wnd = new RealPayableWindow(moduleCode: Session.CurrentModuleId);
                Assert.True(Find<SimpleButton>(wnd, "BtnInsertDetail").IsEnabled, "新建态「插入」按钮应可用");

                // 填写实付表头
                Find<TextEdit>(wnd, "TxtTitle").Text = title;
                Find<TextEdit>(wnd, "TxtAmount").Text = total.ToString("F2");
                Find<TextEdit>(wnd, "TxtSerial").Text = serial;
                Find<TextEdit>(wnd, "TxtDesc").Text = description;
                Find<DateEdit>(wnd, "DatPayTime").DateTime = DateTime.Now;
                var payWay = Find<ComboBoxEdit>(wnd, "CmbPayWay");
                payWay.SelectedIndex = 0;
                var institution = Find<ComboBoxEdit>(wnd, "CmbInstitution");
                institution.SelectedIndex = 0;
                var account = Find<ComboBoxEdit>(wnd, "CmbAccount");
                account.SelectedIndex = 0;

                // 真实驱动付款拆分窗口
                var split = new HasPayableSplitWindow(total);

                void AddRow((int ContractId, int ProjectId, decimal Remaining) target, decimal amount)
                {
                    Find<DevExpress.Xpf.Grid.LookUp.LookUpEdit>(split, "CmbProject").EditValue = target.ProjectId;

                    var contractText = Find<TextEdit>(split, "TxtContract").Text;
                    var infoText = Find<TextBlock>(split, "TxtProjectInfo").Text;
                    if (string.IsNullOrWhiteSpace(contractText))
                        throw new Exception($"项目 {target.ProjectId} 未自动带出合同");
                    if (!infoText.Contains("还可付"))
                        throw new Exception($"项目 {target.ProjectId} 未显示还可付：{infoText}");

                    Find<TextEdit>(split, "TxtRowAmount").Text = amount.ToString("F2");
                    Find<TextEdit>(split, "TxtRowTitle").Text = title;
                    var payType = Find<ComboBoxEdit>(split, "CmbPayType");
                    payType.SelectedIndex = 0;
                    if (payType.SelectedItem == null)
                        throw new Exception("付款类型字典未加载（Fina_HasPayableType/HasPayableType）");
                    Find<SimpleButton>(split, "BtnAddOrUpdate")
                        .RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                }

                AddRow(proj1, amount1);
                Assert.Equal(1, split.SplitRows.Count);
                Assert.Equal(proj1.Remaining - amount1, split.RemainingForProjectForTest(proj1.ProjectId));

                AddRow(proj2, amount2);
                Assert.Equal(2, split.SplitRows.Count);
                Assert.Equal(proj2.Remaining - amount2, split.RemainingForProjectForTest(proj2.ProjectId));

                TryClick(split, "BtnOk", out var splitError);
                if (split.Result.Count != 2)
                    throw new Exception($"拆分「确定」后 Result 应有 2 行（{splitError?.Message}）");
                Assert.Equal(total, split.Result.Sum(r => r.Amount ?? 0));

                wnd.ApplySplitResultForTest(split.Result);
                var gridRows = (List<RealPayableWindow.HasPayableDisplay>)
                    Find<GridControl>(wnd, "hasPayableGrid").ItemsSource;
                Assert.Equal(2, gridRows.Count);

                TryClick(wnd, "BtnToolbarSave", out var saveError);
                if (saveError != null)
                    throw new Exception($"保存处理器异常：{saveError.Message}");

                return (InstitutionId: (institution.SelectedItem as SysInstitution)?.InstitutionId,
                        AccountId: (account.SelectedItem as BankAccount)?.AccountId);
            });

            var messageText = await dismissTask;
            Assert.NotNull(messageText);
            Assert.Contains("保存成功", messageText);
            _out.WriteLine($"保存弹窗内容：{messageText} ✓");

            using var db = new SageLightDbContext();
            var rp = db.FinaRealPayables.AsNoTracking().Single(r => r.SerialNumber == serial);
            Assert.Equal(title, rp.Title);
            Assert.Equal(total, rp.Amount);
            Assert.Equal(description, rp.Description);
            Assert.Equal(ui.InstitutionId, rp.InstitutionId);
            Assert.Equal(ui.AccountId, rp.AccountId);
            Assert.Equal(Session.CurrentUser!.UserId, rp.CreateUserId);

            var details = db.FinaHasPayables.AsNoTracking()
                .Where(h => h.RealPayableId == rp.RealPayableId).ToList();
            Assert.Equal(2, details.Count);
            Assert.Equal(total, details.Sum(d => d.Amount ?? 0));
            Assert.All(details, d =>
            {
                Assert.Equal(rp.RealPayableId, d.RealPayableId);
                Assert.Equal(title, d.Title);
                Assert.Equal(d.Amount, d.BalanceAmount);
                Assert.NotNull(d.HasPayableType);
                Assert.NotNull(d.CreateTime);
                Assert.Equal(Session.CurrentUser.UserId, d.CreateUserId);
            });

            var d1 = details.Single(d => d.ProjectId == proj1.ProjectId);
            Assert.Equal(amount1, d1.Amount);
            Assert.Equal(proj1.ContractId, d1.ContractId);
            var d2 = details.Single(d => d.ProjectId == proj2.ProjectId);
            Assert.Equal(amount2, d2.Amount);
            Assert.Equal(proj2.ContractId, d2.ContractId);

            var (_, remaining1After) = RealPayableSplitService.GetProjectPayableInfo(db, proj1.ProjectId, 0);
            var (_, remaining2After) = RealPayableSplitService.GetProjectPayableInfo(db, proj2.ProjectId, 0);
            Assert.Equal(proj1.Remaining - amount1, remaining1After);
            Assert.Equal(proj2.Remaining - amount2, remaining2After);

            _out.WriteLine($"已保留测试数据：RealPayableID={rp.RealPayableId}，款项={title}，流水号={serial}，" +
                           $"合计={total:F2}；项目 {proj1.ProjectId} 分配 {amount1:F2}，项目 {proj2.ProjectId} 分配 {amount2:F2} ✓");
        }
        finally
        {
            cts.Cancel();
        }
    }

    /// <summary>取两个「应付余额为正」的真实项目（带合同与余额）。</summary>
    private static (int ContractId, int ProjectId, decimal Remaining)[] PickTwoProjectsWithPayable()
    {
        using var db = new SageLightDbContext();
        var payable = db.ContractPayables
            .Where(p => p.ProjectId > 0)
            .GroupBy(p => p.ProjectId)
            .Select(g => new { ProjectId = (int)g.Key!, Payable = g.Sum(x => x.Amount ?? 0) })
            .OrderByDescending(x => x.Payable)
            .Take(100)
            .ToList();

        var picked = new List<(int, int, decimal)>();
        foreach (var p in payable)
        {
            var otherHas = db.FinaHasPayables
                .Where(h => h.ProjectId == p.ProjectId)
                .Sum(h => h.Amount ?? 0);
            var remaining = p.Payable - otherHas;
            if (remaining < 1m) continue;

            var proj = db.ProjBaseInfos.AsNoTracking()
                .FirstOrDefault(x => x.ProjectId == p.ProjectId && x.ContractId > 0);
            if (proj == null) continue;

            picked.Add((proj.ContractId, proj.ProjectId, remaining));
            if (picked.Count == 2) break;
        }

        Assert.True(picked.Count == 2, "前置：库里应至少有 2 个有应付余额且带合同的项目");
        return picked.ToArray();
    }

    /// <summary>x:Name 字段是 internal，窗口控件一律 FindName 取。</summary>
    private static T Find<T>(Window window, string name) where T : class
        => (window.FindName(name) as T)
           ?? throw new InvalidOperationException($"窗口 {window.GetType().Name} 里找不到控件 {name}");

    private static void TryClick(Window window, string buttonName, out Exception? error)
    {
        try
        {
            error = null;
            Find<SimpleButton>(window, buttonName)
                .RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("DialogResult"))
        {
            error = null;
        }
        catch (Exception ex)
        {
            error = ex;
        }
    }

    private static string? DismissDesktopMessageBox(string[] titles, TimeSpan timeout,
        CancellationToken cancellationToken = default)
    {
        using var automation = new FlaUI.UIA3.UIA3Automation();
        var deadline = DateTime.UtcNow + timeout;
        while (!cancellationToken.IsCancellationRequested && DateTime.UtcNow < deadline)
        {
            try
            {
                var desktop = automation.GetDesktop();
                foreach (var t in titles)
                {
                    var dlg = desktop.FindFirstChild(cf =>
                        cf.ByClassName("#32770").And(cf.ByName(t)));
                    if (dlg == null) continue;

                    var text = dlg.FindAllDescendants(cf => cf.ByControlType(FlaUI.Core.Definitions.ControlType.Text))
                        .FirstOrDefault()?.Name;
                    var okBtn = dlg.FindFirstDescendant(cf => cf.ByName("确定"))
                               ?? dlg.FindFirstDescendant(cf => cf.ByControlType(FlaUI.Core.Definitions.ControlType.Button));
                    okBtn?.AsButton().Invoke();
                    return text;
                }
            }
            catch { }
            Thread.Sleep(200);
        }
        return null;
    }

    private static T RunOnSta<T>(Func<T> action)
    {
        Exception? error = null;
        T result = default!;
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
        if (!done.Wait(StaTimeout))
            throw new TimeoutException($"STA 线程未在 {StaTimeout.TotalSeconds:0} 秒内完成");
        if (error is not null)
            ExceptionDispatchInfo.Capture(error).Throw();
        return result;
    }
}
