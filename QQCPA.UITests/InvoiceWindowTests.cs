using System;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using DevExpress.Xpf.Editors;
using Microsoft.EntityFrameworkCore;
using QQCPA.Controls;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Services;
using QQCPA.Views.FinanceManagement;
using Xunit;

namespace QQCPA.UITests;

/// <summary>
/// 发票编辑窗口回归：
///   · 银行账号/账户号/开户行各自占独立行（原来 RowDefinitions 不足，三行重叠）
///   · 选择项目后合同自动带出，合同字段只读，不再提供手动选合同按钮
/// </summary>
[Collection("QQCPA Backend")]
public sealed class InvoiceWindowTests
{
    public InvoiceWindowTests() => TestConfigBootstrap.Ensure();

    [Fact(DisplayName = "TC-INVOICE-01 银行账号/账户号/开户行各自独立成行")]
    public void TC_INVOICE_01_BankAndAccountRows_AreDistinct()
    {
        var result = RunOnSta(() =>
        {
            var wnd = new InvoiceWindow(moduleCode: BackendSession.InvoiceModuleId);
            try
            {
                var openBank = Find<TextEdit>(wnd, "TxtOpenBank");
                var bankNumber = Find<TextEdit>(wnd, "TxtBankNumber");
                var accountNumber = Find<TextEdit>(wnd, "TxtAccountNumber");
                var grid = (Grid)bankNumber.Parent;
                return (RowCount: grid.RowDefinitions.Count,
                        OpenBank: Grid.GetRow(openBank),
                        Bank: Grid.GetRow(bankNumber),
                        Account: Grid.GetRow(accountNumber));
            }
            finally { wnd.Close(); }
        });

        Assert.True(result.RowCount >= 21, $"表单应有至少 21 行，实际 {result.RowCount}");
        Assert.True(result.OpenBank < result.RowCount, $"开户行行号越界：{result.OpenBank}");
        Assert.True(result.Bank < result.RowCount, $"银行账号行号越界：{result.Bank}");
        Assert.True(result.Account < result.RowCount, $"账户号行号越界：{result.Account}");
        Assert.Equal(3, new[] { result.OpenBank, result.Bank, result.Account }.Distinct().Count());
    }

    [Fact(DisplayName = "TC-INVOICE-02 选择项目后合同自动带出且只读")]
    public void TC_INVOICE_02_SelectProject_FillsContractReadOnly()
    {
        var option = PickProjectWithContract();

        var result = RunOnSta(() =>
        {
            var wnd = new InvoiceWindow(moduleCode: BackendSession.InvoiceModuleId);
            try
            {
                var project = Find<DevExpress.Xpf.Grid.LookUp.LookUpEdit>(wnd, "CmbProject");
                var contract = Find<TextEdit>(wnd, "TxtContractName");
                var title = Find<TextEdit>(wnd, "TxtTitle");

                project.EditValue = option.ProjectId;

                return (ContractText: contract.Text,
                        TitleText: title.Text,
                        ContractReadOnly: contract.IsReadOnly,
                        ManualContractButtonPresent: wnd.FindName("BtnSelectContract") != null);
            }
            finally { wnd.Close(); }
        });

        Assert.Equal(option.ContractName, result.ContractText);
        Assert.Equal(option.Name, result.TitleText);
        Assert.True(result.ContractReadOnly, "合同字段应为只读，由项目自动带出");
        Assert.False(result.ManualContractButtonPresent, "不应再提供手动选择合同按钮");
    }

    [Fact(DisplayName = "TC-INVOICE-03 开票人员为可输入搜索的 LookUpEdit")]
    public void TC_INVOICE_03_InvoicingUser_IsSearchableLookUpEdit()
    {
        var user = PickUser();

        var result = RunOnSta(() =>
        {
            var wnd = new InvoiceWindow(moduleCode: BackendSession.InvoiceModuleId);
            try
            {
                var lookup = Find<DevExpress.Xpf.Grid.LookUp.LookUpEdit>(wnd, "CmbInvoicingUser");
                lookup.EditValue = user.UserId;
                return (Text: lookup.Text,
                        EditValue: lookup.EditValue,
                        IsTextEditable: lookup.IsTextEditable,
                        IncrementalFiltering: lookup.IncrementalFiltering,
                        FilterCondition: lookup.FilterCondition.ToString());
            }
            finally { wnd.Close(); }
        });

        Assert.Equal(user.Name, result.Text);
        Assert.Equal(user.UserId, Assert.IsType<int>(result.EditValue));
        Assert.True(result.IsTextEditable, "开票人员应允许输入搜索");
        Assert.True(result.IncrementalFiltering, "开票人员应启用增量过滤");
        Assert.Equal("Contains", result.FilterCondition);
    }

    [Fact(DisplayName = "TC-INVOICE-04 状态下拉来自发票状态字典且新增默认发票申请")]
    public void TC_INVOICE_04_StatusCombo_UsesInvoiceStateDictionary()
    {
        var result = RunOnSta(() =>
        {
            var wnd = new InvoiceWindow(moduleCode: BackendSession.InvoiceModuleId);
            try
            {
                var status = Find<ComboBoxEdit>(wnd, "CmbStatus");
                var items = ((System.Collections.IEnumerable)status.ItemsSource)
                    .Cast<SysDictionary>().ToList();
                return (Ids: items.Select(s => s.DictionaryId).ToArray(),
                        Selected: status.SelectedItem as SysDictionary);
            }
            finally { wnd.Close(); }
        });

        // 276 = 已冲销（发票冲销功能新增的 Fina_InvoiceState 字典项）。
        Assert.Equal(new short[] { 249, 250, 251, 252, 263, 276 }, result.Ids);
        Assert.NotNull(result.Selected);
        Assert.Equal(InvoiceStatusService.Apply, result.Selected!.DictionaryId);
    }

    [Fact(DisplayName = "TC-INVOICE-05 流程进度区：无记录折叠、有记录显示全部节点")]
    public void TC_INVOICE_05_FlowProgress_Visibility()
    {
        BackendSession.LoginAsTestUser();
        Session.CurrentModuleId = BackendSession.InvoiceModuleId;

        var noFlowId = CreateInvoiceWithFlow(withFlow: false);
        var withFlowId = CreateInvoiceWithFlow(withFlow: true);

        try
        {
            var result = RunOnSta(() =>
            {
                using var db = new SageLightDbContext();
                var noFlow = db.FinaInvoices.AsNoTracking().First(i => i.InvoiceId == noFlowId);
                var withFlow = db.FinaInvoices.AsNoTracking().First(i => i.InvoiceId == withFlowId);
                var templateCount = db.FlowNodes.Count(n => n.FlowId == InvoiceFlowId(db));

                var w1 = new InvoiceWindow(noFlow, BackendSession.InvoiceModuleId);
                var w2 = new InvoiceWindow(withFlow, BackendSession.InvoiceModuleId);
                try
                {
                    var p1 = Find<FlowProgressView>(w1, "InvoiceFlowProgress");
                    var p2 = Find<FlowProgressView>(w2, "InvoiceFlowProgress");
                    var count = p2.ItemsSource?.Cast<object>().Count() ?? 0;
                    return (NoFlow: p1.Visibility, WithFlow: p2.Visibility,
                            Count: count, Expected: templateCount);
                }
                finally { w1.Close(); w2.Close(); }
            });

            Assert.Equal(Visibility.Collapsed, result.NoFlow);
            Assert.Equal(Visibility.Visible, result.WithFlow);
            Assert.Equal(result.Expected, result.Count);
        }
        finally
        {
            DeleteInvoices(noFlowId, withFlowId);
        }
    }

    [Fact(DisplayName = "TC-INVOICE-06 启动/流转按钮按流程状态显示")]
    public void TC_INVOICE_06_FlowButtonsVisibility()
    {
        BackendSession.LoginAsTestUser();
        Session.CurrentModuleId = BackendSession.InvoiceModuleId;
        var userId = Session.CurrentUser!.UserId;

        var startableId = CreateInvoiceWithFlow(
            withFlow: false, status: InvoiceStatusService.Apply);
        var inFlowId = CreateInvoiceWithFlow(
            withFlow: true, status: 250, toDoUser: userId.ToString());

        try
        {
            var result = RunOnSta(() =>
            {
                using var db = new SageLightDbContext();
                var startable = db.FinaInvoices.AsNoTracking().First(i => i.InvoiceId == startableId);
                var inFlow = db.FinaInvoices.AsNoTracking().First(i => i.InvoiceId == inFlowId);

                var w1 = new InvoiceWindow(startable, BackendSession.InvoiceModuleId);
                var w2 = new InvoiceWindow(inFlow, BackendSession.InvoiceModuleId);
                try
                {
                    return (
                        Start1: ((FrameworkElement)w1.FindName("BtnStartFlow")).Visibility,
                        Goto1: ((FrameworkElement)w1.FindName("BtnGotoFlow")).Visibility,
                        Start2: ((FrameworkElement)w2.FindName("BtnStartFlow")).Visibility,
                        Goto2: ((FrameworkElement)w2.FindName("BtnGotoFlow")).Visibility);
                }
                finally { w1.Close(); w2.Close(); }
            });

            Assert.Equal(Visibility.Visible, result.Start1);
            Assert.Equal(Visibility.Collapsed, result.Goto1);
            Assert.Equal(Visibility.Collapsed, result.Start2);
            Assert.Equal(Visibility.Visible, result.Goto2);
        }
        finally
        {
            DeleteInvoices(startableId, inFlowId);
        }
    }

    [Fact(DisplayName = "TC-INVOICE-07 开票金额不得超过所选项目应收合计")]
    public void TC_INVOICE_07_AmountExceedsProjectReceivable_Blocked()
    {
        BackendSession.LoginAsTestUser();
        Session.CurrentModuleId = BackendSession.InvoiceModuleId;

        // 独立夹具：自建合同+项目，项目应收只有本用例种子的一条 100 元，
        // 不受真实项目已有应收数据影响。
        var fixture = CreateContractProjectWithReceivable(100m);
        var option = new RealCollectionSplitService.ProjectOption
        {
            ProjectId = fixture.ProjectId,
            Name = fixture.ProjectName,
            ContractId = fixture.ContractId,
            ContractName = fixture.ContractName
        };

        var invoiceId = CreateDraftInvoice();
        try
        {
            var result = RunOnSta(() =>
            {
                FinaInvoice source;
                using (var db = new SageLightDbContext())
                {
                    source = db.FinaInvoices.AsNoTracking().First(i => i.InvoiceId == invoiceId);
                }

                var wnd = new InvoiceWindow(source, BackendSession.InvoiceModuleId);
                try
                {
                    // 进入编辑态
                    ((UIElement)wnd.FindName("BtnToolbarModify"))
                        .RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                    var project = Find<DevExpress.Xpf.Grid.LookUp.LookUpEdit>(wnd, "CmbProject");
                    var amount = Find<TextEdit>(wnd, "TxtAmount");
                    project.EditValue = option.ProjectId;

                    string? blockedText;
                    MessageBoxWatcher.DismissExisting();
                    using (var watcher = new MessageBoxWatcher())
                    {
                        amount.Text = "100.01";
                        ((UIElement)wnd.FindName("BtnToolbarSave"))
                            .RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                        blockedText = watcher.Text;
                    }

                    string? savedText;
                    MessageBoxWatcher.DismissExisting();
                    using (var watcher = new MessageBoxWatcher())
                    {
                        amount.Text = "90";
                        ((UIElement)wnd.FindName("BtnToolbarSave"))
                            .RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                        savedText = watcher.Text;
                    }

                    return (Blocked: blockedText, Saved: savedText,
                            InvoiceId: source.InvoiceId);
                }
                finally
                {
                    wnd.Close();
                }
            });

            Assert.Contains("不能超过项目应收金额", result.Blocked ?? "", StringComparison.Ordinal);
            Assert.Contains("保存成功", result.Saved ?? "", StringComparison.Ordinal);
            using var db2 = new SageLightDbContext();
            var row = db2.FinaInvoices.AsNoTracking().First(i => i.InvoiceId == result.InvoiceId);
            Assert.Equal(90m, row.Amount);
        }
        finally
        {
            DeleteInvoices(invoiceId);
            DeleteContractProjectFixture(fixture);
        }
    }

    private sealed record Fixture(
        int ContractId, string ContractName, int ProjectId, string ProjectName);

    /// <summary>创建带合同的测试项目，并种一条指定金额的应收记录。</summary>
    private static Fixture CreateContractProjectWithReceivable(decimal receivableAmount)
    {
        using var db = new SageLightDbContext();
        var inst = db.SysInstitutions.OrderBy(i => i.InstitutionId).First();
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var contract = new ContractBaseInfo
        {
            Name = "UITEST_INVAMT_C_" + stamp,
            ContractNumber = "IA-" + stamp,
            InstitutionId = inst.InstitutionId.ToString(),
            InstitutionName = inst.Name,
            Status = 0,
            CreateTime = DateTime.Now,
            CreateUserId = Session.CurrentUser?.UserId
        };
        db.ContractBaseInfos.Add(contract);
        db.SaveChanges();

        var project = new ProjBaseInfo
        {
            Name = "UITEST_INVAMT_P_" + stamp,
            InstitutionId = 1, ReferenceId = 1, Annual = "2026",
            ServiceTypeId = 5, CreateTime = DateTime.Now, Status = 90,
            ContractId = contract.ContractId
        };
        db.ProjBaseInfos.Add(project);
        db.SaveChanges();

        db.ContractReceiveables.Add(new ContractReceiveable
        {
            ContractId = contract.ContractId,
            ProjectId = project.ProjectId,
            Title = "[TEST-INV-AMT]",
            Amount = receivableAmount,
            CreateTime = DateTime.Now,
            CreateUserId = Session.CurrentUser?.UserId
        });
        db.SaveChanges();

        return new Fixture(contract.ContractId, contract.Name, project.ProjectId, project.Name);
    }

    private static void DeleteContractProjectFixture(Fixture fixture)
    {
        using var db = new SageLightDbContext();
        db.ContractReceiveables.RemoveRange(
            db.ContractReceiveables.Where(r => r.ProjectId == fixture.ProjectId
                                               && r.Title == "[TEST-INV-AMT]"));
        var project = db.ProjBaseInfos.Find(fixture.ProjectId);
        if (project != null) db.ProjBaseInfos.Remove(project);
        var contract = db.ContractBaseInfos.Find(fixture.ContractId);
        if (contract != null) db.ContractBaseInfos.Remove(contract);
        db.SaveChanges();
    }

    /// <summary>插入一条草稿发票（无流程记录），返回 InvoiceId；由调用方负责删除。</summary>
    private static int CreateDraftInvoice()
    {
        using var db = new SageLightDbContext();
        var invoice = new FinaInvoice
        {
            Title = "[TEST-INV-AMT]" + Guid.NewGuid().ToString("N")[..8],
            CreateTime = DateTime.Now,
            CreateUserId = Session.CurrentUser?.UserId,
            Status = InvoiceStatusService.Apply,
            TransationGuid = Guid.NewGuid().ToString().ToUpperInvariant()
        };
        db.FinaInvoices.Add(invoice);
        db.SaveChanges();
        return invoice.InvoiceId;
    }

    private static int InvoiceFlowId(SageLightDbContext db)
        => db.FlowBaseInfos.AsNoTracking()
            .First(f => f.FormType.ModuleId == WorkflowConfigService.InvoiceModuleId)
            .FlowId;

    private static int CreateInvoiceWithFlow(
        bool withFlow, short status = InvoiceStatusService.Apply, string? toDoUser = null)
    {
        using var db = new SageLightDbContext();
        var user = Session.CurrentUser;
        var flowId = InvoiceFlowId(db);
        var startNodeId = db.FlowNodes.AsNoTracking()
            .First(n => n.FlowId == flowId && n.IsStartNode).NodeId;

        var guid = Guid.NewGuid().ToString().ToUpperInvariant();
        var invoice = new FinaInvoice
        {
            Title = "[TEST-FLOW]" + guid.Substring(0, 8),
            CreateTime = DateTime.Now,
            CreateUserId = user?.UserId,
            TransationGuid = guid,
            Status = status
        };
        db.FinaInvoices.Add(invoice);
        db.SaveChanges();

        if (withFlow)
        {
            db.FlowDealTransations.Add(new FlowDealTransation
            {
                TransationGuid = guid,
                FlowId = flowId,
                NodeId = startNodeId,
                IsCurrentDeal = true,
                DealFlag = 0,
                DealUser = "",
                ToDoUser = toDoUser ?? "",
                CreateTime = DateTime.Now,
                CreateUserId = user?.UserId
            });
            db.SaveChanges();
        }

        return invoice.InvoiceId;
    }

    private static void DeleteInvoices(params int[] invoiceIds)
    {
        using var db = new SageLightDbContext();
        var invoices = db.FinaInvoices.Where(i => invoiceIds.Contains(i.InvoiceId)).ToList();
        var guids = invoices.Select(i => i.TransationGuid).ToList();
        db.FlowDealTransations.RemoveRange(
            db.FlowDealTransations.Where(t => guids.Contains(t.TransationGuid)));
        db.FinaInvoices.RemoveRange(invoices);
        db.SaveChanges();
    }

    private static SysUser PickUser()
    {
        using var db = new SageLightDbContext();
        return db.SysUsers.AsNoTracking()
            .Where(u => u.Name != null && u.Name != "")
            .OrderBy(u => u.UserId)
            .First();
    }

    private static RealCollectionSplitService.ProjectOption PickProjectWithContract()
    {
        using var db = new SageLightDbContext();
        var option = RealCollectionSplitService.GetProjectOptions(db)
            .FirstOrDefault(p => p.ContractId > 0 && !string.IsNullOrWhiteSpace(p.ContractName));
        Assert.NotNull(option);
        return option!;
    }

    private static T Find<T>(Window window, string name) where T : class
        => (window.FindName(name) as T)
           ?? throw new InvalidOperationException($"窗口 {window.GetType().Name} 里找不到控件 {name}");

    private static T RunOnSta<T>(Func<T> action)
    {
        T result = default!;
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try { result = action(); }
            catch (Exception ex) { error = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error != null)
            throw new InvalidOperationException("STA 线程执行失败：" + error.Message, error);
        return result;
    }
}
