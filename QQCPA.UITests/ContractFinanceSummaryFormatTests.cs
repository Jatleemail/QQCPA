using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows;
using DevExpress.Xpf.Editors.Settings;
using DevExpress.Xpf.Grid;
using QQCPA.Views.FinanceManagement;
using Xunit;

namespace QQCPA.UITests;

/// <summary>
/// 合同财务汇总页金额列显示格式回归：Mask="N2" 只有配合
/// MaskUseAsDisplayFormat=True 才会作用于非编辑态显示，否则 money 原始值显示 4 位小数。
/// </summary>
[Collection("QQCPA Backend")]
public sealed class ContractFinanceSummaryFormatTests
{
    private static readonly string[] AmountFields =
    {
        "AccountReceiveable", "HasAmount", "NotHasAmount", "RecivedBalanceAmount",
        "Payable", "HasPayable", "NotPayable", "PayableBalanceAmount",
        "Profit", "InvoiceAmount"
    };

    [Fact(DisplayName = "TC-FIN-SUM-01 金额列按两位小数显示")]
    public void TC_FIN_SUM_01_AmountColumns_DisplayTwoDecimals()
    {
        var problems = RunOnSta(() =>
        {
            var page = new ContractFinanceDataSummaryPage();
            var grid = (GridControl?)page.FindName("gridControl")
                       ?? throw new InvalidOperationException("找不到 gridControl");

            var bad = new List<string>();
            foreach (var column in grid.Columns.Where(c => AmountFields.Contains(c.FieldName)))
            {
                var settings = column.EditSettings as TextEditSettings;
                if (settings?.MaskUseAsDisplayFormat != true)
                {
                    bad.Add($"{column.FieldName}: Mask={settings?.Mask ?? "(none)"}, " +
                            $"MaskUseAsDisplayFormat={settings?.MaskUseAsDisplayFormat.ToString() ?? "(none)"}");
                }
            }
            return bad;
        });

        Assert.True(problems.Count == 0,
            "以下金额列未启用两位小数显示：" + Environment.NewLine + string.Join(Environment.NewLine, problems));
    }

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
