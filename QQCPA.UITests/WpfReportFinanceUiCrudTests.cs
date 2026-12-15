using System;
using System.Collections;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using DevExpress.Xpf.Editors;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Services;
using QQCPA.Views.FinanceManagement;
using QQCPA.Views.ProjectManagement;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>
/// 项目报告 / 发票 / 发票冲销 的窗口级界面 CRUD（STA 直测）：真实窗口 + 真实控件 +
/// 真实保存/删除按钮处理器；测试数据前缀 UITEST_UI_FIN_，结束清理。
/// </summary>
[Collection("QQCPA Backend")]
public sealed class WpfReportFinanceUiCrudTests : IDisposable
{
    private const string Prefix = "UITEST_UI_FIN_";
    private readonly ITestOutputHelper _out;
    private readonly int _userId;

    public WpfReportFinanceUiCrudTests(ITestOutputHelper output)
    {
        _out = output;
        TestConfigBootstrap.Ensure();
        _userId = BackendSession.LoginAsTestUser().UserId;
        CleanupLeftovers();
    }

    [Fact(DisplayName = "TC-UI-RPT-01 项目报告窗口界面新增与修改")]
    public void ProjectReportWindow_CreateAndEdit()
    {
        int projectId, reportId = 0;
        using (var db = new SageLightDbContext())
        {
            var project = new ProjBaseInfo
            {
                Name = Prefix + "报告_" + Guid.NewGuid().ToString("N")[..8],
                InstitutionId = 1,
                ReferenceId = 1,
                Annual = "2026",
                ServiceTypeId = 5,
                CreateTime = DateTime.Now,
                Status = 90,
                CreateUserId = _userId
            };
            db.ProjBaseInfos.Add(project);
            db.SaveChanges();
            projectId = project.ProjectId;
        }
        try
        {
            // 新增
            using (var closer = new UiAutoDialogCloser())
            {
                FlowWindowTestKit.RunOnSta(() =>
                {
                    var win = new ProjectReportWindow();
                    win.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
                    try
                    {
                        win.SelectProjectForTest(projectId);
                        ((TextEdit)win.FindName("ReportTakenPersonTextBox")).Text = "UI新增";
                        Click(win, "SaveButton");
                        PumpUntil(() => closer.Texts.Any(t => t.Contains("保存成功")), TimeSpan.FromSeconds(20));
                    }
                    finally { try { win.Close(); } catch { } }
                });
                Assert.Contains(closer.Texts, t => t.Contains("保存成功"));
            }
            using (var db = new SageLightDbContext())
            {
                var report = db.ProjReportInfos.AsNoTracking()
                    .Where(r => r.ProjectId == projectId).OrderByDescending(r => r.ReportId).FirstOrDefault();
                Assert.NotNull(report);
                Assert.Equal("UI新增", report!.TakenPerson);
                reportId = report.ReportId;
            }
            _out.WriteLine($"界面新增报告 ReportID={reportId}");

            // 修改
            using (var closer = new UiAutoDialogCloser())
            {
                FlowWindowTestKit.RunOnSta(() =>
                {
                    var win = new ProjectReportWindow(reportId);
                    win.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
                    try
                    {
                        ((TextEdit)win.FindName("ReportTakenPersonTextBox")).Text = "UI修改";
                        Click(win, "SaveButton");
                        PumpUntil(() => closer.Texts.Any(t => t.Contains("保存成功")), TimeSpan.FromSeconds(20));
                    }
                    finally { try { win.Close(); } catch { } }
                });
                Assert.Contains(closer.Texts, t => t.Contains("保存成功"));
            }
            using (var db = new SageLightDbContext())
            {
                Assert.Equal("UI修改",
                    db.ProjReportInfos.AsNoTracking().Single(r => r.ReportId == reportId).TakenPerson);
            }
            _out.WriteLine($"界面修改报告 ReportID={reportId} TakenPerson→UI修改");

            // 删除：项目窗口报告页签 → 删除报告 → 确认（是）
            using (var closer = new UiAutoDialogCloser())
            {
                FlowWindowTestKit.RunOnSta(() =>
                {
                    using var db = new SageLightDbContext();
                    var project = db.ProjBaseInfos.AsNoTracking().Single(p => p.ProjectId == projectId);
                    var win = new ProjectWindow(project);
                    win.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
                    try
                    {
                        var grid = (DevExpress.Xpf.Grid.GridControl)win.FindName("ReportGrid");
                        var rows = (System.Collections.IList)grid.ItemsSource;
                        var idx = rows.Cast<object>().ToList().FindIndex(r =>
                            (int?)r.GetType().GetProperty("ReportId")?.GetValue(r) == reportId);
                        Assert.True(idx >= 0, "报告行未加载到项目窗口");
                        ((DevExpress.Xpf.Grid.TableView)win.FindName("ReportGridView"))
                            .FocusedRowHandle = idx;
                        win.UpdateLayout();
                        Click(win, "DeleteReportBtn");
                        PumpUntil(() => closer.Texts.Any(t => t.Contains("确认删除")), TimeSpan.FromSeconds(10));
                        win.UpdateLayout();
                    }
                    finally { try { win.Close(); } catch { } }
                });
            }
            using (var db = new SageLightDbContext())
            {
                Assert.Null(db.ProjReportInfos.AsNoTracking().SingleOrDefault(r => r.ReportId == reportId));
            }
            _out.WriteLine($"界面删除报告 ReportID={reportId} ✓");
            reportId = 0;
        }
        finally { CleanupReport(projectId, reportId); }
    }

    [Fact(DisplayName = "TC-UI-INV-01 发票窗口界面修改与删除")]
    public void InvoiceWindow_EditAndDelete()
    {
        int contractId;
        using (var db = new SageLightDbContext())
        {
            var contract = NewContract(db, "发票");
            contractId = contract.ContractId;
        }
        int invoiceId;
        using (var db = new SageLightDbContext())
        {
            var invoice = new FinaInvoice
            {
                Title = Prefix + "发票_" + Guid.NewGuid().ToString("N")[..8],
                Amount = 100m,
                CustomerId = 131,
                InstitutionId = 1,
                ContractId = contractId,
                Status = 249,
                TransationGuid = Guid.NewGuid().ToString().ToUpperInvariant(),
                CreateTime = DateTime.Now,
                CreateUserId = _userId
            };
            db.FinaInvoices.Add(invoice);
            db.SaveChanges();
            invoiceId = invoice.InvoiceId;
        }
        try
        {
            var newTitle = Prefix + "发票改_" + Guid.NewGuid().ToString("N")[..6];
            // 修改
            using (var closer = new UiAutoDialogCloser())
            {
                FlowWindowTestKit.RunOnSta(() =>
                {
                    using var db = new SageLightDbContext();
                    var entity = db.FinaInvoices.AsNoTracking().Single(i => i.InvoiceId == invoiceId);
                    var win = new InvoiceWindow(entity, BackendSession.InvoiceModuleId);
                    try
                    {
                        Click(win, "BtnToolbarModify");
                        ((TextEdit)win.FindName("TxtTitle")).Text = newTitle;
                        Click(win, "BtnToolbarSave");
                        PumpUntil(() => closer.Texts.Any(t => t.Contains("保存成功")), TimeSpan.FromSeconds(10));
                    }
                    finally { try { win.Close(); } catch { } }
                });
            }
            using (var db = new SageLightDbContext())
            {
                Assert.Equal(newTitle, db.FinaInvoices.AsNoTracking().Single(i => i.InvoiceId == invoiceId).Title);
            }
            _out.WriteLine($"界面修改发票 InvoiceID={invoiceId}");

            // 删除
            using (var closer = new UiAutoDialogCloser())
            {
                FlowWindowTestKit.RunOnSta(() =>
                {
                    using var db = new SageLightDbContext();
                    var entity = db.FinaInvoices.AsNoTracking().Single(i => i.InvoiceId == invoiceId);
                    var win = new InvoiceWindow(entity, BackendSession.InvoiceModuleId);
                    try
                    {
                        Click(win, "BtnToolbarDelete");
                        PumpUntil(() => closer.Texts.Any(t => t.Contains("删除成功")), TimeSpan.FromSeconds(10));
                    }
                    finally { try { win.Close(); } catch { } }
                });
            }
            using (var db = new SageLightDbContext())
            {
                Assert.Null(db.FinaInvoices.AsNoTracking().SingleOrDefault(i => i.InvoiceId == invoiceId));
            }
            _out.WriteLine($"界面删除发票 InvoiceID={invoiceId} ✓");
        }
        finally { CleanupContract(contractId); }
    }

    [Fact(DisplayName = "TC-UI-REV-01 发票冲销窗口界面修改与删除")]
    public void ReversalWindow_EditAndDelete()
    {
        int contractId, originalInvoiceId, reversalId, projectId;
        using (var db = new SageLightDbContext())
        {
            var contract = NewContract(db, "冲销");
            contractId = contract.ContractId;
            var project = new ProjBaseInfo
            {
                Name = Prefix + "冲销项目_" + Guid.NewGuid().ToString("N")[..8],
                InstitutionId = 1,
                ReferenceId = 1,
                Annual = "2026",
                ServiceTypeId = 5,
                ContractId = contractId,
                Status = 90,
                CreateTime = DateTime.Now,
                CreateUserId = _userId
            };
            db.ProjBaseInfos.Add(project);
            db.SaveChanges();
            projectId = project.ProjectId;
            var invoice = new FinaInvoice
            {
                Title = Prefix + "原票_" + Guid.NewGuid().ToString("N")[..8],
                Amount = 321m,
                CustomerId = 131,
                InstitutionId = 1,
                ContractId = contractId,
                Status = InvoiceStatusService.Completed,
                CreateTime = DateTime.Now,
                CreateUserId = _userId
            };
            db.FinaInvoices.Add(invoice);
            db.SaveChanges();
            originalInvoiceId = invoice.InvoiceId;

            var reversal = new FinaInvoiceReversal
            {
                Title = Prefix + "冲销_" + Guid.NewGuid().ToString("N")[..8],
                OriginalInvoiceId = originalInvoiceId,
                ContractId = contractId,
                Amount = 321m,
                Reason = "测试原因",
                TransationGuid = Guid.NewGuid().ToString().ToUpperInvariant(),
                Status = InvoiceStatusService.Apply,
                CreateTime = DateTime.Now,
                CreateUserId = _userId
            };
            db.FinaInvoiceReversals.Add(reversal);
            db.SaveChanges();
            reversalId = reversal.ReversalId;
        }
        try
        {
            var newTitle = Prefix + "冲销改_" + Guid.NewGuid().ToString("N")[..6];
            using (var closer = new UiAutoDialogCloser())
            {
                FlowWindowTestKit.RunOnSta(() =>
                {
                    using var db = new SageLightDbContext();
                    var entity = db.FinaInvoiceReversals.AsNoTracking().Single(r => r.ReversalId == reversalId);
                    var win = new InvoiceReversalWindow(entity, "004005");
                    try
                    {
                        Click(win, "BtnToolbarModify");
                        ((TextEdit)win.FindName("TxtTitle")).Text = newTitle;
                        Click(win, "BtnToolbarSave");
                        PumpUntil(() => closer.Texts.Any(t => t.Contains("保存成功")), TimeSpan.FromSeconds(10));
                    }
                    finally { try { win.Close(); } catch { } }
                });
                Assert.Contains(closer.Texts, t => t.Contains("保存成功"));
            }
            using (var db = new SageLightDbContext())
            {
                Assert.Equal(newTitle,
                    db.FinaInvoiceReversals.AsNoTracking().Single(r => r.ReversalId == reversalId).Title);
            }
            _out.WriteLine($"界面修改冲销 ReversalID={reversalId}");

            using (var closer = new UiAutoDialogCloser())
            {
                FlowWindowTestKit.RunOnSta(() =>
                {
                    using var db = new SageLightDbContext();
                    var entity = db.FinaInvoiceReversals.AsNoTracking().Single(r => r.ReversalId == reversalId);
                    var win = new InvoiceReversalWindow(entity, "004005");
                    try
                    {
                        Click(win, "BtnToolbarDelete");
                        PumpUntil(() => closer.Texts.Any(t => t.Contains("删除成功")), TimeSpan.FromSeconds(10));
                    }
                    finally { try { win.Close(); } catch { } }
                });
            }
            using (var db = new SageLightDbContext())
            {
                Assert.Null(db.FinaInvoiceReversals.AsNoTracking().SingleOrDefault(r => r.ReversalId == reversalId));
            }
            _out.WriteLine($"界面删除冲销 ReversalID={reversalId} ✓");
        }
        finally
        {
            using (var db = new SageLightDbContext())
            {
                var p = db.ProjBaseInfos.Find(projectId);
                if (p != null) db.ProjBaseInfos.Remove(p);
                db.SaveChanges();
            }
            CleanupContract(contractId);
        }
    }

    [Fact(DisplayName = "TC-UI-COL-01 收款窗口界面修改与删除")]
    public void CollectionWindow_EditAndDelete()
    {
        int contractId, projectId, collectionId;
        using (var db = new SageLightDbContext())
        {
            var contract = NewContract(db, "收款");
            contractId = contract.ContractId;
            var project = NewProject(db, contractId, "收款项目");
            projectId = project.ProjectId;
            ContractFinanceService.SaveReceiveable(new ContractReceiveable
            {
                ContractId = contractId,
                ProjectId = projectId,
                Title = Prefix + "应收",
                Amount = 100m
            }, _userId);
            var rc = new FinaRealCollection
            {
                Title = Prefix + "实收_" + Guid.NewGuid().ToString("N")[..8],
                Amount = 100m,
                RealCollectionTime = DateTime.Now,
                CreateTime = DateTime.Now,
                CreateUserId = _userId
            };
            db.FinaRealCollections.Add(rc);
            db.SaveChanges();
            collectionId = rc.RealCollectionId;
            RealCollectionSplitService.ApplyPendingDetails(db, collectionId,
                new System.Collections.Generic.List<FinaHasReceived>
                {
                    new()
                    {
                        Title = "已收明细",
                        ContractId = contractId,
                        ProjectId = projectId,
                        Amount = 100m
                    }
                }, DateTime.Now, _userId);
        }
        try
        {
            Session.CurrentModuleId = BackendSession.CollectionModuleId;
            var newTitle = Prefix + "实收改_" + Guid.NewGuid().ToString("N")[..6];
            using (var closer = new UiAutoDialogCloser())
            {
                FlowWindowTestKit.RunOnSta(() =>
                {
                    using var db = new SageLightDbContext();
                    var entity = db.FinaRealCollections.AsNoTracking().Single(r => r.RealCollectionId == collectionId);
                    var win = new RealCollectionInfoWindow(entity, BackendSession.CollectionModuleId);
                    try
                    {
                        Click(win, "BtnToolbarModify");
                        ((TextEdit)win.FindName("TxtTitle")).Text = newTitle;
                        Click(win, "BtnToolbarSave");
                        PumpUntil(() => closer.Texts.Any(t => t.Contains("保存成功")), TimeSpan.FromSeconds(10));
                    }
                    finally { try { win.Close(); } catch { } }
                });
                Assert.Contains(closer.Texts, t => t.Contains("保存成功"));
            }
            using (var db = new SageLightDbContext())
            {
                Assert.Equal(newTitle, db.FinaRealCollections.AsNoTracking()
                    .Single(r => r.RealCollectionId == collectionId).Title);
            }
            _out.WriteLine($"界面修改实收 RealCollectionID={collectionId}");

            using (var closer = new UiAutoDialogCloser())
            {
                FlowWindowTestKit.RunOnSta(() =>
                {
                    using var db = new SageLightDbContext();
                    var entity = db.FinaRealCollections.AsNoTracking().Single(r => r.RealCollectionId == collectionId);
                    var win = new RealCollectionInfoWindow(entity, BackendSession.CollectionModuleId);
                    try
                    {
                        Click(win, "BtnToolbarDelete");
                        PumpUntil(() => closer.Texts.Any(t => t.Contains("删除成功")), TimeSpan.FromSeconds(10));
                    }
                    finally { try { win.Close(); } catch { } }
                });
                Assert.Contains(closer.Texts, t => t.Contains("删除成功"));
            }
            using (var db = new SageLightDbContext())
            {
                Assert.Null(db.FinaRealCollections.AsNoTracking()
                    .SingleOrDefault(r => r.RealCollectionId == collectionId));
            }
            _out.WriteLine($"界面删除实收 RealCollectionID={collectionId} ✓");
        }
        finally { CleanupFinance(contractId, projectId, collectionId, 0); }
    }

    [Fact(DisplayName = "TC-UI-PAY-01 付款窗口界面修改与删除")]
    public void PayableWindow_EditAndDelete()
    {
        int contractId, projectId, payableId;
        using (var db = new SageLightDbContext())
        {
            var contract = NewContract(db, "付款");
            contractId = contract.ContractId;
            var project = NewProject(db, contractId, "付款项目");
            projectId = project.ProjectId;
            ContractFinanceService.SavePayable(new ContractPayable
            {
                ContractId = contractId,
                ProjectId = projectId,
                Title = Prefix + "应付",
                Amount = 100m
            }, _userId);
            var rp = new FinaRealPayable
            {
                Title = Prefix + "实付_" + Guid.NewGuid().ToString("N")[..8],
                Amount = 100m,
                PayableTime = DateTime.Now,
                CreateTime = DateTime.Now,
                CreateUserId = _userId
            };
            db.FinaRealPayables.Add(rp);
            db.SaveChanges();
            payableId = rp.RealPayableId;
            RealPayableSplitService.ApplyPendingDetails(db, payableId,
                new System.Collections.Generic.List<FinaHasPayable>
                {
                    new()
                    {
                        Title = "已付明细",
                        ContractId = contractId,
                        ProjectId = projectId,
                        Amount = 100m
                    }
                }, DateTime.Now, _userId);
        }
        try
        {
            Session.CurrentModuleId = BackendSession.PayableModuleId;
            var newTitle = Prefix + "实付改_" + Guid.NewGuid().ToString("N")[..6];
            using (var closer = new UiAutoDialogCloser())
            {
                FlowWindowTestKit.RunOnSta(() =>
                {
                    using var db = new SageLightDbContext();
                    var entity = db.FinaRealPayables.AsNoTracking().Single(r => r.RealPayableId == payableId);
                    var win = new RealPayableWindow(entity, BackendSession.PayableModuleId);
                    try
                    {
                        Click(win, "BtnToolbarModify");
                        ((TextEdit)win.FindName("TxtTitle")).Text = newTitle;
                        Click(win, "BtnToolbarSave");
                        PumpUntil(() => closer.Texts.Any(t => t.Contains("保存成功")), TimeSpan.FromSeconds(10));
                    }
                    finally { try { win.Close(); } catch { } }
                });
                Assert.Contains(closer.Texts, t => t.Contains("保存成功"));
            }
            using (var db = new SageLightDbContext())
            {
                Assert.Equal(newTitle, db.FinaRealPayables.AsNoTracking()
                    .Single(r => r.RealPayableId == payableId).Title);
            }
            _out.WriteLine($"界面修改实付 RealPayableID={payableId}");

            using (var closer = new UiAutoDialogCloser())
            {
                FlowWindowTestKit.RunOnSta(() =>
                {
                    using var db = new SageLightDbContext();
                    var entity = db.FinaRealPayables.AsNoTracking().Single(r => r.RealPayableId == payableId);
                    var win = new RealPayableWindow(entity, BackendSession.PayableModuleId);
                    try
                    {
                        Click(win, "BtnToolbarDelete");
                        PumpUntil(() => closer.Texts.Any(t => t.Contains("删除成功")), TimeSpan.FromSeconds(10));
                    }
                    finally { try { win.Close(); } catch { } }
                });
                Assert.Contains(closer.Texts, t => t.Contains("删除成功"));
            }
            using (var db = new SageLightDbContext())
            {
                Assert.Null(db.FinaRealPayables.AsNoTracking()
                    .SingleOrDefault(r => r.RealPayableId == payableId));
            }
            _out.WriteLine($"界面删除实付 RealPayableID={payableId} ✓");
        }
        finally { CleanupFinance(contractId, projectId, 0, payableId); }
    }

    private static ProjBaseInfo NewProject(SageLightDbContext db, int contractId, string tag)
    {
        var project = new ProjBaseInfo
        {
            Name = Prefix + tag + "_" + Guid.NewGuid().ToString("N")[..8],
            InstitutionId = 1,
            ReferenceId = 1,
            Annual = "2026",
            ServiceTypeId = 5,
            ContractId = contractId,
            Status = 90,
            CreateTime = DateTime.Now,
            CreateUserId = db.SysUsers.Select(u => u.UserId).First()
        };
        db.ProjBaseInfos.Add(project);
        db.SaveChanges();
        return project;
    }

    private static void CleanupFinance(int contractId, int projectId, int collectionId, int payableId)
    {
        using var db = new SageLightDbContext();
        if (collectionId > 0)
        {
            db.FinaHasReceiveds.RemoveRange(db.FinaHasReceiveds
                .Where(h => h.RealCollectionId == collectionId));
            var rc = db.FinaRealCollections.Find(collectionId);
            if (rc != null) db.FinaRealCollections.Remove(rc);
        }
        if (payableId > 0)
        {
            db.FinaHasPayables.RemoveRange(db.FinaHasPayables
                .Where(h => h.RealPayableId == payableId));
            var rp = db.FinaRealPayables.Find(payableId);
            if (rp != null) db.FinaRealPayables.Remove(rp);
        }
        db.ContractReceiveables.RemoveRange(db.ContractReceiveables.Where(r => r.ContractId == contractId));
        db.ContractPayables.RemoveRange(db.ContractPayables.Where(p => p.ContractId == contractId));
        var p = db.ProjBaseInfos.Find(projectId);
        if (p != null) db.ProjBaseInfos.Remove(p);
        var c = db.ContractBaseInfos.Find(contractId);
        if (c != null) db.ContractBaseInfos.Remove(c);
        db.SaveChanges();
    }

    private static ContractBaseInfo NewContract(SageLightDbContext db, string tag)
    {
        var contract = new ContractBaseInfo
        {
            Name = Prefix + tag + "_" + Guid.NewGuid().ToString("N")[..8],
            ContractNumber = "UIFIN-" + Guid.NewGuid().ToString("N")[..8],
            InstitutionId = "1",
            Status = 0,
            CreateTime = DateTime.Now,
            CreateUserId = db.SysUsers.Select(u => u.UserId).First()
        };
        db.ContractBaseInfos.Add(contract);
        db.SaveChanges();
        return contract;
    }

    private static void Click(Window win, string buttonName)
    {
        var btn = win.FindName(buttonName) as UIElement;
        Assert.NotNull(btn);
        try { btn!.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); }
        catch (InvalidOperationException) { /* 非模态窗口设置 DialogResult 抛异常；DB 已写入 */ }
    }

    private static void PumpUntil(Func<bool> condition, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            if (condition()) return;
            var frame = new DispatcherFrame();
            Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background,
                new Action(() => frame.Continue = false));
            Dispatcher.PushFrame(frame);
            Thread.Sleep(30);
        }
    }

    private static void CleanupReport(int projectId, int reportId)
    {
        using var db = new SageLightDbContext();
        if (reportId > 0)
        {
            var r = db.ProjReportInfos.Find(reportId);
            if (r != null) db.ProjReportInfos.Remove(r);
        }
        var p = db.ProjBaseInfos.Find(projectId);
        if (p != null) db.ProjBaseInfos.Remove(p);
        db.SaveChanges();
    }

    private static void CleanupContract(int contractId)
    {
        using var db = new SageLightDbContext();
        var reversals = db.FinaInvoiceReversals.Where(r => r.ContractId == contractId).ToList();
        db.FinaInvoiceReversals.RemoveRange(reversals);
        db.FinaInvoices.RemoveRange(db.FinaInvoices.Where(i => i.ContractId == contractId));
        var c = db.ContractBaseInfos.Find(contractId);
        if (c != null) db.ContractBaseInfos.Remove(c);
        db.SaveChanges();
    }

    private static void CleanupLeftovers()
    {
        try
        {
            using var db = new SageLightDbContext();
            var reports = db.ProjReportInfos.Where(r => (r.ReportName ?? "").StartsWith(Prefix)).ToList();
            db.ProjReportInfos.RemoveRange(reports);
            var projects = db.ProjBaseInfos.Where(p => p.Name.StartsWith(Prefix)).ToList();
            db.ProjBaseInfos.RemoveRange(projects);
            var contracts = db.ContractBaseInfos.Where(c => c.Name.StartsWith(Prefix) || c.ContractNumber.StartsWith("UIFIN-")).ToList();
            var cids = contracts.Select(c => c.ContractId).ToList();
            db.FinaInvoiceReversals.RemoveRange(db.FinaInvoiceReversals.Where(r => r.ContractId != null && cids.Contains(r.ContractId.Value)));
            db.FinaInvoices.RemoveRange(db.FinaInvoices.Where(i => i.ContractId != null && cids.Contains(i.ContractId.Value)));
            db.FinaInvoices.RemoveRange(db.FinaInvoices.Where(i => (i.Title ?? "").StartsWith(Prefix)));
            db.ContractBaseInfos.RemoveRange(contracts);
            db.SaveChanges();
        }
        catch { /* 清理失败不影响用例 */ }
    }

    public void Dispose() => CleanupLeftovers();
}
