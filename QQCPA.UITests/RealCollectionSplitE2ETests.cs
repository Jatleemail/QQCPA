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
/// 收款管理「新建 + 拆分」端到端直测（TC-SPLIT-E2E-01）：
/// 复刻列表页「新建」入口的权限闸门（Session.CanCreate@004002），在 STA 线程上真实构造
/// RealCollectionInfoWindow（无参构造 = 新建模式，ctor 自动进入编辑态），
/// 走完整窗口流程——填表单 → 真实驱动 HasReceivedSplitWindow（模态泵 + BeginInvoke：
/// 真实点「添加行」按钮、行赋值、真实点「确定」触发校验与 Result 组装）→ 注入暂存列表
/// （ApplySplitResultForTest 与 InsertDetail_Click 确定分支同一代码路径）→
/// 真实点「保存」（ToolbarSave_Click：双重校验 + 主表落库 + ApplyPendingDetails diff 落库），
/// 「保存成功」模态弹窗由后台 UIA 线程自动点掉。最后真实库断言：
/// 实收主表 1 行 + 拆分明细 2 行（合计 = 实收金额 2000，合同/项目回填正确）。
///
/// 本机无合成输入（仓内已知限制），故不走 FlaUI 键鼠驱动，走 STA 窗口直测。
/// </summary>
[Collection("QQCPA Backend")]
public sealed class RealCollectionSplitE2ETests : IDisposable
{
    private const string Prefix = "UITEST_拆分E2E_";
    private static readonly TimeSpan StaTimeout = TimeSpan.FromSeconds(180);

    private readonly ITestOutputHelper _out;

    public RealCollectionSplitE2ETests(ITestOutputHelper output)
    {
        TestConfigBootstrap.Ensure();
        _out = output;
        BackendSession.LoginAsTestUser();
        CleanupLeftovers();
    }

    [Fact(DisplayName = "TC-SPLIT-E2E-01 从收款管理新建实收 2000 元并拆分到两个项目（真实窗口 + 真实库）")]
    public void TC_SPLIT_E2E_01_CreateCollectionAndSplitToTwoProjects()
    {
        // === 列表页「新建」入口的权限闸门（BtnAdd_Click 同一路径）===
        Session.CurrentModuleId = BackendSession.CollectionModuleId;
        Assert.True(Session.CanCreate(Session.CurrentModuleId), "liujw 应有收款管理新增权限");

        var title = Prefix + Guid.NewGuid().ToString("N").Substring(0, 8);
        var targets = PickTwoProjects();
        var proj1 = targets[0];
        var proj2 = targets[1];
        // 金额随项目应收余额取（项目应收校验会拦截超应收的行）
        var amount1 = Math.Min(Math.Floor(targets[0].Remaining), 1500m);
        var amount2 = Math.Min(Math.Floor(targets[1].Remaining), 500m);
        var total = amount1 + amount2;
        _out.WriteLine($"拆分目标：项目 {proj1.ProjectId}（合同 {proj1.ContractId}，余额 {targets[0].Remaining:F2}）{amount1} + " +
                       $"项目 {proj2.ProjectId}（合同 {proj2.ContractId}，余额 {targets[1].Remaining:F2}）{amount2}");

        // 后台 UIA 线程：自动点掉保存路径弹出的模态 MessageBox（原生 #32770 对话框）
        var dismissTask = Task.Run(() =>
            DismissDesktopMessageBox(new[] { "提示", "拆分错误" }, TimeSpan.FromSeconds(60)));

        var ok = RunOnSta(() =>
        {
            // 无参构造 = 新建模式，ctor 自动 ToolbarCreate（进入编辑态，插入按钮可用）
            var wnd = new RealCollectionInfoWindow(moduleCode: Session.CurrentModuleId);
            Assert.True(Find<SimpleButton>(wnd, "BtnInsertDetail").IsEnabled, "新建态「插入」按钮应可用");

            // === 填表单（同用户在 TxtTitle/TxtAmount 里录入）===
            Find<TextEdit>(wnd, "TxtTitle").Text = title;
            Find<TextEdit>(wnd, "TxtAmount").Text = total.ToString("F2");
            Find<DateEdit>(wnd, "TxtDate").DateTime = DateTime.Now;

            // === 真实驱动拆分对话框（ShowDialog 会卡住直测，仓内已知限制——
            // 构造后直接 RaiseEvent 点真实按钮，处理器路径与模态完全一致）===
            var split = new HasReceivedSplitWindow(total);
            AddSplitRow(split, (proj1.ContractId, proj1.ProjectId), amount1);
            AddSplitRow(split, (proj2.ContractId, proj2.ProjectId), amount2);
            if (split.SplitRows.Count != 2)
                throw new Exception($"拆分行应为 2 行，实际 {split.SplitRows.Count}");

            // 真实点「确定」：合计 2000 = 总额 → Result 组装 → DialogResult=true
            // （对未模态窗口抛 InvalidOperationException 属预期，Result 在抛异常前已赋好）
            TryClick(split, "BtnOk", out var splitError);
            if (split.Result.Count != 2)
                throw new Exception($"拆分「确定」后 Result 应有 2 行（{splitError?.Message}）");

            // 注入暂存列表（同 InsertDetail_Click 确定分支）
            wnd.ApplySplitResultForTest(split.Result);

            var gridRows = (System.Collections.Generic.List<RealCollectionInfoWindow.HasReceivedDisplay>)
                Find<GridControl>(wnd, "hasReceivedGrid").ItemsSource;
            if (gridRows?.Count != 2)
                throw new Exception($"拆分后网格应显示 2 行，实际 {gridRows?.Count ?? 0}");

            // === 真实点「保存」：校验 → 主表落库 → 明细 diff 落库 → 弹「保存成功」
            // （后台线程点掉）→ DialogResult=true 对未模态窗口抛 InvalidOperationException
            //  （数据已落库，属预期）===
            TryClick(wnd, "BtnToolbarSave", out var saveError);
            if (saveError != null)
                throw new Exception($"保存处理器异常：{saveError.Message}");
            return true;
        });

        Assert.True(ok, "窗口流程应走完");

        var messageText = dismissTask.Result;
        Assert.NotNull(messageText);
        Assert.Contains("保存成功", messageText);
        _out.WriteLine($"保存弹窗内容：{messageText} ✓");

        // === 真实库断言：主表 1 行 + 拆分明细 2 行 ===
        using (var db = new SageLightDbContext())
        {
            var rc = db.FinaRealCollections.AsNoTracking().Single(r => r.Title == title);
            Assert.Equal(total, rc.Amount);

            var details = db.FinaHasReceiveds.AsNoTracking()
                .Where(h => h.RealCollectionId == rc.RealCollectionId)
                .ToList();
            Assert.Equal(2, details.Count);
            Assert.Equal(total, details.Sum(d => d.Amount ?? 0));
            Assert.All(details, d =>
            {
                Assert.Equal(rc.RealCollectionId, d.RealCollectionId);
                Assert.Equal(d.Amount, d.BalanceAmount);
                Assert.NotNull(d.CreateTime);
            });

            var d1 = details.Single(d => d.ProjectId == proj1.ProjectId);
            Assert.Equal(amount1, d1.Amount);
            Assert.Equal(proj1.ContractId, d1.ContractId);
            var d2 = details.Single(d => d.ProjectId == proj2.ProjectId);
            Assert.Equal(amount2, d2.Amount);
            Assert.Equal(proj2.ContractId, d2.ContractId);

            _out.WriteLine($"实收 RealCollectionID={rc.RealCollectionId}：项目 {proj1.ProjectId} {amount1} + " +
                           $"项目 {proj2.ProjectId} {amount2}，合计 {total} ✓");
        }
    }

    [Fact(DisplayName = "TC-SPLIT-E2E-04 手工验收：实收内容“测试2”新增并拆分到两个待收款项目（数据保留）")]
    public async Task TC_SPLIT_E2E_04_CreateTest2AndKeepData()
    {
        // === 列表页「新建」入口的权限闸门（BtnAdd_Click 同一路径）===
        Session.CurrentModuleId = BackendSession.CollectionModuleId;
        Assert.True(Session.CanCreate(Session.CurrentModuleId), "liujw 应有收款管理新增权限");

        // === 取样：两个仍需收款（应收余额 > 0）且金额足够的真实项目 ===
        var targets = PickTwoProjects();
        var proj1 = targets[0];
        var proj2 = targets[1];
        Assert.True(proj1.ProjectId != proj2.ProjectId, "拆分目标必须是两个不同项目");
        Assert.True(proj1.Remaining > 0 && proj2.Remaining > 0, "拆分目标必须仍需收款（应收余额 > 0）");

        var amount1 = Math.Min(1500m, Math.Floor(proj1.Remaining));
        var amount2 = Math.Min(500m, Math.Floor(proj2.Remaining));
        Assert.True(amount1 > 0 && amount2 > 0, "两个项目都应有足够的应收余额");
        var total = amount1 + amount2;

        const string title = "测试2";
        const string description = "自动化测试-收款拆分-测试2";
        var serial = "TEST2-" + DateTime.Now.ToString("yyyyMMddHHmmss") + "-" + Guid.NewGuid().ToString("N")[..4];

        _out.WriteLine($"拆分目标：项目 {proj1.ProjectId}（合同 {proj1.ContractId}，还需收款 {proj1.Remaining:F2}）分配 {amount1:F2}；" +
                       $"项目 {proj2.ProjectId}（合同 {proj2.ContractId}，还需收款 {proj2.Remaining:F2}）分配 {amount2:F2}；合计 {total:F2}");

        using var cts = new CancellationTokenSource();
        var dismissTask = Task.Run(() => DismissDesktopMessageBox(
            new[] { "提示", "拆分错误" }, TimeSpan.FromSeconds(60), cts.Token));

        try
        {
            var ui = RunOnSta(() =>
            {
                // 无参构造 = 新建模式，ctor 自动进入编辑态
                var wnd = new RealCollectionInfoWindow(moduleCode: Session.CurrentModuleId);
                Assert.True(Find<SimpleButton>(wnd, "BtnInsertDetail").IsEnabled, "新建态「插入」按钮应可用");

                // === 填写全部表单字段（实收内容 = 测试2）===
                Find<TextEdit>(wnd, "TxtTitle").Text = title;
                Find<TextEdit>(wnd, "TxtAmount").Text = total.ToString("F2");
                Find<DateEdit>(wnd, "TxtDate").DateTime = DateTime.Now;
                var institutionBox = Find<ComboBoxEdit>(wnd, "CmbInstitution");
                institutionBox.SelectedIndex = 0;
                var accountBox = Find<ComboBoxEdit>(wnd, "CmbAccount");
                accountBox.SelectedIndex = 0;
                Find<TextEdit>(wnd, "TxtSerial").Text = serial;
                Find<TextEdit>(wnd, "TxtDesc").Text = description;

                // === 真实驱动收款拆分窗口 ===
                var split = new HasReceivedSplitWindow(total);

                void AddRow((int ContractId, int ProjectId, decimal Remaining) target, decimal amount)
                {
                    Find<DevExpress.Xpf.Grid.LookUp.LookUpEdit>(split, "CmbProject").EditValue = target.ProjectId;

                    var contractText = Find<TextEdit>(split, "TxtContract").Text;
                    var infoText = Find<TextBlock>(split, "TxtProjectInfo").Text;
                    if (string.IsNullOrWhiteSpace(contractText))
                        throw new Exception($"项目 {target.ProjectId} 未自动带出合同");
                    if (!infoText.Contains("还需接收"))
                        throw new Exception($"项目 {target.ProjectId} 未显示还需接收：{infoText}");

                    Find<TextEdit>(split, "TxtRowAmount").Text = amount.ToString("F2");
                    Find<TextEdit>(split, "TxtRowDesc").Text = "测试2";
                    Find<SimpleButton>(split, "BtnAddOrUpdate")
                        .RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                }

                AddRow(proj1, amount1);
                Assert.Equal(1, split.SplitRows.Count);
                Assert.Equal(proj1.Remaining - amount1, split.RemainingForProjectForTest(proj1.ProjectId));

                AddRow(proj2, amount2);
                Assert.Equal(2, split.SplitRows.Count);
                Assert.Equal(proj2.Remaining - amount2, split.RemainingForProjectForTest(proj2.ProjectId));
                Assert.All(split.SplitRows, r => Assert.Equal("测试2", r.Description));

                // 真实点「确定」：合计 = 总额 + 项目应收校验 → Result 组装
                TryClick(split, "BtnOk", out var splitError);
                if (split.Result.Count != 2)
                    throw new Exception($"拆分「确定」后 Result 应有 2 行（{splitError?.Message}）");
                Assert.Equal(total, split.Result.Sum(r => r.Amount ?? 0));

                // 注入暂存列表（同 InsertDetail_Click 确定分支）
                wnd.ApplySplitResultForTest(split.Result);
                var gridRows = (System.Collections.Generic.List<RealCollectionInfoWindow.HasReceivedDisplay>)
                    Find<GridControl>(wnd, "hasReceivedGrid").ItemsSource;
                Assert.Equal(2, gridRows.Count);

                // 真实点「保存」
                TryClick(wnd, "BtnToolbarSave", out var saveError);
                if (saveError != null)
                    throw new Exception($"保存处理器异常：{saveError.Message}");

                return (InstitutionId: (institutionBox.SelectedItem as SysInstitution)?.InstitutionId,
                        AccountId: (accountBox.SelectedItem as BankAccount)?.AccountId);
            });

            var messageText = await dismissTask;
            Assert.NotNull(messageText);
            Assert.Contains("保存成功", messageText);
            _out.WriteLine($"保存弹窗内容：{messageText} ✓");

            // === 真实库断言：主表 + 两条明细 ===
            using var db = new SageLightDbContext();
            var rc = db.FinaRealCollections.AsNoTracking().Single(r => r.SerialNumber == serial);
            Assert.Equal(title, rc.Title);
            Assert.Equal(total, rc.Amount);
            Assert.Equal(description, rc.Description);
            Assert.Equal(ui.InstitutionId, rc.InstitutionId);
            Assert.Equal(ui.AccountId, rc.AccountId);
            Assert.NotNull(rc.RealCollectionTime);
            Assert.Equal(DateTime.Now.Date, rc.RealCollectionTime!.Value.Date);
            Assert.Equal(Session.CurrentUser!.UserId, rc.CreateUserId);

            var details = db.FinaHasReceiveds.AsNoTracking()
                .Where(h => h.RealCollectionId == rc.RealCollectionId)
                .ToList();
            Assert.Equal(2, details.Count);
            Assert.Equal(total, details.Sum(d => d.Amount ?? 0));
            Assert.All(details, d =>
            {
                Assert.Equal(rc.RealCollectionId, d.RealCollectionId);
                Assert.Equal("测试2", d.Description);
                Assert.Equal(d.Amount, d.BalanceAmount);
                Assert.NotNull(d.CreateTime);
                Assert.Equal(Session.CurrentUser.UserId, d.CreateUserId);
                Assert.False(string.IsNullOrWhiteSpace(d.Title));
            });

            var d1 = details.Single(d => d.ProjectId == proj1.ProjectId);
            Assert.Equal(amount1, d1.Amount);
            Assert.Equal(proj1.ContractId, d1.ContractId);
            var d2 = details.Single(d => d.ProjectId == proj2.ProjectId);
            Assert.Equal(amount2, d2.Amount);
            Assert.Equal(proj2.ContractId, d2.ContractId);

            // 两个项目的「还需接收」分别减少对应金额（realCollectionId=0：包含本次落库明细）
            var (_, remaining1After) = RealCollectionSplitService.GetProjectReceivableInfo(db, proj1.ProjectId, 0);
            var (_, remaining2After) = RealCollectionSplitService.GetProjectReceivableInfo(db, proj2.ProjectId, 0);
            Assert.Equal(proj1.Remaining - amount1, remaining1After);
            Assert.Equal(proj2.Remaining - amount2, remaining2After);

            // 列表页查询：实收内容“测试2”能查到本条；随机关键字查不到
            var userId = Session.CurrentUser.UserId;
            var hit = RealCollectionListPage.QueryRows(db, userId, keyword: title).ToList();
            Assert.Contains(hit, r => r.RealCollectionId == rc.RealCollectionId);
            var miss = RealCollectionListPage.QueryRows(db, userId,
                keyword: "TEST2_NOT_" + Guid.NewGuid().ToString("N")).ToList();
            Assert.DoesNotContain(miss, r => r.RealCollectionId == rc.RealCollectionId);

            _out.WriteLine($"已保留测试数据：RealCollectionID={rc.RealCollectionId}，实收内容={title}，流水号={serial}，" +
                           $"合计={total:F2}；项目 {proj1.ProjectId} 分配 {amount1:F2}，项目 {proj2.ProjectId} 分配 {amount2:F2} ✓");
        }
        finally
        {
            cts.Cancel();
        }
    }

    [Fact(DisplayName = "TC-SPLIT-E2E-05 已收信息行内编辑/删除按钮显示图标")]
    public void TC_SPLIT_E2E_05_HasReceivedRowButtonsHaveGlyphs()
    {
        Session.CurrentModuleId = BackendSession.CollectionModuleId;

        var result = RunOnSta(() =>
        {
            var wnd = new RealCollectionInfoWindow(moduleCode: Session.CurrentModuleId);
            var (contractId, projectId) = PickRealContractProject();
            wnd.ApplySplitResultForTest(new List<FinaHasReceived>
            {
                new() { ContractId = contractId, ProjectId = projectId, Amount = 100m, Title = "测试行" }
            });

            // 显示窗口以完成真实布局（行元素才会实体化）
            wnd.Show();
            wnd.UpdateLayout();

            var grid = Find<GridControl>(wnd, "hasReceivedGrid");
            var view = grid.View as DevExpress.Xpf.Grid.TableView;
            var rowElement = view?.GetRowElementByRowHandle(0);
            if (rowElement == null) throw new Exception("已收信息第 0 行未实体化，无法验证行内按钮");

            var buttons = Descendants(rowElement).OfType<SimpleButton>().ToList();
            var edit = buttons.FirstOrDefault(b => Equals(b.ToolTip, "编辑"));
            var delete = buttons.FirstOrDefault(b => Equals(b.ToolTip, "删除"));
            if (edit == null || delete == null) throw new Exception("未找到行内编辑/删除按钮");

            var glyphs = (Edit: edit.Glyph != null, Delete: delete.Glyph != null);
            wnd.Close();
            return glyphs;
        });

        Assert.True(result.Edit, "行内「编辑」按钮应显示图标");
        Assert.True(result.Delete, "行内「删除」按钮应显示图标");
    }

    [Fact(DisplayName = "TC-SPLIT-E2E-03 同一项目多行分配按暂存口径扣减剩余（余额1500 先加800 剩700）")]
    public void TC_SPLIT_E2E_03_PendingAllocationReducesRemaining()
    {
        var targets = PickTwoProjects();
        var proj = targets[0];
        // 单行金额取余额内的一半以内，保证有可观测的扣减
        var first = Math.Min(Math.Floor(proj.Remaining), 800m);
        Assert.True(first > 0, "取样前提：项目应有正的应收余额");

        var result = RunOnSta(() =>
        {
            var split = new HasReceivedSplitWindow(proj.Remaining);
            var before = split.RemainingForProjectForTest(proj.ProjectId);

            AddSplitRow(split, (proj.ContractId, proj.ProjectId), first);
            var afterAdd = split.RemainingForProjectForTest(proj.ProjectId);

            // 再添加同项目一行（不超剩余）→ 继续扣减
            var second = Math.Min(Math.Floor(afterAdd), 100m);
            if (second > 0)
                AddSplitRow(split, (proj.ContractId, proj.ProjectId), second);

            return (before, afterAdd, afterSecond: split.RemainingForProjectForTest(proj.ProjectId),
                    second, rowCount: split.SplitRows.Count);
        });

        Assert.Equal(proj.Remaining, result.before);
        Assert.Equal(proj.Remaining - first, result.afterAdd);
        _out.WriteLine($"项目 {proj.ProjectId}：初始 {result.before:F2} → 加 {first:F2} 后 {result.afterAdd:F2}");
        if (result.second > 0)
        {
            Assert.Equal(proj.Remaining - first - result.second, result.afterSecond);
            Assert.Equal(2, result.rowCount);
            _out.WriteLine($"再加 {result.second:F2} 后剩余 {result.afterSecond:F2}，行数 {result.rowCount} ✓");
        }
    }

    [Fact(DisplayName = "TC-SPLIT-E2E-02 明细行内 ✎ 按钮真实可点击（渲染层回归：轻量模板/行定位）")]
    public void TC_SPLIT_E2E_02_RowEditButton_Clickable()
    {
        var targets = PickTwoProjects();
        var proj1 = targets[0];

        var ok = RunOnSta(() =>
        {
            var split = new HasReceivedSplitWindow(2000m);
            AddSplitRow(split, (proj1.ContractId, proj1.ProjectId), 800m);

            // 显示窗口以完成真实布局（行元素才会实体化）
            split.Show();
            split.UpdateLayout();

            var view = Find<GridControl>(split, "splitGrid").View as DevExpress.Xpf.Grid.TableView;
            var rowElement = view?.GetRowElementByRowHandle(0);
            if (rowElement == null) throw new Exception("第 0 行未实体化，无法验证行内按钮");

            var editButton = Descendants(rowElement!).OfType<SimpleButton>()
                .FirstOrDefault(b => Equals(b.ToolTip, "修改"));
            if (editButton == null) throw new Exception("行内「修改」按钮未找到");

            // 真实点击：应把该行载入表单（按钮变「保存修改」）——即处理器被调用且定位到行
            editButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));

            var addOrUpdate = Find<SimpleButton>(split, "BtnAddOrUpdate");
            var amountBox = Find<TextEdit>(split, "TxtRowAmount");
            var result = (content: addOrUpdate.Content?.ToString(), amount: amountBox.Text);
            split.Close();
            return result;
        });

        Assert.Equal("保存修改", ok.content);
        Assert.Equal("800.00", ok.amount);
        _out.WriteLine("行内 ✎ 点击 → 表单载入该行（按钮变「保存修改」、金额 800.00）✓");
    }

    /// <summary>视觉树后裔枚举（仓内既有模式，见 ContractSelectTests）。</summary>
    private static IEnumerable<System.Windows.DependencyObject> Descendants(System.Windows.DependencyObject root)
    {
        var count = System.Windows.Media.VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(root, i);
            yield return child;
            foreach (var d in Descendants(child)) yield return d;
        }
    }

    /// <summary>经表单录入一条拆分行（项目先行 → 合同自动带出 → 金额 → 真实点「添加」按钮）。</summary>
    private static void AddSplitRow(HasReceivedSplitWindow split,
        (int ContractId, int ProjectId) target, decimal amount)
    {
        Find<DevExpress.Xpf.Grid.LookUp.LookUpEdit>(split, "CmbProject").EditValue = target.ProjectId;
        Find<TextEdit>(split, "TxtRowAmount").Text = amount.ToString("F2");
        Find<SimpleButton>(split, "BtnAddOrUpdate")
            .RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
    }

    /// <summary>x:Name 字段是 internal（本仓没有 InternalsVisibleTo），窗口控件一律 FindName 取。</summary>
    private static T Find<T>(System.Windows.Window window, string name) where T : class
        => (window.FindName(name) as T)
           ?? throw new InvalidOperationException($"窗口 {window.GetType().Name} 里找不到控件 {name}");

    /// <summary>RaiseEvent 点真实按钮处理器。处理器末尾对未模态窗口设置 DialogResult
    /// 抛的 InvalidOperationException 属预期路径（数据已落库），吞掉；其他异常记入 error。</summary>
    private static void TryClick(System.Windows.Window window, string buttonName, out Exception? error)
    {
        try
        {
            error = null;
            Find<SimpleButton>(window, buttonName)
                .RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("DialogResult"))
        {
            // 窗口未以 ShowDialog 方式显示：DialogResult=true 抛此异常，属预期
            error = null;
        }
        catch (Exception ex)
        {
            error = ex;
        }
    }

    /// <summary>取两个「应收余额为正」的真实项目（带合同与余额，作为拆分目标——
    /// 项目应收校验会拦截无应收/超应收的行，取样必须避开）。</summary>
    /// <summary>取真实库中一对有效的 (ContractId, ProjectId)（ProjBaseInfo 带 ContractId）。</summary>
    private static (int ContractId, int ProjectId) PickRealContractProject()
    {
        using var db = new SageLightDbContext();
        var proj = db.ProjBaseInfos.Where(p => p.ContractId > 0).OrderBy(p => p.ProjectId).First();
        return (proj.ContractId, proj.ProjectId);
    }

    private static (int ContractId, int ProjectId, decimal Remaining)[] PickTwoProjects(decimal minRemaining = 1m)
    {
        using var db = new SageLightDbContext();
        // 先取应收最大的前 50 个项目，再逐个算余额（应收最大的可能已收满，需跳过）
        var receivable = db.ContractReceiveables
            .Where(r => r.ProjectId > 0)
            .GroupBy(r => r.ProjectId)
            .Select(g => new { ProjectId = (int)g.Key!, Receivable = g.Sum(x => x.Amount ?? 0) })
            .OrderByDescending(x => x.Receivable)
            .Take(50)
            .ToList();

        var picked = new List<(int, int, decimal)>();
        foreach (var r in receivable)
        {
            var otherHas = db.FinaHasReceiveds
                .Where(h => h.ProjectId == r.ProjectId)
                .Sum(h => h.Amount ?? 0);
            var remaining = r.Receivable - otherHas;
            if (remaining < minRemaining) continue;

            var proj = db.ProjBaseInfos.AsNoTracking()
                .FirstOrDefault(p => p.ProjectId == r.ProjectId && p.ContractId > 0);
            if (proj == null) continue;
            picked.Add((proj.ContractId, proj.ProjectId, remaining));
            if (picked.Count == 2) break;
        }
        Assert.True(picked.Count == 2, "前置：库里应至少有 2 个有应收余额且带合同的项目");
        return picked.ToArray();
    }

    /// <summary>后台线程轮询桌面，点掉原生 MessageBox（窗口类 #32770），返回弹窗正文。</summary>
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

    // ============================ STA 夹具与自清理 ============================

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

    private static void CleanupLeftovers()
    {
        try
        {
            using var db = new SageLightDbContext();
            var ids = db.FinaRealCollections
                .Where(r => r.Title != null && r.Title.StartsWith(Prefix))
                .Select(r => r.RealCollectionId).ToList();
            db.FinaHasReceiveds.RemoveRange(db.FinaHasReceiveds.Where(h => ids.Contains(h.RealCollectionId!.Value)));
            db.FinaRealCollections.RemoveRange(db.FinaRealCollections.Where(r => ids.Contains(r.RealCollectionId)));
            db.SaveChanges();
        }
        catch { }
    }

    public void Dispose() => CleanupLeftovers();
}
