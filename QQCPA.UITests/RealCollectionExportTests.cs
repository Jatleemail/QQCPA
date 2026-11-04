using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using DevExpress.Xpf.Editors;
using OfficeOpenXml;
using QQCPA.Models;
using QQCPA.Views.FinanceManagement;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>
/// 实收列表导出（需求 2026-11-04）：点击「导出」把一个 xlsx 的
/// 「实收信息」「已收信息」两个 sheet 同时导出，各自沿用当前筛选条件。
/// </summary>
[Collection("QQCPA Backend")]
public sealed class RealCollectionExportTests
{
    private readonly ITestOutputHelper _out;

    public RealCollectionExportTests(ITestOutputHelper output) => _out = output;

    [Fact(DisplayName = "TC-RC-EXP-01 导出包含实收信息与已收信息两个 sheet")]
    public void ExportToWorkbook_WritesBothSheets()
    {
        var path = TempPath();
        try
        {
            RealCollectionListPage.ExportToWorkbook(
                path,
                new[]
                {
                    new RealCollectionListRow
                    {
                        RealCollectionId = 1,
                        Title = "实收A",
                        Amount = 1234.5m,
                        RealCollectionTime = new DateTime(2026, 3, 4),
                        InstitutionName = "机构A",
                        AccountInfo = "账户A",
                        SerialNumber = "SN001"
                    }
                },
                new[]
                {
                    new RealCollectionListPage.HasReceivedMergedRow
                    {
                        HasReceivedId = 10,
                        RealCollectionId = 1,
                        HasReceivedNumber = "HR001",
                        Title = "已收A",
                        Amount = 100.5m,
                        ContractName = "合同A",
                        ProjectName = "项目A",
                        BeginTime = new DateTime(2026, 1, 1),
                        EndTime = new DateTime(2026, 6, 30),
                        Description = "说明A",
                        RealCollectionTitle = "实收A",
                        RealCollectionAmount = 1234.5m,
                        RealCollectionTime = new DateTime(2026, 3, 4),
                        InstitutionName = "机构A",
                        AccountInfo = "账户A",
                        SerialNumber = "SN001"
                    }
                });

            ExcelPackage.LicenseContext = LicenseContext.NonCommercial;
            using var pkg = new ExcelPackage(new FileInfo(path));
            var names = pkg.Workbook.Worksheets.Select(s => s.Name).ToList();
            _out.WriteLine($"sheet：{string.Join(" | ", names)}");

            Assert.Equal(2, pkg.Workbook.Worksheets.Count);
            var real = pkg.Workbook.Worksheets["实收信息"];
            var received = pkg.Workbook.Worksheets["已收信息"];
            Assert.NotNull(real);
            Assert.NotNull(received);

            Assert.Equal(new[] { "实收内容", "实收金额", "收款日期", "收款机构", "收款账户", "流水号" },
                ReadHeaders(real, 6));
            Assert.Equal("实收A", real.Cells[2, 1].Text);
            Assert.Equal(1234.5m, Convert.ToDecimal(real.Cells[2, 2].Value));
            Assert.Equal("2026-03-04", real.Cells[2, 3].Text);

            Assert.Equal(new[]
                {
                    "编号", "已收内容", "已收金额", "合同", "项目", "开始时间", "结束时间",
                    "说明", "实收内容", "实收金额", "收款日期", "收款机构", "收款账户", "流水号"
                },
                ReadHeaders(received, 14));
            Assert.Equal("HR001", received.Cells[2, 1].Text);
            Assert.Equal("已收A", received.Cells[2, 2].Text);
            Assert.Equal("合同A", received.Cells[2, 4].Text);
            Assert.Equal("2026-01-01", received.Cells[2, 6].Text);
            Assert.Equal("2026-03-04", received.Cells[2, 11].Text);
        }
        finally { File.Delete(path); }
    }

    [Fact(DisplayName = "TC-RC-EXP-02 无数据时仍生成两个带表头的 sheet")]
    public void ExportToWorkbook_NoRows_StillWritesHeaders()
    {
        var path = TempPath();
        try
        {
            RealCollectionListPage.ExportToWorkbook(
                path,
                Array.Empty<RealCollectionListRow>(),
                Array.Empty<RealCollectionListPage.HasReceivedMergedRow>());

            ExcelPackage.LicenseContext = LicenseContext.NonCommercial;
            using var pkg = new ExcelPackage(new FileInfo(path));
            var real = pkg.Workbook.Worksheets["实收信息"];
            var received = pkg.Workbook.Worksheets["已收信息"];
            Assert.NotNull(real);
            Assert.NotNull(received);
            Assert.Equal("实收内容", real.Cells[1, 1].Text);
            Assert.Equal("编号", received.Cells[1, 1].Text);
            Assert.Null(real.Cells[2, 1].Value);
            Assert.Null(received.Cells[2, 1].Value);
        }
        finally { File.Delete(path); }
    }

    [Fact(DisplayName = "TC-RC-EXP-03 导出按钮按当前筛选同时产出两个 sheet")]
    public void ExportCurrentResults_UsesCurrentFilters_AndWritesBothSheets()
    {
        TestConfigBootstrap.Ensure();
        var path = TempPath();
        try
        {
            var observed = RunOnSta(() =>
            {
                var page = new RealCollectionListPage();
                // 必然无结果的流水号，保证两路查询都只返回空集，测试不受库内数据量影响。
                ((TextEdit)page.FindName("TxtSerial")).EditValue =
                    "__NO_SUCH_SERIAL__" + Guid.NewGuid().ToString("N");

                var window = new Window { Width = 1600, Height = 900, ShowActivated = false, Content = page };
                window.Show();
                try
                {
                    page.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                    page.ExportCurrentResults(path);
                }
                finally { window.Close(); }

                ExcelPackage.LicenseContext = LicenseContext.NonCommercial;
                using var pkg = new ExcelPackage(new FileInfo(path));
                return (sheets: pkg.Workbook.Worksheets.Select(s => s.Name).ToList(),
                        realLastRow: pkg.Workbook.Worksheets["实收信息"].Dimension?.End.Row ?? 0,
                        receivedLastRow: pkg.Workbook.Worksheets["已收信息"].Dimension?.End.Row ?? 0);
            });

            _out.WriteLine($"sheet={string.Join("|", observed.sheets)}；" +
                           $"实收末行={observed.realLastRow}；已收末行={observed.receivedLastRow}");
            Assert.Equal(new[] { "实收信息", "已收信息" }, observed.sheets);
            Assert.Equal(1, observed.realLastRow);       // 仅表头
            Assert.Equal(1, observed.receivedLastRow);   // 仅表头
        }
        finally { File.Delete(path); }
    }

    #region 测试脚手架

    private static string TempPath() =>
        Path.Combine(Path.GetTempPath(), $"qqcpa_rc_export_{Guid.NewGuid():N}.xlsx");

    private static string[] ReadHeaders(ExcelWorksheet sheet, int count) =>
        Enumerable.Range(1, count).Select(c => sheet.Cells[1, c].Text).ToArray();

    private static T RunOnSta<T>(Func<T> action)
    {
        T result = default!;
        Exception? error = null;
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
        if (!done.Wait(TimeSpan.FromSeconds(180)))
            throw new TimeoutException("STA 线程未在 180 秒内完成");
        if (error is not null) throw new InvalidOperationException("STA 动作抛出", error);
        return result;
    }

    #endregion
}
