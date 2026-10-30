using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Models;
using QQCPA.Services;
using QQCPA.Views.ProjectManagement;
using Xunit;

namespace QQCPA.UITests;

/// <summary>
/// 报告修改历史窗口：选中一行时，显示该修改记录自己的 003002003 流程节点示意图
/// （与项目窗口同款进度条控件），流转后重新选中也要刷新。
/// </summary>
[Collection("QQCPA Backend")]
public sealed class ReportHistoryFlowDiagramTests
{
    private const int ProjectId = 52987;
    private static readonly TimeSpan StaTimeout = TimeSpan.FromSeconds(60);

    [Fact(DisplayName = "TC-RPTHIST-04 选中修改记录显示其流程节点，流转后刷新")]
    public void SelectRow_ShowsModificationFlowProgress()
    {
        var user = BackendSession.LoginAsTestUser();
        var report = CreateTempReport(user.UserId);
        var guid = "";
        try
        {
            ProjSignReport sign;
            int flowId, startNodeId, nextNodeId;
            using (var db = new SageLightDbContext())
            {
                sign = new ReportModificationService(db)
                    .Create(report, "流程示意图", DateTime.Now, "", false);
                guid = sign.TransationGuid;

                flowId = db.FlowBaseInfos.AsNoTracking()
                    .Where(f => f.FormType.ModuleId == ReportFlowService.ModificationModuleId)
                    .Select(f => f.FlowId).First();
                var start = db.FlowNodes.AsNoTracking()
                    .First(n => n.FlowId == flowId && n.IsStartNode);
                startNodeId = start.NodeId;
                nextNodeId = start.NextNode!
                    .Split(',', StringSplitOptions.RemoveEmptyEntries)
                    .Select(x => int.Parse(x.Trim())).First();

                db.FlowDealTransations.Add(new FlowDealTransation
                {
                    TransationGuid = guid,
                    FlowId = flowId,
                    NodeId = startNodeId,
                    IsCurrentDeal = true,
                    DealFlag = 0,
                    DealUser = "",
                    ToDoUser = "255",
                    CreateTime = DateTime.Now
                });
                db.SaveChanges();
            }

            var result = RunOnSta(() =>
            {
                var window = new ReportHistoryWindow(report.ReportId);
                try
                {
                    var border = (FrameworkElement)window.FindName("FlowProgressBorder");
                    var items = (ItemsControl)window.FindName("FlowProgressItems");

                    window.SelectRowForTest(sign.SignReportId);

                    List<FlowNodeItem> Nodes() => (items.ItemsSource as IEnumerable)?
                        .Cast<FlowNodeItem>().ToList() ?? new List<FlowNodeItem>();

                    var before = Nodes();
                    var beforeVisible = border.Visibility;
                    var beforeFirstCurrent = before.FirstOrDefault()?.IsCurrent == true;
                    var beforeSecondPending = before.Count > 1 && before[1].IsPending;

                    // 模拟 FlowWindow 推进：当前节点办结、下一节点插入（另一个 DbContext）。
                    using (var advance = new SageLightDbContext())
                    {
                        var current = advance.FlowDealTransations
                            .First(t => t.TransationGuid == guid && t.IsCurrentDeal);
                        current.IsCurrentDeal = false;
                        current.CompleteTime = DateTime.Now;
                        advance.FlowDealTransations.Add(new FlowDealTransation
                        {
                            TransationGuid = guid,
                            FlowId = flowId,
                            NodeId = nextNodeId,
                            PreviousTransationId = current.TransationId,
                            IsCurrentDeal = true,
                            DealFlag = 0,
                            DealUser = "",
                            ToDoUser = "255",
                            CreateTime = DateTime.Now
                        });
                        advance.SaveChanges();
                    }

                    // 重新选中同一行（刷新按钮/流转后 LoadData 也会走这条）。
                    window.SelectRowForTest(sign.SignReportId);
                    var after = Nodes();

                    return (
                        Count: before.Count,
                        BeforeVisible: beforeVisible,
                        BeforeFirstCurrent: beforeFirstCurrent,
                        BeforeSecondPending: beforeSecondPending,
                        AfterVisible: border.Visibility,
                        AfterFirstCompleted: after.FirstOrDefault()?.IsCompleted == true,
                        AfterSecondCurrent: after.Count > 1 && after[1].IsCurrent);
                }
                finally { window.Close(); }
            });

            Assert.True(result.Count >= 2, "示意图应包含起始节点与后续未开始节点");
            Assert.Equal(Visibility.Visible, result.BeforeVisible);
            Assert.True(result.BeforeFirstCurrent, "起始节点应为进行中");
            Assert.True(result.BeforeSecondPending, "第二格应为未开始");
            Assert.Equal(Visibility.Visible, result.AfterVisible);
            Assert.True(result.AfterFirstCompleted, "流转后起始节点应变为已完成");
            Assert.True(result.AfterSecondCurrent, "流转后下一节点应为进行中");
        }
        finally
        {
            if (!string.IsNullOrWhiteSpace(guid))
            {
                using var db = new SageLightDbContext();
                db.FlowDealTransations.Where(t => t.TransationGuid == guid).ExecuteDelete();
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
            SunReportNumber = $"测试示意图-{Guid.NewGuid():N}",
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

    private static T RunOnSta<T>(Func<T> action)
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
