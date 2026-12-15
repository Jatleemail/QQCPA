using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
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
/// 详细编辑页面上的流程按钮链路自动化（STA 窗口级）：
/// 项目详情 ProjectWindow「启动/流转」、项目报告 ProjectReportWindow「启动流程/流转」、
/// 发票编辑 InvoiceWindow「启动流程/流转」、发票冲销 InvoiceReversalWindow「启动流程/流转」。
/// 真实按钮处理器 → FlowWindow ShowDialog → PageFlowWindowDriver 选择流程/下一节点/退回
/// → 页面刷新与数据库状态断言。
/// </summary>
[Collection("QQCPA Backend")]
public sealed class EditPageFlowUiTests : IDisposable
{
    private const string Prefix = "UITEST_UI_FLOW_";
    private const int ServiceTypeId = 5;
    private readonly ITestOutputHelper _out;
    private readonly int _userId;

    public EditPageFlowUiTests(ITestOutputHelper output)
    {
        _out = output;
        TestConfigBootstrap.Ensure();
        _userId = BackendSession.LoginAsTestUser().UserId;
        CleanupLeftovers();
    }

    [Fact(DisplayName = "TC-UIFLOW-PROJ-01 项目详情页启动→流转→退回→流转→终止（页面按钮驱动 FlowWindow）")]
    public void ProjectWindow_FlowViaButtons()
    {
        Session.CurrentModuleId = BackendSession.ProjectModuleId;
        int projectId;
        var guid = Guid.NewGuid().ToString().ToUpperInvariant();
        using (var db = new SageLightDbContext())
        {
            var p = new ProjBaseInfo
            {
                Name = Prefix + "项目_" + Guid.NewGuid().ToString("N")[..8],
                InstitutionId = 1,
                ReferenceId = 1,
                Annual = "2026",
                ServiceTypeId = ServiceTypeId,
                Status = 90,
                TransationGuid = guid,
                CreateTime = DateTime.Now,
                CreateUserId = _userId
            };
            db.ProjBaseInfos.Add(p);
            db.SaveChanges();
            projectId = p.ProjectId;
        }
        try
        {
            using (var closer = new UiAutoDialogCloser())
            {
                FlowWindowTestKit.RunOnSta(() =>
                {
                    using var db = new SageLightDbContext();
                    var entity = db.ProjBaseInfos.AsNoTracking().Single(p => p.ProjectId == projectId);
                    var window = new ProjectWindow(entity);
                    RunInDialog(window, () =>
                    {
                        // 启动：无报告会先弹确认框（自动点「是」）→ FlowWindow 选择审计流程
                        using (var driver = new PageFlowWindowDriver(flowName: "财务报表审计流程", opinion: "页面启动"))
                        {
                            Click(window, "StartButton");
                            AssertDriver(driver, "项目启动");
                        }
                        Assert.Equal(1262, CurrentNode(guid));
                        Assert.Equal((short)90, ProjectStatus(projectId));
                        Assert.Equal(Visibility.Visible,
                            ((FrameworkElement)window.FindName("GotoButton")).Visibility);
                        Assert.Equal((short)90, window.ProjectForTest.Status);
                        _out.WriteLine("项目详情页：启动成功，页面已刷新");

                        // 流转 1：项目开始 → 项目分配（状态 92）
                        using (var driver = new PageFlowWindowDriver(nextNodeName: "项目分配"))
                        {
                            Click(window, "GotoButton");
                            AssertDriver(driver, "流转到项目分配");
                        }
                        Assert.Equal(58, CurrentNode(guid));
                        Assert.Equal((short)92, ProjectStatus(projectId));
                        Assert.Equal((short)92, window.ProjectForTest.Status);

                        // 流转 2：项目分配 → 项目提交
                        using (var driver = new PageFlowWindowDriver(nextNodeName: "项目提交"))
                        {
                            Click(window, "GotoButton");
                            AssertDriver(driver, "流转到项目提交");
                        }
                        Assert.Equal(80, CurrentNode(guid));

                        // 退回上一步：项目提交 → 项目分配
                        using (var driver = new PageFlowWindowDriver(back: true, opinion: "退回重做"))
                        {
                            Click(window, "GotoButton");
                            AssertDriver(driver, "退回项目分配");
                        }
                        Assert.Equal(58, CurrentNode(guid));
                        Assert.Equal((short)92, ProjectStatus(projectId));

                        // 再流转：项目提交 → 项目终止（流程结束，状态 96）
                        using (var driver = new PageFlowWindowDriver(nextNodeName: "项目提交"))
                        {
                            Click(window, "GotoButton");
                            AssertDriver(driver, "再次流转到项目提交");
                        }
                        using (var driver = new PageFlowWindowDriver(nextNodeName: "项目终止"))
                        {
                            Click(window, "GotoButton");
                            AssertDriver(driver, "流转到项目终止");
                        }
                        Assert.Equal(139, CurrentNode(guid));
                        Assert.Equal((short)96, ProjectStatus(projectId));
                        Assert.Equal((short)96, window.ProjectForTest.Status);
                        _out.WriteLine("项目详情页：流转/退回/终止链路通过，页面刷新与 DB 一致");
                        return true;
                    });
                });
            }
        }
        finally { CleanupProject(projectId, guid); }
    }

    [Fact(DisplayName = "TC-UIFLOW-RPT-01 项目报告页启动流程→流转→退回→流转至结束")]
    public void ProjectReportWindow_FlowViaButtons()
    {
        Session.CurrentModuleId = BackendSession.ProjectModuleId;
        int projectId, reportId;
        string guid;
        using (var db = new SageLightDbContext())
        {
            var project = new ProjBaseInfo
            {
                Name = Prefix + "报告项目_" + Guid.NewGuid().ToString("N")[..8],
                InstitutionId = 1,
                ReferenceId = 1,
                Annual = "2026",
                ServiceTypeId = ServiceTypeId,
                Status = 90,
                CreateTime = DateTime.Now,
                CreateUserId = _userId
            };
            db.ProjBaseInfos.Add(project);
            db.SaveChanges();
            projectId = project.ProjectId;
            var report = ReportInfoService.Create(db, projectId, _userId);
            report.TransationGuid = null;
            db.SaveChanges();
            reportId = report.ReportId;
                        guid = ReportFlowService.EnsureGuid(db, report);
        }
        var addedRoles = new List<int>();
        foreach (var roleId in new[] { 34, 47 })
            if (EnsureTempRole(roleId)) addedRoles.Add(roleId);
        try
        {
            using (var closer = new UiAutoDialogCloser())
            {
                FlowWindowTestKit.RunOnSta(() =>
                {
                    var win = new ProjectReportWindow(reportId);
                    win.Show();
                    Pump(600);
                    try
                    {
                        // 启动流程
                        using (var driver = new PageFlowWindowDriver(flowName: "项目报告流程", opinion: "报告启动"))
                        {
                            Click(win, "StartFlowButton");
                            AssertDriver(driver, "报告启动流程");
                        }
                        Assert.Equal(5761, CurrentNode(guid));
                        Assert.Equal((short)92, ReportStatus(reportId));
                        Assert.Equal(Visibility.Visible,
                            ((FrameworkElement)win.FindName("GotoFlowButton")).Visibility);

                        // 流转：报告审核
                        using (var driver = new PageFlowWindowDriver(nextNodeName: "报告审核"))
                        {
                            Click(win, "GotoFlowButton");
                            AssertDriver(driver, "流转报告审核");
                        }
                        Assert.Equal(5762, CurrentNode(guid));
                        Assert.Equal((short)93, ReportStatus(reportId));

                        // 退回上一步：回到报告发起
                        using (var driver = new PageFlowWindowDriver(back: true, opinion: "退回修改"))
                        {
                            Click(win, "GotoFlowButton");
                            AssertDriver(driver, "报告退回");
                        }
                        Assert.Equal(5761, CurrentNode(guid));
                        Assert.Equal((short)92, ReportStatus(reportId));

                        // 继续：报告审核 → 报告出具 → 报告完成 → 结束
                        foreach (var (node, status) in new[]
                                 {
                                     ("报告审核", (short)93),
                                     ("报告出具", (short)94),
                                     ("报告完成", (short)94)
                                 })
                        {
                            using var driver = new PageFlowWindowDriver(nextNodeName: node);
                            Click(win, "GotoFlowButton");
                            AssertDriver(driver, $"流转{node}");
                            Assert.Equal(status, ReportStatus(reportId));
                        }
                        using (var driver = new PageFlowWindowDriver())
                        {
                            Click(win, "GotoFlowButton");
                            AssertDriver(driver, "报告流程结束");
                        }
                        Assert.Equal((short)94, ReportStatus(reportId));
                        Assert.DoesNotContain(true, QueryCurrent(guid));
                        Assert.Equal(Visibility.Collapsed,
                            ((FrameworkElement)win.FindName("GotoFlowButton")).Visibility);
                        Assert.Equal("流程已结束",
                            ((TextBlock)win.FindName("FlowStateText")).Text);
                        _out.WriteLine("项目报告页：启动/流转/退回/结束通过，页面刷新与 DB 一致");
                    }
                    finally { try { win.Close(); } catch { } }
                });
            }
        }
        finally
        {
            RemoveTempRoles(addedRoles);
            CleanupReport(projectId, reportId, guid);
        }
    }

    [Fact(DisplayName = "TC-UIFLOW-INV-01 发票编辑页启动流程→流转→退回→流转至结束")]
    public void InvoiceWindow_FlowViaButtons()
    {
        Session.CurrentModuleId = BackendSession.InvoiceModuleId;
        int contractId;
        using (var db = new SageLightDbContext())
        {
            var c = NewContract(db, "发票流程");
            contractId = c.ContractId;
        }
        int invoiceId;
        var guid = Guid.NewGuid().ToString().ToUpperInvariant();
        using (var db = new SageLightDbContext())
        {
            var invoice = new FinaInvoice
            {
                Title = Prefix + "发票_" + Guid.NewGuid().ToString("N")[..8],
                Amount = 100m,
                CustomerId = 131,
                InstitutionId = 1,
                ContractId = contractId,
                Status = InvoiceStatusService.Apply,
                TransationGuid = guid,
                CreateTime = DateTime.Now,
                CreateUserId = _userId
            };
            db.FinaInvoices.Add(invoice);
            db.SaveChanges();
            invoiceId = invoice.InvoiceId;
        }
        try
        {
            using (var closer = new UiAutoDialogCloser())
            {
                FlowWindowTestKit.RunOnSta(() =>
                {
                    using var db = new SageLightDbContext();
                    var entity = db.FinaInvoices.AsNoTracking().Single(i => i.InvoiceId == invoiceId);
                    var win = new InvoiceWindow(entity, BackendSession.InvoiceModuleId);
                    win.Show();
                    Pump(400);
                    try
                    {
                        using (var driver = new PageFlowWindowDriver(flowName: "发票流程", opinion: "发票启动"))
                        {
                            Click(win, "BtnStartFlow");
                            AssertDriver(driver, "发票启动流程");
                        }
                        Assert.Equal(1268, CurrentNode(guid));
                        Assert.Equal(InvoiceStatusService.Apply, InvoiceStatus(invoiceId));
                        Assert.Equal(Visibility.Visible,
                            ((FrameworkElement)win.FindName("BtnGotoFlow")).Visibility);

                        using (var driver = new PageFlowWindowDriver(nextNodeName: "发票开具"))
                        {
                            Click(win, "BtnGotoFlow");
                            AssertDriver(driver, "流转发票开具");
                        }
                        Assert.Equal(150, CurrentNode(guid));
                        Assert.Equal(InvoiceStatusService.Examination, InvoiceStatus(invoiceId));

                        using (var driver = new PageFlowWindowDriver(back: true, opinion: "退回"))
                        {
                            Click(win, "BtnGotoFlow");
                            AssertDriver(driver, "发票退回");
                        }
                        Assert.Equal(1268, CurrentNode(guid));
                        Assert.Equal(InvoiceStatusService.Apply, InvoiceStatus(invoiceId));

                        foreach (var (node, status) in new[]
                                 {
                                     ("发票开具", (short)250),
                                     ("开票完成", (short)251),
                                     ("开票结束", (short)251)
                                 })
                        {
                            using var driver = new PageFlowWindowDriver(nextNodeName: node);
                            Click(win, "BtnGotoFlow");
                            AssertDriver(driver, $"流转{node}");
                            Assert.Equal(status, InvoiceStatus(invoiceId));
                        }
                        using (var driver = new PageFlowWindowDriver())
                        {
                            Click(win, "BtnGotoFlow");
                            AssertDriver(driver, "发票流程结束");
                        }
                        Assert.Equal(InvoiceStatusService.Completed, InvoiceStatus(invoiceId));
                        Assert.DoesNotContain(true, QueryCurrent(guid));
                        Assert.Equal(Visibility.Collapsed,
                            ((FrameworkElement)win.FindName("BtnGotoFlow")).Visibility);
                        _out.WriteLine("发票编辑页：启动/流转/退回/结束通过，页面刷新与 DB 一致");
                    }
                    finally { try { win.Close(); } catch { } }
                });
            }
        }
        finally { CleanupInvoice(contractId, invoiceId, guid); }
    }

    [Fact(DisplayName = "TC-UIFLOW-REV-01 发票冲销编辑页启动流程→流转→退回→流转至完成后生成红字发票")]
    public void InvoiceReversalWindow_FlowViaButtons()
    {
        Session.CurrentModuleId = "004005";
        int contractId, projectId, originalInvoiceId, reversalId;
        var guid = Guid.NewGuid().ToString().ToUpperInvariant();
        using (var db = new SageLightDbContext())
        {
            var contract = NewContract(db, "冲销流程");
            contractId = contract.ContractId;
            var project = new ProjBaseInfo
            {
                Name = Prefix + "冲销项目_" + Guid.NewGuid().ToString("N")[..8],
                InstitutionId = 1,
                ReferenceId = 1,
                Annual = "2026",
                ServiceTypeId = ServiceTypeId,
                ContractId = contractId,
                Status = 90,
                CreateTime = DateTime.Now,
                CreateUserId = _userId
            };
            db.ProjBaseInfos.Add(project);
            db.SaveChanges();
            projectId = project.ProjectId;
            var original = new FinaInvoice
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
            db.FinaInvoices.Add(original);
            db.SaveChanges();
            originalInvoiceId = original.InvoiceId;
            var reversal = new FinaInvoiceReversal
            {
                Title = Prefix + "冲销_" + Guid.NewGuid().ToString("N")[..8],
                OriginalInvoiceId = originalInvoiceId,
                ContractId = contractId,
                Amount = 321m,
                Reason = "测试原因",
                TransationGuid = guid,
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
            using (var closer = new UiAutoDialogCloser())
            {
                FlowWindowTestKit.RunOnSta(() =>
                {
                    using var db = new SageLightDbContext();
                    var entity = db.FinaInvoiceReversals.AsNoTracking().Single(r => r.ReversalId == reversalId);
                    var win = new InvoiceReversalWindow(entity, "004005");
                    win.Show();
                    Pump(400);
                    try
                    {
                        using (var driver = new PageFlowWindowDriver(flowName: "发票冲销流程", opinion: "发起冲销"))
                        {
                            Click(win, "BtnStartFlow");
                            AssertDriver(driver, "冲销启动流程");
                        }
                        Assert.Equal(5840, CurrentNode(guid));
                        Assert.Equal((short)249, ReversalStatus(reversalId));
                        Assert.Equal(Visibility.Visible,
                            ((FrameworkElement)win.FindName("BtnGotoFlow")).Visibility);

                        using (var driver = new PageFlowWindowDriver(nextNodeName: "财务审核"))
                        {
                            Click(win, "BtnGotoFlow");
                            AssertDriver(driver, "流转财务审核");
                        }
                        Assert.Equal(5841, CurrentNode(guid));

                        using (var driver = new PageFlowWindowDriver(back: true, opinion: "退回"))
                        {
                            Click(win, "BtnGotoFlow");
                            AssertDriver(driver, "冲销退回");
                        }
                        Assert.Equal(5840, CurrentNode(guid));

                        using (var driver = new PageFlowWindowDriver(nextNodeName: "财务审核"))
                        {
                            Click(win, "BtnGotoFlow");
                            AssertDriver(driver, "再次流转财务审核");
                        }
                        using (var driver = new PageFlowWindowDriver(nextNodeName: "总经理审批"))
                        {
                            Click(win, "BtnGotoFlow");
                            AssertDriver(driver, "流转总经理审批");
                        }
                        Assert.Equal(5842, CurrentNode(guid));

                        // 结束流程 → 触发 CompleteReversal（原票 276 + 负数红字发票）
                        using (var driver = new PageFlowWindowDriver(opinion: "审批通过"))
                        {
                            Click(win, "BtnGotoFlow");
                            AssertDriver(driver, "冲销流程结束");
                        }
                        Assert.Equal(InvoiceStatusService.Completed, ReversalStatus(reversalId));
                        using (var verifyDb = new SageLightDbContext())
                        {
                            Assert.Equal(InvoiceStatusService.Reversed,
                                verifyDb.FinaInvoices.AsNoTracking().Single(i => i.InvoiceId == originalInvoiceId).Status);
                            var red = verifyDb.FinaInvoices.AsNoTracking()
                                .Single(i => i.Description == $"REVERSAL:{reversalId}");
                            Assert.Equal(-321m, red.Amount);
                            Assert.Equal(InvoiceStatusService.Completed, red.Status);
                        }
                        Assert.DoesNotContain(true, QueryCurrent(guid));
                        Assert.Equal(Visibility.Collapsed,
                            ((FrameworkElement)win.FindName("BtnGotoFlow")).Visibility);
                        _out.WriteLine("发票冲销编辑页：启动/流转/退回/完成通过，红字发票已生成");
                    }
                    finally { try { win.Close(); } catch { } }
                });
            }
        }
        finally { CleanupReversal(contractId, projectId, originalInvoiceId, reversalId, guid); }
    }

    // ---- helpers ----

    private static void AssertDriver(PageFlowWindowDriver driver, string step)
    {
        if (driver.Error != null) throw new Exception($"{step} 流程窗口驱动失败：{driver.Error.Message}");
        Assert.True(driver.Done, $"{step}：流程窗口未出现或未处理（按钮未触发/校验拦截）");
    }

    private static void Click(Window win, string buttonName)
    {
        var btn = win.FindName(buttonName) as UIElement;
        Assert.NotNull(btn);
        try { btn!.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); }
        catch (InvalidOperationException) { /* 非模态窗口设置 DialogResult 抛异常；DB 已写入 */ }
    }

    private static void Pump(int ms)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(ms);
        while (DateTime.UtcNow < deadline)
        {
            var frame = new DispatcherFrame();
            Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background,
                new Action(() => frame.Continue = false));
            Dispatcher.PushFrame(frame);
            Thread.Sleep(20);
        }
    }

    private static T RunInDialog<T>(ProjectWindow window, Func<T> action)
    {
        T result = default!;
        Exception? error = null;
        window.Dispatcher.BeginInvoke(new Action(() =>
        {
            try { result = action(); }
            catch (Exception ex) { error = ex; }
            finally { try { window.Close(); } catch (Exception ex) { error ??= ex; } }
        }), DispatcherPriority.ApplicationIdle);
        window.ShowDialog();
        if (error is not null) ExceptionDispatchInfo.Capture(error).Throw();
        return result;
    }

    private static int CurrentNode(string guid)
    {
        using var db = new SageLightDbContext();
        return db.FlowDealTransations.AsNoTracking()
            .Single(t => t.TransationGuid == guid && t.IsCurrentDeal).NodeId ?? 0;
    }

    private static bool[] QueryCurrent(string guid)
    {
        using var db = new SageLightDbContext();
        return db.FlowDealTransations.AsNoTracking()
            .Where(t => t.TransationGuid == guid)
            .Select(t => t.IsCurrentDeal == true).ToArray();
    }

    private static short ProjectStatus(int projectId)
    {
        using var db = new SageLightDbContext();
        return db.ProjBaseInfos.AsNoTracking().Single(p => p.ProjectId == projectId).Status;
    }

    private static short ReportStatus(int reportId)
    {
        using var db = new SageLightDbContext();
        return (short)(db.ProjReportInfos.AsNoTracking().Single(r => r.ReportId == reportId).Status ?? 0);
    }

    private static short InvoiceStatus(int invoiceId)
    {
        using var db = new SageLightDbContext();
        return db.FinaInvoices.AsNoTracking().Single(i => i.InvoiceId == invoiceId).Status;
    }

    private static short ReversalStatus(int reversalId)
    {
        using var db = new SageLightDbContext();
        return db.FinaInvoiceReversals.AsNoTracking().Single(r => r.ReversalId == reversalId).Status;
    }

    private static ContractBaseInfo NewContract(SageLightDbContext db, string tag)
    {
        var contract = new ContractBaseInfo
        {
            Name = Prefix + tag + "_" + Guid.NewGuid().ToString("N")[..8],
            ContractNumber = "UIFLOW-" + Guid.NewGuid().ToString("N")[..8],
            InstitutionId = "1",
            Status = 0,
            CreateTime = DateTime.Now,
            CreateUserId = db.SysUsers.Select(u => u.UserId).First()
        };
        db.ContractBaseInfos.Add(contract);
        db.SaveChanges();
        return contract;
    }

    private bool EnsureTempRole(int roleId)
    {
        using var db = new SageLightDbContext();
        if (db.SysUserRoles.Any(r => r.UserId == _userId && r.RoleId == roleId)) return false;
        db.SysUserRoles.Add(new SysUserRole { UserId = _userId, RoleId = (short)roleId, CreateTime = DateTime.Now });
        db.SaveChanges();
        return true;
    }

    private void RemoveTempRoles(IEnumerable<int> roleIds)
    {
        using var db = new SageLightDbContext();
        foreach (var roleId in roleIds)
        {
            var rows = db.SysUserRoles.Where(r => r.UserId == _userId && r.RoleId == roleId).ToList();
            db.SysUserRoles.RemoveRange(rows);
        }
        db.SaveChanges();
    }

    private static void CleanupFlow(string guid)
    {
        if (string.IsNullOrWhiteSpace(guid)) return;
        using var db = new SageLightDbContext();
        var trans = db.FlowDealTransations.Where(t => t.TransationGuid == guid).ToList();
        var ids = trans.Select(t => t.TransationId).ToList();
        db.FlowOpinions.RemoveRange(db.FlowOpinions
            .Where(o => o.TransationId != null && ids.Contains(o.TransationId.Value)));
        db.FlowDealTransations.RemoveRange(trans);
        db.SaveChanges();
    }

    private static void CleanupProject(int projectId, string guid)
    {
        CleanupFlow(guid);
        using var db = new SageLightDbContext();
        var p = db.ProjBaseInfos.Find(projectId);
        if (p != null) db.ProjBaseInfos.Remove(p);
        db.SaveChanges();
    }

    private static void CleanupReport(int projectId, int reportId, string guid)
    {
        CleanupFlow(guid);
        using var db = new SageLightDbContext();
        db.ProjSignReports.RemoveRange(db.ProjSignReports.Where(s => s.ReportId == reportId));
        var r = db.ProjReportInfos.Find(reportId);
        if (r != null) db.ProjReportInfos.Remove(r);
        var p = db.ProjBaseInfos.Find(projectId);
        if (p != null) db.ProjBaseInfos.Remove(p);
        db.SaveChanges();
    }

    private static void CleanupInvoice(int contractId, int invoiceId, string guid)
    {
        CleanupFlow(guid);
        using var db = new SageLightDbContext();
        var i = db.FinaInvoices.Find(invoiceId);
        if (i != null) db.FinaInvoices.Remove(i);
        var c = db.ContractBaseInfos.Find(contractId);
        if (c != null) db.ContractBaseInfos.Remove(c);
        db.SaveChanges();
    }

    private static void CleanupReversal(int contractId, int projectId, int originalInvoiceId,
        int reversalId, string guid)
    {
        CleanupFlow(guid);
        using var db = new SageLightDbContext();
        db.FinaInvoices.RemoveRange(db.FinaInvoices.Where(i => i.Description == $"REVERSAL:{reversalId}"));
        var r = db.FinaInvoiceReversals.Find(reversalId);
        if (r != null) db.FinaInvoiceReversals.Remove(r);
        db.FinaInvoices.RemoveRange(db.FinaInvoices.Where(i => i.ContractId == contractId));
        var p = db.ProjBaseInfos.Find(projectId);
        if (p != null) db.ProjBaseInfos.Remove(p);
        var c = db.ContractBaseInfos.Find(contractId);
        if (c != null) db.ContractBaseInfos.Remove(c);
        db.SaveChanges();
    }

    private void CleanupLeftovers()
    {
        try
        {
            using var db = new SageLightDbContext();
            var projects = db.ProjBaseInfos.Where(p => p.Name.StartsWith(Prefix)).ToList();
            var guids = projects.Select(p => p.TransationGuid).Where(g => !string.IsNullOrEmpty(g)).ToList();
            var reports = db.ProjReportInfos.Where(r => projects.Select(p => p.ProjectId).Contains(r.ProjectId)).ToList();
            guids.AddRange(reports.Select(r => r.TransationGuid).Where(g => !string.IsNullOrEmpty(g)));
            var reversals = db.FinaInvoiceReversals.Where(r => (r.Title ?? "").StartsWith(Prefix)).ToList();
            var reversalMarkers = reversals.Select(r => $"REVERSAL:{r.ReversalId}").ToList();
            var invoices = db.FinaInvoices.Where(i => (i.Title ?? "").StartsWith(Prefix)
                || reversalMarkers.Contains(i.Description ?? "")).ToList();
            guids.AddRange(invoices.Select(i => i.TransationGuid).Where(g => !string.IsNullOrEmpty(g)));
            guids.AddRange(reversals.Select(r => r.TransationGuid).Where(g => !string.IsNullOrEmpty(g)));
            var trans = db.FlowDealTransations.Where(t => guids.Contains(t.TransationGuid)).ToList();
            var ids = trans.Select(t => t.TransationId).ToList();
            db.FlowOpinions.RemoveRange(db.FlowOpinions.Where(o => o.TransationId != null && ids.Contains(o.TransationId.Value)));
            db.FlowDealTransations.RemoveRange(trans);
            db.ProjSignReports.RemoveRange(db.ProjSignReports.Where(s => reports.Select(r => r.ReportId).Contains(s.ReportId)));
            db.ProjReportInfos.RemoveRange(reports);
            db.FinaInvoiceReversals.RemoveRange(reversals);
            db.FinaInvoices.RemoveRange(invoices);
            db.ProjBaseInfos.RemoveRange(projects);
            db.ContractBaseInfos.RemoveRange(db.ContractBaseInfos.Where(c => c.Name.StartsWith(Prefix)));
            db.SaveChanges();
        }
        catch { /* 清理失败不影响用例 */ }
    }

    public void Dispose() => CleanupLeftovers();
}
