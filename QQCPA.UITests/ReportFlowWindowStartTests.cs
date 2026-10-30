using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using DevExpress.Xpf.Editors;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Models;
using QQCPA.Services;
using QQCPA.Views.ProjectManagement;
using Xunit;

namespace QQCPA.UITests;

/// <summary>
/// 项目报告流程（003002002）的启动/流转直测：直接打开 FlowWindow，走与报告窗口
/// 完全相同的 <see cref="FlowWindow"/> 路径，钉住流程编号必须是 3195（项目报告流程），
/// 而不是历史遗留共享 GUID 的 FlowID 15（修改报告流程），以及节点状态 92 → 93 → 94。
///
/// 本机无法注入合成鼠标/键盘，故按钮用 RaiseEvent 触发；若失败路径弹出 MessageBox，
/// 由后台线程用 Win32 FindWindow/EnumChildWindows/BM_CLICK 关闭并取出错误文本，避免挂死。
/// </summary>
[Collection("QQCPA Backend")]
public sealed class ReportFlowWindowStartTests
{
    private const int ReportFlowId = 3195;
    private const string ReportFlowName = "项目报告流程";
    private static readonly TimeSpan StaTimeout = TimeSpan.FromSeconds(180);

    [Fact(DisplayName = "TC-RPTSTART-01 项目报告流程启动与两级流转（FlowID 3195，状态 92→93→94）")]
    public void StartAndGoto_UnderReportModule()
    {
        BackendSession.LoginAsTestUser();
        int projectId = 0, reportId = 0;
        string guid = "";
        int? serviceTypeId = null;

        try
        {
            using (var db = new SageLightDbContext())
            {
                var project = new ProjBaseInfo
                {
                    Name = "UITEST_报告流程启动_" + Guid.NewGuid().ToString("N")[..8],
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
                serviceTypeId = project.ServiceTypeId;

                var report = ReportInfoService.Create(db, projectId, 211);
                reportId = report.ReportId;

                // 模拟历史数据：没有 GUID，由 EnsureGuid 分配后再启动流程。
                report.TransationGuid = null;
                db.SaveChanges();
                guid = ReportFlowService.EnsureGuid(db, report);
                Assert.False(string.IsNullOrWhiteSpace(guid));
            }

            RunOnSta(() =>
            {
                StartFlow(guid, serviceTypeId);
                AssertCurrentTransaction(guid, ReportFlowId);
                AssertReportStatus(reportId, 92);
                AssertTransactionsUnderFlow(guid, ReportFlowId, expectedCount: 1);

                for (var step = 0; step < 2; step++)
                {
                    GotoNextNode(guid, serviceTypeId);
                    var expectedStatus = (short)(93 + step);
                    AssertReportStatus(reportId, expectedStatus);
                    AssertTransactionsUnderFlow(guid, ReportFlowId, expectedCount: step + 2);
                }

                AssertReportStatus(reportId, 94);
            });
        }
        finally
        {
            Cleanup(guid, reportId, projectId);
        }
    }

    [Fact(DisplayName = "TC-RPTSTART-02 启动流程填写处理意见不得触发外键错误")]
    public void StartWithOpinion_Succeeds()
    {
        BackendSession.LoginAsTestUser();
        int projectId = 0, reportId = 0;
        string guid = "";

        try
        {
            using (var db = new SageLightDbContext())
            {
                var project = new ProjBaseInfo
                {
                    Name = "UITEST_流程意见_" + Guid.NewGuid().ToString("N")[..8],
                    InstitutionId = 1, ReferenceId = 1, Annual = "2026",
                    ServiceTypeId = 5, CreateTime = DateTime.Now, Status = 90
                };
                db.ProjBaseInfos.Add(project);
                db.SaveChanges();
                projectId = project.ProjectId;

                var report = ReportInfoService.Create(db, projectId, 211);
                reportId = report.ReportId;
                report.TransationGuid = null;
                db.SaveChanges();
                guid = ReportFlowService.EnsureGuid(db, report);
            }

            RunOnSta(() =>
            {
                var win = new FlowWindow(ReportFlowService.ModuleId, true, guid, 5);
                try
                {
                    win.Show();
                    var combo = (ComboBoxEdit)win.FindName("FlowComboBox");
                    var opinion = (TextEdit)win.FindName("OpinionText");
                    var confirm = (UIElement)win.FindName("ConfirmButton");
                    PumpUntil(() => Items<FlowBaseInfo>(combo).Count > 0, TimeSpan.FromSeconds(15));
                    var flow = Items<FlowBaseInfo>(combo).First(f => f.FlowName == ReportFlowName);
                    combo.SelectedItem = flow;
                    combo.EditValue = flow.FlowId;
                    opinion.Text = "启动意见";
                    win.UpdateLayout();

                    string? error;
                    using (var watcher = new DialogWatcher())
                    {
                        confirm.RaiseEvent(new RoutedEventArgs(
                            System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                        error = watcher.Text;
                    }

                    Assert.True(win.IsSuccessStart, $"带意见启动失败：{error ?? "无弹窗"}");
                }
                finally { try { win.Close(); } catch { } }
            });

            using (var db = new SageLightDbContext())
            {
                var transation = db.FlowDealTransations.AsNoTracking()
                    .First(t => t.TransationGuid == guid);
                Assert.Contains(db.FlowOpinions.AsNoTracking(),
                    o => o.TransationId == transation.TransationId && o.Opinion == "启动意见");
            }
        }
        finally { Cleanup(guid, reportId, projectId); }
    }

    private static void StartFlow(string guid, int? serviceTypeId)
    {
        var win = new FlowWindow(ReportFlowService.ModuleId, isStart: true, guid, serviceTypeId);
        try
        {
            win.Show();
            var flowCombo = (ComboBoxEdit)win.FindName("FlowComboBox");
            var confirm = (UIElement)win.FindName("ConfirmButton");

            PumpUntil(() => Items<FlowBaseInfo>(flowCombo).Count > 0, TimeSpan.FromSeconds(15));

            var flows = Items<FlowBaseInfo>(flowCombo);
            Assert.Contains(flows, f => f.FlowName == ReportFlowName);
            var reportFlow = flows.First(f => f.FlowName == ReportFlowName);
            Assert.Equal(ReportFlowId, reportFlow.FlowId);

            flowCombo.SelectedItem = reportFlow;
            flowCombo.EditValue = reportFlow.FlowId;
            win.UpdateLayout();

            string? error;
            using (var watcher = new DialogWatcher())
            {
                confirm.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                error = watcher.Text;
            }

            Assert.True(win.IsSuccessStart, $"启动项目报告流程失败：{error ?? "未成功且无错误弹窗"}");
        }
        finally
        {
            try { win.Close(); } catch { }
        }
    }

    private static void GotoNextNode(string guid, int? serviceTypeId)
    {
        var win = new FlowWindow(ReportFlowService.ModuleId, isStart: false, guid, serviceTypeId);
        try
        {
            win.Show();
            var nextCombo = (ComboBoxEdit)win.FindName("NextNodeComboBox");
            var confirm = (UIElement)win.FindName("ConfirmButton");

            PumpUntil(() => Items<FlowNode>(nextCombo).Count > 0, TimeSpan.FromSeconds(15));

            var nodes = Items<FlowNode>(nextCombo);
            Assert.True(nodes.Count > 0, "流转窗口没有可选的下一节点");
            nextCombo.SelectedIndex = 0;
            if (nextCombo.EditValue == null)
                nextCombo.EditValue = nodes[0].NodeId;
            win.UpdateLayout();

            string? error;
            using (var watcher = new DialogWatcher())
            {
                confirm.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                error = watcher.Text;
            }

            Assert.True(win.IsSuccessGoto, $"项目报告流程流转失败：{error ?? "未成功且无错误弹窗"}");
        }
        finally
        {
            try { win.Close(); } catch { }
        }
    }

    private static void AssertCurrentTransaction(string guid, int expectedFlowId)
    {
        using var db = new SageLightDbContext();
        var current = db.FlowDealTransations.AsNoTracking()
            .First(t => t.TransationGuid == guid && t.IsCurrentDeal);
        Assert.Equal(expectedFlowId, current.FlowId);
    }

    private static void AssertReportStatus(int reportId, short expected)
    {
        using var db = new SageLightDbContext();
        var status = db.ProjReportInfos.AsNoTracking()
            .Where(r => r.ReportId == reportId)
            .Select(r => r.Status)
            .First();
        Assert.Equal(expected, status);
    }

    private static void AssertTransactionsUnderFlow(string guid, int expectedFlowId, int expectedCount)
    {
        using var db = new SageLightDbContext();
        var transactions = db.FlowDealTransations.AsNoTracking()
            .Where(t => t.TransationGuid == guid)
            .ToList();
        Assert.Equal(expectedCount, transactions.Count);
        Assert.All(transactions, t => Assert.Equal(expectedFlowId, t.FlowId));
    }

    private static void Cleanup(string guid, int reportId, int projectId)
    {
        using var db = new SageLightDbContext();
        if (!string.IsNullOrWhiteSpace(guid))
        {
            var transactions = db.FlowDealTransations
                .Where(t => t.TransationGuid == guid)
                .ToList();
            var transationIds = transactions.Select(t => t.TransationId).ToList();
            foreach (var opinion in db.FlowOpinions
                         .Where(o => o.TransationId != null && transationIds.Contains(o.TransationId.Value))
                         .ToList())
                db.FlowOpinions.Remove(opinion);
            db.FlowDealTransations.RemoveRange(transactions);
        }

        foreach (var sign in db.ProjSignReports.Where(s => s.ReportId == reportId).ToList())
            db.ProjSignReports.Remove(sign);

        var report = db.ProjReportInfos.Find(reportId);
        if (report != null) db.ProjReportInfos.Remove(report);
        var project = db.ProjBaseInfos.Find(projectId);
        if (project != null) db.ProjBaseInfos.Remove(project);

        db.SaveChanges();
    }

    private static List<T> Items<T>(ComboBoxEdit combo) where T : class
        => (combo.ItemsSource as IEnumerable)?.Cast<T>().ToList() ?? new List<T>();

    /// <summary>处理 Dispatcher 队列直到条件满足或超时（Show 后的 Loaded 是异步派发的）。</summary>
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
            Thread.Sleep(20);
        }
    }

    private static void RunOnSta(Action action)
    {
        Exception? error = null;
        using var done = new ManualResetEventSlim(false);
        var thread = new Thread(() =>
        {
            try
            {
                var dispatcher = Dispatcher.CurrentDispatcher;
                SynchronizationContext.SetSynchronizationContext(
                    new DispatcherSynchronizationContext(dispatcher));
                action();
            }
            catch (Exception ex) { error = ex; }
            finally { done.Set(); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        Assert.True(done.Wait(StaTimeout), "STA 测试超时");
        if (error != null) throw new AggregateException("STA 测试线程异常", error);
    }

    /// <summary>后台监看本进程的本机 MessageBox：读出正文并点「确定」，防止失败路径挂死。</summary>
    private sealed class DialogWatcher : IDisposable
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

        public DialogWatcher()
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
}
