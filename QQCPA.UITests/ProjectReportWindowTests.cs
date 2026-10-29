using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using QQCPA.Controls;
using QQCPA.Data;
using QQCPA.Models;
using QQCPA.Services;
using QQCPA.Views.ProjectManagement;
using Xunit;

namespace QQCPA.UITests;

/// <summary>项目报告窗口的窗口级直测：右侧“报告文件管理”锁定本报告目录；
/// 历史数据（Status=NULL）的流程图兜底为单个“完结”节点。</summary>
[Collection("QQCPA Backend")]
public sealed class ProjectReportWindowTests
{
    private static readonly TimeSpan StaTimeout = TimeSpan.FromSeconds(180);

    [Fact(DisplayName = "TC-RPTWIN-01 右栏报告文件面板锁定报告目录；历史报告流程图显示完结")]
    public void Window_HasScopedFilePanel_AndCompletedFallback()
    {
        BackendSession.LoginAsTestUser();
        int projectId = 0, reportId = 0;
        try
        {
            using (var db = new SageLightDbContext())
            {
                var project = new ProjBaseInfo
                {
                    Name = "UITEST_报告窗口_" + Guid.NewGuid().ToString("N")[..8],
                    InstitutionId = 1,
                    ReferenceId = 1,
                    Annual = "2026",
                    ServiceTypeId = 5,
                    CreateTime = DateTime.Now,
                    Status = 0
                };
                db.ProjBaseInfos.Add(project);
                db.SaveChanges();
                projectId = project.ProjectId;

                var report = ReportInfoService.Create(db, projectId, 211);
                reportId = report.ReportId;
                report.Status = null;          // 历史数据
                report.TransationGuid = null;  // 无流程实例
                db.SaveChanges();
            }

            var state = RunOnSta(() =>
            {
                TestConfigBootstrap.Ensure();
                var window = new ProjectReportWindow(reportId);
                window.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
                try
                {
                    var panel = (ProjectFilePanel)window.FindName("ReportFilePanel");
                    var progressItems = (System.Windows.Controls.ItemsControl)
                        window.FindName("FlowProgressItems");
                    var nodes = (progressItems.ItemsSource as IEnumerable)?
                        .Cast<FlowNodeItem>().ToList() ?? new();

                    return (
                        PanelExists: panel != null,
                        ScopeRoot: panel?.ScopeRoot ?? "",
                        NodeCount: nodes.Count,
                        FirstNode: nodes.FirstOrDefault()?.NodeName ?? "",
                        FirstCompleted: nodes.FirstOrDefault()?.IsCompleted == true);
                }
                finally { window.Close(); }
            });

            Assert.True(state.PanelExists, "报告窗口右侧应有 ReportFilePanel");
            Assert.Equal(ProjectFileLayout.ReportFolder(reportId), state.ScopeRoot);
            Assert.Equal(1, state.NodeCount);
            Assert.Equal("完结", state.FirstNode);
            Assert.True(state.FirstCompleted);
        }
        finally
        {
            using var db = new SageLightDbContext();
            var r = db.ProjReportInfos.Find(reportId);
            if (r != null) db.ProjReportInfos.Remove(r);
            var p = db.ProjBaseInfos.Find(projectId);
            if (p != null) db.ProjBaseInfos.Remove(p);
            db.SaveChanges();
        }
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
