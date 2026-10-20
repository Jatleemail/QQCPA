using System;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Models;
using QQCPA.Views.CustomerManagement;
using QQCPA.Views.ProjectManagement;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>
/// ProjectWindow 合同只读显示回归：项目页不再提供「选择合同」，合同显示串要能区分
/// 正常合同、无名称合同与「自动创建但编号待生成」的合同；「查看合同」入口仍可用。
///
/// 触发方式沿用仓库既有直测基建：STA 线程建真窗口，RaiseEvent(LoadedEvent) 跑 Window_Loaded。
/// </summary>
[Collection("QQCPA Backend")]
public class ContractSelectTests
{
    private static readonly TimeSpan StaTimeout = TimeSpan.FromSeconds(240);
    private readonly ITestOutputHelper _out;

    public ContractSelectTests(ITestOutputHelper output) => _out = output;

    // ---------- TC-CONTRACTSEL-01：显示串的三种形态 ----------

    [Fact(DisplayName = "TC-CONTRACTSEL-01 合同显示串：正常拼接；空名合同给可辨认标签，不返回空")]
    public void ContractDisplay_EmptyName_GetsIdentifiableLabel()
    {
        var named = ProjectWindow.FormatContractDisplayForTest(
            new ContractBaseInfo { ContractId = 7, Name = "审计业务约定书", ContractNumber = "2024-01" });
        var namedNoNumber = ProjectWindow.FormatContractDisplayForTest(
            new ContractBaseInfo { ContractId = 8, Name = "审计业务约定书", ContractNumber = null });
        var nameless = ProjectWindow.FormatContractDisplayForTest(
            new ContractBaseInfo { ContractId = 42, Name = null, ContractNumber = null });
        var namelessWithNumber = ProjectWindow.FormatContractDisplayForTest(
            new ContractBaseInfo { ContractId = 43, Name = null, ContractNumber = "2024-02" });

        Assert.Equal("审计业务约定书(2024-01)", named);
        Assert.Equal("审计业务约定书", namedNoNumber);          // 无编号时保持原样，不加空括号
        Assert.Equal("（无名称合同 #42）", nameless);            // 修复前是 null → 列表里一整行空白
        Assert.Equal("(2024-02)", namelessWithNumber);

        // 项目页只读显示自动创建、尚未生成编号的合同
        Assert.Equal("审计业务约定书（编号待生成）",
            ProjectWindow.FormatContractDisplayForTest(
                new ContractBaseInfo { ContractId = 9, Name = "审计业务约定书", IsAutoCreated = true }));
    }

    // ---------- TC-CONTRACTSEL-03：查看合同（「...」按钮） ----------

    [Fact(DisplayName = "TC-CONTRACTSEL-03 「查看合同」：空名合同也能开窗，回显不再空白")]
    public void ViewContract_NamelessContract_StillOpens()
    {
        BackendSession.LoginAsTestUser();

        var r = RunOnSta<(int projectId, int contractId, string shown, string title, string? entityName)?>(() =>
        {
            using var db = new SageLightDbContext();
            // 用真项目走一遍：找一条「项目引用了空名合同」的记录（库里有 6 条）
            var project = db.ProjBaseInfos.AsNoTracking()
                .Where(p => db.ContractBaseInfos.Any(c =>
                    c.ContractId == p.ContractId && (c.Name == null || c.Name == "")))
                .FirstOrDefault();
            if (project == null) return null;

            var window = new ProjectWindow(project);
            window.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));

            // 「...」按钮的前置条件：Tag 必须是可用的 ContractId，否则点了毫无反应
            var tag = ((DevExpress.Xpf.Editors.TextEdit)window.FindName("ContractTextBox")!).Tag;
            var shown = ((DevExpress.Xpf.Editors.TextEdit)window.FindName("ContractTextBox")!).Text;

            // 按钮里做的第二件事：按 Tag 取实体再造 ContractWindow（ShowDialog 会卡住直测，故只到构造为止）
            var entity = db.ContractBaseInfos.Find((int)tag!);
            var contractWindow = new ContractWindow(entity);
            var title = contractWindow.Title;
            contractWindow.Close();
            window.Close();

            return (project.ProjectId, (int)tag!, shown, title, entity?.Name);
        });

        Assert.True(r.HasValue, "库里应存在「项目引用空名合同」的记录（现有 6 条），否则本用例的取样前提不成立");
        var v = r!.Value;
        _out.WriteLine($"项目 {v.projectId} 的合同 {v.contractId}（库中 Name={v.entityName ?? "<NULL>"}）" +
                       $"→ 回显「{v.shown}」，ContractWindow 标题「{v.title}」");

        Assert.False(string.IsNullOrWhiteSpace(v.shown), "合同回显不该是空白");
        Assert.False(string.IsNullOrWhiteSpace(v.title), "查看合同窗口不该没有标题");
    }

    // ---------- 夹具 ----------

    /// <summary>同本仓其它直测（各自持有一份，无共享基类）。</summary>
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
        thread.IsBackground = true;
        thread.Start();
        if (!done.Wait(StaTimeout))
            throw new TimeoutException($"STA 线程未在 {StaTimeout.TotalSeconds:0} 秒内完成");
        if (error is not null)
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw();
        return result;
    }
}
