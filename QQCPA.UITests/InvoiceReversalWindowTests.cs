using System;
using System.Collections;
using System.Linq;
using System.Threading;
using DevExpress.Xpf.Editors;
using DevExpress.Xpf.Grid.LookUp;
using QQCPA.Data;
using QQCPA.Models;
using QQCPA.Services;
using QQCPA.Views.FinanceManagement;
using Xunit;

namespace QQCPA.UITests;

/// <summary>
/// 发票冲销窗口冒烟：
///   · 窗口构造不崩且项目下拉已装载
///   · 选择项目后发票下拉只含该合同下可冲销（251/正数/无在途冲销）的发票，
///     并自动带出正数冲销金额
/// 本机无法向 DevExpress 编辑器合成键盘输入，因此这里只做构造 + 绑定断言，
/// 项目→发票联动直接走服务 <see cref="InvoiceReversalService.ListReversibleInvoices"/>。
/// </summary>
[Collection("QQCPA App")]
public sealed class InvoiceReversalWindowTests : IDisposable
{
    private readonly int _contractId;
    private readonly int _projectId;
    private readonly int _invoiceId;
    private readonly int _userId;

    public InvoiceReversalWindowTests()
    {
        TestConfigBootstrap.Ensure();
        _userId = BackendSession.LoginAsTestUser().UserId;

        using var db = new SageLightDbContext();
        var inst = db.SysInstitutions.OrderBy(i => i.InstitutionId).First();
        var stamp = Guid.NewGuid().ToString("N")[..8];

        var contract = new ContractBaseInfo
        {
            Name = "UITEST_RW_C_" + stamp,
            ContractNumber = "RW-" + stamp,
            InstitutionId = inst.InstitutionId.ToString(),
            InstitutionName = inst.Name,
            Status = 0,
            CreateTime = DateTime.Now,
            CreateUserId = _userId
        };
        db.ContractBaseInfos.Add(contract);
        db.SaveChanges();
        _contractId = contract.ContractId;

        var project = new ProjBaseInfo
        {
            Name = "UITEST_RW_P_" + stamp,
            InstitutionId = 1,
            ReferenceId = 1,
            Annual = "2026",
            ServiceTypeId = 5,
            CreateTime = DateTime.Now,
            Status = 90,
            ContractId = _contractId
        };
        db.ProjBaseInfos.Add(project);
        db.SaveChanges();
        _projectId = project.ProjectId;

        var invoice = new FinaInvoice
        {
            Title = "UITEST_RW_INV_" + stamp,
            Amount = 321.00m,
            ContractId = _contractId,
            Status = InvoiceStatusService.Completed,
            CreateTime = DateTime.Now,
            CreateUserId = _userId
        };
        db.FinaInvoices.Add(invoice);
        db.SaveChanges();
        _invoiceId = invoice.InvoiceId;
    }

    [Fact(DisplayName = "TC-RW-01 冲销窗口构造不崩且项目下拉已装载")]
    public void TC_RW_01_Construct_Loads_ProjectOptions()
    {
        var count = RunOnSta(() =>
        {
            var wnd = new InvoiceReversalWindow(item: null, moduleCode: "004005");
            try
            {
                var project = Find<LookUpEdit>(wnd, "CmbProject");
                return project.ItemsSource is IEnumerable items
                    ? items.Cast<object>().Count()
                    : 0;
            }
            finally { wnd.Close(); }
        });

        Assert.True(count > 0, $"项目下拉应有数据，实际 {count}");
    }

    [Fact(DisplayName = "TC-RW-02 选择项目后发票下拉只含该合同可冲销发票并带出正数金额")]
    public void TC_RW_02_ProjectChange_Loads_ReversibleInvoices()
    {
        var result = RunOnSta(() =>
        {
            var wnd = new InvoiceReversalWindow(item: null, moduleCode: "004005");
            try
            {
                var project = Find<LookUpEdit>(wnd, "CmbProject");
                var invoice = Find<LookUpEdit>(wnd, "CmbInvoice");
                var amount = Find<TextEdit>(wnd, "TxtAmount");

                project.EditValue = _projectId;

                var ids = invoice.ItemsSource is IEnumerable items
                    ? items.Cast<FinaInvoice>().Select(i => i.InvoiceId).ToArray()
                    : Array.Empty<int>();

                invoice.EditValue = _invoiceId;
                var amountValue = decimal.TryParse(amount.Text, out var parsed) ? parsed : -1m;
                return (Ids: ids, Amount: amountValue);
            }
            finally { wnd.Close(); }
        });

        using var db = new SageLightDbContext();
        var serviceIds = InvoiceReversalService.ListReversibleInvoices(db, _contractId)
            .Select(i => i.InvoiceId).ToArray();

        Assert.Equal(new[] { _invoiceId }, serviceIds);
        Assert.Equal(serviceIds, result.Ids);
        Assert.Equal(321.00m, result.Amount);
    }

    public void Dispose()
    {
        using var db = new SageLightDbContext();
        var invoices = db.FinaInvoices.Where(i => i.ContractId == _contractId).ToList();
        var invoiceIds = invoices.Select(i => i.InvoiceId).ToList();
        db.FinaInvoiceReversals.RemoveRange(
            db.FinaInvoiceReversals.Where(r => r.ContractId == _contractId
                                               || invoiceIds.Contains(r.OriginalInvoiceId)));
        db.FinaInvoices.RemoveRange(invoices);
        var project = db.ProjBaseInfos.Find(_projectId);
        if (project != null) db.ProjBaseInfos.Remove(project);
        var contract = db.ContractBaseInfos.Find(_contractId);
        if (contract != null) db.ContractBaseInfos.Remove(contract);
        db.SaveChanges();
    }

    private static T Find<T>(System.Windows.Window window, string name) where T : class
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
