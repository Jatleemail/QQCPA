using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Models;
using QQCPA.Views.ProjectManagement;
using Xunit;

namespace QQCPA.UITests;

/// <summary>
/// 「点流转、FlowWindow 用另一个 DbContext 推进流程、回到项目窗口」的刷新回归。
///
/// 修复前：ProjectWindow 的 DbContext 贯穿窗口生命周期，打开时已把 Flow_DealTransation
/// 行查进跟踪器；FlowWindow 推进后窗口再查，EF 身份解析返回内存里的旧行，
/// 进度条上刚办完的节点仍是蓝色「进行中」，流转按钮也仍显示。
/// 修复后：流程记录统一走 <see cref="QQCPA.Services.FlowHistoryService"/>（AsNoTracking）。
/// </summary>
[Collection("QQCPA Backend")]
public sealed class ProjectWindowFlowRefreshTests
{
    private const int FlowId = 1;          // 项目信息表单（003002001）的财务报表审计流程
    private const int StartNodeId = 1262;  // 项目开始
    private const int NextNodeId = 58;     // 项目分配
    private static readonly TimeSpan StaTimeout = TimeSpan.FromSeconds(180);

    public ProjectWindowFlowRefreshTests() => TestConfigBootstrap.Ensure();

    [Fact(DisplayName = "TC-PWFLOW-01 流转后点刷新：已办结节点变绿，新节点变蓝")]
    public void Refresh_AfterFlowAdvanced_ShowsLatestNodeStates()
    {
        BackendSession.LoginAsTestUser();

        int projectId = 0;
        var guid = "UITEST-FLOW-" + Guid.NewGuid().ToString("N");
        try
        {
            using (var db = new SageLightDbContext())
            {
                var project = new ProjBaseInfo
                {
                    Name = "UITEST_流程刷新_" + Guid.NewGuid().ToString("N")[..8],
                    InstitutionId = 1,
                    ReferenceId = 1,
                    Annual = "2026",
                    ServiceTypeId = 5,
                    CreateTime = DateTime.Now,
                    Status = 90,
                    TransationGuid = guid
                };
                db.ProjBaseInfos.Add(project);
                db.SaveChanges();
                projectId = project.ProjectId;

                db.FlowDealTransations.Add(new FlowDealTransation
                {
                    TransationGuid = guid,
                    FlowId = FlowId,
                    NodeId = StartNodeId,
                    IsCurrentDeal = true,
                    DealFlag = 0,
                    ToDoUser = "211",
                    CreateTime = DateTime.Now,
                    CreateUserId = 211
                });
                db.SaveChanges();
            }

            var result = RunOnSta(() =>
            {
                using var db = new SageLightDbContext();
                var project = db.ProjBaseInfos.AsNoTracking()
                    .First(p => p.ProjectId == projectId);

                var window = new ProjectWindow(project);
                window.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
                try
                {
                    var items = (ItemsControl)window.FindName("FlowProgressItems");

                    FlowNodeItem? Node(string name) => Items(items)
                        .FirstOrDefault(i => i.NodeName == name);

                    var beforeStart = Node("项目开始");
                    var beforeAssign = Node("项目分配");

                    // 模拟 FlowWindow 的推进：旧行办结、插入下一节点（另一个 DbContext）。
                    using (var advance = new SageLightDbContext())
                    {
                        var current = advance.FlowDealTransations
                            .First(t => t.TransationGuid == guid && t.IsCurrentDeal);
                        current.IsCurrentDeal = false;
                        current.CompleteTime = DateTime.Now;
                        advance.FlowDealTransations.Add(new FlowDealTransation
                        {
                            TransationGuid = guid,
                            FlowId = FlowId,
                            NodeId = NextNodeId,
                            PreviousTransationId = current.TransationId,
                            IsCurrentDeal = true,
                            DealFlag = 0,
                            ToDoUser = "211",
                            CreateTime = DateTime.Now,
                            CreateUserId = 211
                        });
                        advance.SaveChanges();
                    }

                    var refresh = (ButtonBase)window.FindName("RefreshButton");
                    refresh.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

                    return (
                        BeforeStartCurrent: beforeStart?.IsCurrent == true,
                        BeforeAssignPending: beforeAssign?.IsPending == true,
                        AfterStartCompleted: Node("项目开始")?.IsCompleted == true,
                        AfterStartStillCurrent: Node("项目开始")?.IsCurrent == true,
                        AfterAssignCurrent: Node("项目分配")?.IsCurrent == true);
                }
                finally { window.Close(); }
            });

            Assert.True(result.BeforeStartCurrent, "前置：打开窗口时「项目开始」应为进行中");
            Assert.True(result.BeforeAssignPending, "前置：打开窗口时「项目分配」应为未开始");
            Assert.True(result.AfterStartCompleted, "流转后「项目开始」应变为已完成（绿色）");
            Assert.False(result.AfterStartStillCurrent, "流转后「项目开始」不应仍标进行中");
            Assert.True(result.AfterAssignCurrent, "流转后「项目分配」应为进行中（蓝色）");
        }
        finally
        {
            using var db = new SageLightDbContext();
            foreach (var t in db.FlowDealTransations.Where(t => t.TransationGuid == guid).ToList())
                db.FlowDealTransations.Remove(t);
            var p = db.ProjBaseInfos.Find(projectId);
            if (p != null) db.ProjBaseInfos.Remove(p);
            db.SaveChanges();
        }
    }

    private static List<FlowNodeItem> Items(ItemsControl items) =>
        (items.ItemsSource as IEnumerable)?.Cast<FlowNodeItem>().ToList() ?? new List<FlowNodeItem>();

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
