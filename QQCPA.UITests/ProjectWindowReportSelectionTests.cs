using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using DevExpress.Xpf.Core;
using DevExpress.Xpf.Editors;
using DevExpress.Xpf.Grid;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Models;
using QQCPA.Views.ProjectManagement;
using Xunit;

namespace QQCPA.UITests;

[Collection("QQCPA Backend")]
public sealed class ProjectWindowReportSelectionTests
{
    [Fact(DisplayName = "TC-PWREPORT-03 聚焦报告行后底部表单回显该行")]
    public void FocusedReportRow_BindsForm()
    {
        BackendSession.LoginAsTestUser();
        int projectId = 0;
        var reportIds = new List<int>();
        try
        {
            using (var db = new SageLightDbContext())
            {
                var project = new ProjBaseInfo
                {
                    Name = "UITEST_报告回显_" + Guid.NewGuid().ToString("N")[..8],
                    InstitutionId = 1,
                    ReferenceId = 1,
                    Annual = "2026",
                    ServiceTypeId = 5,
                    CreateTime = DateTime.Now,
                    Status = 90
                };
                db.ProjBaseInfos.Add(project);
                db.SaveChanges();
                projectId = project.ProjectId;

                // 两条报告：LoadReports 会先绑定第一条，随后把焦点移到第二条，
                // 这样断言第二条即可证明 FocusedRowChanged 真的触发了。
                foreach (var (sub, num, mark) in new[]
                         {
                             ("UITEST-SUB-03A", 7, "UITEST-FM-03A"),
                             ("UITEST-SUB-03B", 9, "UITEST-FM-03B")
                         })
                {
                    var report = new ProjReportInfo
                    {
                        ProjectId = projectId,
                        SunReportNumber = sub,
                        ReportNum = num,
                        PreventMark = mark,
                        CreateTime = DateTime.Now
                    };
                    db.ProjReportInfos.Add(report);
                    db.SaveChanges();
                    reportIds.Add(report.ReportId);
                }
            }

            var state = RunOnSta(() =>
            {
                using var db = new SageLightDbContext();
                var project = db.ProjBaseInfos.AsNoTracking().First(p => p.ProjectId == projectId);
                var window = new ProjectWindow(project);
                window.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
                try
                {
                    var tabs = (DXTabControl)window.FindName("ProjectTabControl");
                    tabs.SelectedItem = tabs.Items.OfType<DXTabItem>()
                        .First(t => t.Header?.ToString() == "报告信息");

                    var grid = (GridControl)window.FindName("ReportGrid");
                    var rows = (System.Collections.IList)grid.ItemsSource;
                    var index = rows.Cast<ReportRow>().ToList()
                        .FindIndex(r => r.ReportId == reportIds[1]);
                    Assert.True(index >= 0, "第二条报告行未加载");

                    var view = (TableView)window.FindName("ReportGridView");
                    view.FocusedRowHandle = index;
                    window.UpdateLayout();

                    return (
                        SubNumber: ((TextEdit)window.FindName("ReportSubNumberTextBox")).Text,
                        ReportNum: ((TextEdit)window.FindName("ReportNumTextBox")).Text,
                        PreventMark: ((TextEdit)window.FindName("ReportPreventMarkTextBox")).Text);
                }
                finally
                {
                    window.Close();
                }
            });

            Assert.Equal("UITEST-SUB-03B", state.SubNumber);
            Assert.Equal("9", state.ReportNum);
            Assert.Equal("UITEST-FM-03B", state.PreventMark);
        }
        finally
        {
            using var db = new SageLightDbContext();
            foreach (var id in reportIds)
            {
                var r = db.ProjReportInfos.Find(id);
                if (r != null) db.ProjReportInfos.Remove(r);
            }
            var p = db.ProjBaseInfos.Find(projectId);
            if (p != null) db.ProjBaseInfos.Remove(p);
            db.SaveChanges();
        }
    }

    [Fact(DisplayName = "TC-PWREPORT-04 项目级编辑态下取消：回滚本次新增报告")]
    public void ProjectLevelCancel_RollsBackNewReport()
    {
        BackendSession.LoginAsTestUser();
        int projectId = 0;
        try
        {
            using (var db = new SageLightDbContext())
            {
                var project = new ProjBaseInfo
                {
                    Name = "UITEST_取消新增_" + Guid.NewGuid().ToString("N")[..8],
                    InstitutionId = 1,
                    ReferenceId = 1,
                    Annual = "2026",
                    ServiceTypeId = 5,
                    CreateTime = DateTime.Now,
                    Status = 90
                };
                db.ProjBaseInfos.Add(project);
                db.SaveChanges();
                projectId = project.ProjectId;
            }

            // 先清掉前序用例（如 TC-PAYABLE-UI-03）超时泄漏的确认框：
            // 旧版监看会把它当成目标弹窗、找不到「确定」就返回，随后本用例自己的
            // 「报告已添加」没人点，STA 线程被模态框卡死 180 秒。
            MessageBoxWatcher.DismissExisting();
            using var watcher = new MessageBoxWatcher("报告已添加");

            RunOnSta(() =>
            {
                using var db = new SageLightDbContext();
                var project = db.ProjBaseInfos.AsNoTracking().First(p => p.ProjectId == projectId);
                var window = new ProjectWindow(project);
                window.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
                try
                {
                    // 默认停在「基本信息」：先点顶部“修改”进入项目整体编辑态（_isEditing = true），
                    // 这样取消时走的是项目级分支，而不是报告页独立编辑态分支。
                    var modify = (UIElement)window.FindName("ModifyButton");
                    modify.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

                    var tabs = (DXTabControl)window.FindName("ProjectTabControl");
                    tabs.SelectedItem = tabs.Items.OfType<DXTabItem>()
                        .First(t => t.Header?.ToString() == "报告信息");
                    window.UpdateLayout();

                    var add = (UIElement)window.FindName("AddReportBtn");
                    Assert.True(add.IsEnabled, "报告信息 Tab 的「添加报告」不可用");

                    add.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

                    var cancel = (UIElement)window.FindName("CancelButton");
                    cancel.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                    window.UpdateLayout();
                }
                finally
                {
                    window.Close();
                }
            });

            Assert.True(watcher.Detected,
                "未捕获到「报告已添加」提示框；最近看到的弹窗：" + MessageBoxWatcher.LastSeenDialog);
            Assert.Contains("报告已添加", watcher.Text ?? "", StringComparison.Ordinal);

            using (var db = new SageLightDbContext())
            {
                Assert.False(db.ProjReportInfos.Any(r => r.ProjectId == projectId),
                    "项目级取消后仍残留本次新增的报告");
            }
        }
        finally
        {
            using var db = new SageLightDbContext();
            foreach (var report in db.ProjReportInfos.Where(r => r.ProjectId == projectId).ToList())
                db.ProjReportInfos.Remove(report);
            var project = db.ProjBaseInfos.Find(projectId);
            if (project != null) db.ProjBaseInfos.Remove(project);
            db.SaveChanges();
        }
    }

    [Fact(DisplayName = "TC-PWREPORT-04 报告行带编号与流程状态，选中行显示进度节点")]
    public void ReportRow_HasNumberAndFlowText_AndProgress()
    {
        var user = BackendSession.LoginAsTestUser();
        int projectId = 0;
        int reportId = 0;
        try
        {
            using (var db = new SageLightDbContext())
            {
                var project = new ProjBaseInfo
                {
                    Name = "UITEST_报告编号行_" + Guid.NewGuid().ToString("N")[..8],
                    InstitutionId = 1, ReferenceId = 1, Annual = "2026",
                    ServiceTypeId = 5, CreateTime = DateTime.Now, Status = 90
                };
                db.ProjBaseInfos.Add(project);
                db.SaveChanges();
                projectId = project.ProjectId;

                var report = QQCPA.Services.ReportInfoService.Create(db, projectId, user.UserId);
                QQCPA.Services.ReportInfoService.Save(db, report,
                    new QQCPA.Services.ReportInfoInput
                    {
                        SunServiceTypeId = 5,
                        SunReportNumber = "UITEST-SUB-04"
                    });
                reportId = report.ReportId;
            }

            var result = RunOnSta(() =>
            {
                using var db = new SageLightDbContext();
                var project = db.ProjBaseInfos.AsNoTracking().First(p => p.ProjectId == projectId);
                var window = new ProjectWindow(project);
                window.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
                try
                {
                    var tabs = (DXTabControl)window.FindName("ProjectTabControl");
                    tabs.SelectedItem = tabs.Items.OfType<DXTabItem>()
                        .First(t => t.Header?.ToString() == "报告信息");
                    var grid = (GridControl)window.FindName("ReportGrid");
                    var row = ((System.Collections.IList)grid.ItemsSource).Cast<ReportRow>()
                        .First(r => r.ReportId == reportId);
                    var progress = (ItemsControl)window.FindName("ReportFlowProgressItems");
                    var numberBox = (TextEdit)window.FindName("ReportNumberTextBox");
                    return (Row: row, ProgressCount: progress.Items.Count,
                            NumberText: numberBox.Text);
                }
                finally { window.Close(); }
            });

            Assert.False(string.IsNullOrWhiteSpace(result.Row.ReportNumber));
            Assert.EndsWith("0001", result.Row.ReportNumber);
            Assert.Equal("未启动", result.Row.ReportFlowText);
            Assert.Equal(result.Row.ReportNumber, result.NumberText);
            Assert.True(result.ProgressCount >= 1, "选中报告后进度条没有节点");
        }
        finally
        {
            if (projectId > 0)
            {
                using var db = new SageLightDbContext();
                var ids = db.ProjReportInfos.Where(r => r.ProjectId == projectId)
                    .Select(r => r.ReportId).ToList();
                db.ProjSignReports.Where(s => ids.Contains(s.ReportId)).ExecuteDelete();
                db.ProjReportInfos.Where(r => r.ProjectId == projectId).ExecuteDelete();
                db.ProjBaseInfos.Where(p => p.ProjectId == projectId).ExecuteDelete();
            }
        }
    }

    private static void RunOnSta(Action action)
        => RunOnSta(() =>
        {
            action();
            return true;
        });

    private static T RunOnSta<T>(Func<T> action)
    {
        Exception? error = null;
        T result = default!;
        using var done = new System.Threading.ManualResetEventSlim(false);
        var thread = new System.Threading.Thread(() =>
        {
            try
            {
                var dispatcher = Dispatcher.CurrentDispatcher;
                System.Threading.SynchronizationContext.SetSynchronizationContext(
                    new DispatcherSynchronizationContext(dispatcher));
                result = action();
            }
            catch (Exception ex) { error = ex; }
            finally { done.Set(); }
        });
        thread.SetApartmentState(System.Threading.ApartmentState.STA);
        // 后台线程：即使本用例因模态框挂死，也不能把整个 testhost 拖住不退出。
        thread.IsBackground = true;
        thread.Start();
        if (!done.Wait(TimeSpan.FromSeconds(180)))
        {
            // 超时后点掉本进程残留模态框，避免污染同一轮的后续用例。
            try { MessageBoxWatcher.DismissExisting(); } catch { }
            throw new TimeoutException(
                "STA 线程未在 180 秒内完成；最近弹窗：" + MessageBoxWatcher.LastSeenDialog);
        }
        if (error != null) throw error;
        return result;
    }
}
