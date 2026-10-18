using System;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using DevExpress.Xpf.Editors;
using QQCPA.Data;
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
