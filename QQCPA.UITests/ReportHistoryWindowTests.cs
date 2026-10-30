using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using DevExpress.Xpf.Grid;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Models;
using QQCPA.Services;
using QQCPA.Views.ProjectManagement;
using Xunit;

namespace QQCPA.UITests;

/// <summary>报告修改历史窗口直测：数据源必须是 Proj_SignReport（不是空的 Proj_ModifyReportLog），
/// 且列结构固定为 修改原因/修改时间/修改人员/审核意见/状态/回收报告。</summary>
[Collection("QQCPA Backend")]
public class ReportHistoryWindowTests
{
    private const int ProjectId = 52987;
    private static readonly TimeSpan StaTimeout = TimeSpan.FromSeconds(60);

    [Fact(DisplayName = "TC-RPTHIST-01 修改历史读取 Proj_SignReport 且列结构固定")]
    public void HistoryWindow_LoadsSignReports_AndHasExpectedColumns()
    {
        var user = BackendSession.LoginAsTestUser();
        var report = CreateTempReport(user.UserId);
        try
        {
            new ReportModificationService().Create(
                report, "补充说明", new DateTime(2026, 10, 21, 9, 0, 0), "审核意见", true);

            var result = RunOnSta(() =>
            {
                TestConfigBootstrap.Ensure();
                var window = new ReportHistoryWindow(report.ReportId);
                try
                {
                    var grid = (GridControl)window.FindName("gridControl");
                    var rows = grid.ItemsSource is System.Collections.IEnumerable source
                        ? source.Cast<object>().Count() : 0;
                    var columns = grid.Columns
                        .Select(c => $"{c.FieldName}={c.Header}")
                        .ToArray();
                    return (Rows: rows, Columns: columns);
                }
                finally { window.Close(); }
            });

            Assert.Equal(1, result.Rows);
            Assert.Equal(new[]
            {
                "ModifyNumber=修改编号", "Title=修改原因", "SignTimeText=修改时间",
                "CreatorName=修改人员", "Opinion=审核意见", "CurrentNodeName=当前节点",
                "StatusName=状态", "ReceiveText=回收报告",
            }, result.Columns);
        }
        finally { Cleanup(report.ReportId); }
    }

    [Fact(DisplayName = "TC-RPTHIST-02 只读宿主：新增/编辑/删除/流程按钮折叠，刷新/文件夹保留")]
    public void ReadOnly_HidesMutationButtons()
    {
        var user = BackendSession.LoginAsTestUser();
        var report = CreateTempReport(user.UserId);
        try
        {
            var vis = RunOnSta(() =>
            {
                TestConfigBootstrap.Ensure();
                var window = new ReportHistoryWindow(report.ReportId, readOnly: true);
                try
                {
                    Visibility Vis(string name) =>
                        ((FrameworkElement)window.FindName(name)).Visibility;
                    return (
                        Add: Vis("BtnAdd"), Edit: Vis("BtnEdit"), Delete: Vis("BtnDelete"),
                        Start: Vis("BtnStartFlow"), Goto: Vis("BtnGotoFlow"),
                        Refresh: Vis("BtnRefresh"), Folder: Vis("BtnOpenFolder"));
                }
                finally { window.Close(); }
            });

            Assert.Multiple(() =>
            {
                Assert.Equal(Visibility.Collapsed, vis.Add);
                Assert.Equal(Visibility.Collapsed, vis.Edit);
                Assert.Equal(Visibility.Collapsed, vis.Delete);
                Assert.Equal(Visibility.Collapsed, vis.Start);
                Assert.Equal(Visibility.Collapsed, vis.Goto);
                Assert.Equal(Visibility.Visible, vis.Refresh);
                Assert.Equal(Visibility.Visible, vis.Folder);
            });
        }
        finally { Cleanup(report.ReportId); }
    }

    [Fact(DisplayName = "TC-RPTHIST-03 修改记录行包含修改编号与当前节点")]
    public void Load_ReturnsModifyNumber_AndCurrentNode()
    {
        var user = BackendSession.LoginAsTestUser();
        var report = CreateTempReport(user.UserId);
        string signGuid = "";
        string expectedNodeName = "";
        try
        {
            ProjSignReport sign;
            using (var db = new SageLightDbContext())
            {
                sign = new ReportModificationService(db).Create(
                    report, "补充说明", DateTime.Now, "", false);
                signGuid = sign.TransationGuid;

                var modifyFlowId = db.FlowBaseInfos.AsNoTracking()
                    .Where(f => f.FormType.ModuleId == ReportFlowService.ModificationModuleId)
                    .Select(f => f.FlowId).First();
                var node = db.FlowNodes.AsNoTracking()
                    .First(n => n.FlowId == modifyFlowId && !n.IsStartNode);
                expectedNodeName = node.NodeName;
                db.FlowDealTransations.Add(new FlowDealTransation
                {
                    TransationGuid = signGuid,
                    FlowId = modifyFlowId,
                    NodeId = node.NodeId,
                    IsCurrentDeal = true,
                    DealFlag = 0,
                    DealUser = "",
                    ToDoUser = "255",
                    CreateTime = DateTime.Now
                });
                db.SaveChanges();
            }

            using (var db = new SageLightDbContext())
            {
                var rows = new ReportModificationService(db).Load(report.ReportId);
                Assert.Single(rows);
                Assert.False(string.IsNullOrWhiteSpace(rows[0].ModifyNumber));
                Assert.Equal(expectedNodeName, rows[0].CurrentNodeName);
            }
        }
        finally
        {
            using (var db = new SageLightDbContext())
            {
                if (!string.IsNullOrWhiteSpace(signGuid))
                    db.FlowDealTransations.Where(t => t.TransationGuid == signGuid).ExecuteDelete();
            }
            Cleanup(report.ReportId);
        }
    }

    private static ProjReportInfo CreateTempReport(int userId)
    {
        using var db = new SageLightDbContext();
        var report = new ProjReportInfo
        {
            ProjectId = ProjectId,
            SunReportNumber = $"测试历史-{Guid.NewGuid():N}",
            Status = 90,
            CreateTime = DateTime.Now,
            CreateUserId = userId
        };
        db.ProjReportInfos.Add(report);
        db.SaveChanges();
        return report;
    }

    private static void Cleanup(int reportId)
    {
        using var db = new SageLightDbContext();
        var signs = db.ProjSignReports.Where(s => s.ReportId == reportId).ToList();
        var guids = signs.Where(s => !string.IsNullOrWhiteSpace(s.TransationGuid))
            .Select(s => s.TransationGuid).ToList();
        if (guids.Count > 0)
            db.FlowDealTransations.Where(t => guids.Contains(t.TransationGuid)).ExecuteDelete();
        db.ProjSignReports.Where(s => s.ReportId == reportId).ExecuteDelete();
        db.ProjReportInfos.Where(r => r.ReportId == reportId).ExecuteDelete();
    }

    private T RunOnSta<T>(Func<T> action)
    {
        Exception? error = null;
        T result = default!;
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
        thread.Start();
        if (!done.Wait(StaTimeout))
            throw new TimeoutException("STA 测试线程超时");
        if (error != null) throw new Exception("STA 测试线程异常", error);
        return result;
    }
}
