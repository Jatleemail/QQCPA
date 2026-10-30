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

                    string? dialogText;
                    using (var watcher = new MessageBoxWatcher())
                    {
                        add.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                        dialogText = watcher.Text;
                    }
                    Assert.Contains("报告已添加", dialogText ?? "",
                        StringComparison.Ordinal);

                    var cancel = (UIElement)window.FindName("CancelButton");
                    cancel.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                    window.UpdateLayout();
                }
                finally
                {
                    window.Close();
                }
            });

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

    /// <summary>后台监看本进程的 MessageBox（DevExpress/WPF 弹窗是原生 #32770），
    /// 读出正文并点「确定」——添加报告成功提示会阻塞 STA 线程，不关掉测试就挂死。</summary>
    private sealed class MessageBoxWatcher : IDisposable
    {
        private const uint BmClick = 0x00F5;
        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);
        [DllImport("user32.dll")]
        private static extern bool EnumChildWindows(IntPtr parent, EnumWindowsProc callback, IntPtr lParam);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int maxCount);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr hWnd, StringBuilder className, int maxCount);
        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

        private readonly CancellationTokenSource _cts = new();
        private readonly Thread _thread;

        public string? Text { get; private set; }

        public MessageBoxWatcher()
        {
            _thread = new Thread(Watch) { IsBackground = true };
            _thread.Start();
        }

        private void Watch()
        {
            while (!_cts.IsCancellationRequested)
            {
                var dialog = FindProcessDialog();
                if (dialog != IntPtr.Zero)
                {
                    var title = ReadText(dialog);
                    string? body = null;
                    var okButton = IntPtr.Zero;

                    EnumChildWindows(dialog, (child, _) =>
                    {
                        var text = ReadText(child);
                        if (text is "确定" or "OK")
                            okButton = child;
                        else if (body == null && text.Length > 0 && text != title)
                            body = text;
                        return true; // 枚举完所有子控件：按钮可能排在正文之前
                    }, IntPtr.Zero);

                    Text = body ?? title;
                    if (okButton != IntPtr.Zero)
                        SendMessage(okButton, BmClick, IntPtr.Zero, IntPtr.Zero);
                    return;
                }
                Thread.Sleep(50);
            }
        }

        private static IntPtr FindProcessDialog()
        {
            var found = IntPtr.Zero;
            var processId = (uint)Environment.ProcessId;

            EnumWindows((window, _) =>
            {
                GetWindowThreadProcessId(window, out var ownerProcessId);
                if (ownerProcessId != processId) return true;

                var className = new StringBuilder(64);
                GetClassName(window, className, className.Capacity);
                if (className.ToString() != "#32770") return true;

                found = window;
                return false;
            }, IntPtr.Zero);

            return found;
        }

        private static string ReadText(IntPtr hWnd)
        {
            var buffer = new StringBuilder(1024);
            GetWindowText(hWnd, buffer, buffer.Capacity);
            return buffer.ToString();
        }

        public void Dispose()
        {
            _cts.Cancel();
            _thread.Join(TimeSpan.FromSeconds(5));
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
        thread.Start();
        Assert.True(done.Wait(TimeSpan.FromSeconds(180)), "STA 测试超时");
        if (error != null) throw error;
        return result;
    }
}
