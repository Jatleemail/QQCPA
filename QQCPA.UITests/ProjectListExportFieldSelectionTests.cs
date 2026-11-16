using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Threading;
using QQCPA.Views.ProjectManagement;
using Xunit;

namespace QQCPA.UITests;

/// <summary>
/// 项目列表 EPPlus 导出（Task 7）：11 列硬编码 → 字段元数据 + 按勾选过滤。
///
/// 页面内的列元数据与 <c>BuildExportHeaders</c> 都是 private static（本仓无 InternalsVisibleTo，
/// 但导出实现刻意不扩大到公开 API），故按 <see cref="MainWindowMenuIconTests"/> 的既有做法用反射断言。
///
/// 「状态」列取值走 <see cref="QQCPA.Services.FlowStatusResolver"/>（与列表界面同一条路径：
/// ProjectListPage.ResolveStatusText → FlowStatusResolver.Resolve）；文本分类规则本身
/// 已由 <see cref="FlowStatusResolverTests"/> 覆盖，这里只断言元数据键/标题与取值接线。
/// </summary>
[Collection("QQCPA Backend")]
public sealed class ProjectListExportFieldSelectionTests
{
    private const BindingFlags PrivateStatic = BindingFlags.NonPublic | BindingFlags.Static;

    /// <summary>改造前 ExportButton_Click 的 11 列顺序，作为元数据顺序基准。</summary>
    private static readonly (string Key, string Header)[] ExpectedColumns =
    {
        ("FlowStatus", "状态"),
        ("ProjectNumber", "项目编号"),
        ("Name", "项目名称"),
        ("Sales", "业务人员"),
        ("ServiceType", "服务类型"),
        ("SubServiceType", "子服务类型"),
        ("BeginTime", "开始时间"),
        ("ProjectManager", "项目经理"),
        ("Assistant", "项目助理"),
        ("Receiveable", "应收（元）"),
        ("HasReceived", "已收（元）")
    };

    [Fact(DisplayName = "TC-PROJEXPFLD-01 元数据 11 键齐全且顺序 = 原硬编码列序")]
    public void Metadata_HasElevenKeysInOriginalColumnOrder()
    {
        var columns = ReadColumnMetadata();

        Assert.Equal(11, columns.Count);
        Assert.Equal(ExpectedColumns, columns.Select(c => (c.Key, c.Header)).ToArray());
        Assert.Equal(11, columns.Select(c => c.Key).Distinct().Count());
        Assert.All(columns, c => Assert.False(string.IsNullOrWhiteSpace(c.Key)));
        Assert.All(columns, c => Assert.False(string.IsNullOrWhiteSpace(c.Header)));
    }

    [Fact(DisplayName = "TC-PROJEXPFLD-02 勾选子集：表头只含勾选列且按元数据顺序")]
    public void SubsetHeaders_FollowMetadataOrder_RegardlessOfPassedOrder()
    {
        // 故意逆序传入：输出顺序应仍以元数据为准（状态在前、已收在后）。
        var headers = BuildExportHeaders(new List<string> { "HasReceived", "Name", "FlowStatus" });

        Assert.Equal(new[] { "状态", "项目名称", "已收（元）" }, headers);
    }

    [Fact(DisplayName = "TC-PROJEXPFLD-03 全部 11 键 → 表头 = 原硬编码 11 列")]
    public void AllKeys_ReturnsOriginalHeaderSequence()
    {
        var headers = BuildExportHeaders(ExpectedColumns.Select(c => c.Key).ToList());

        Assert.Equal(ExpectedColumns.Select(c => c.Header).ToArray(), headers);
    }

    [Fact(DisplayName = "TC-PROJEXPFLD-04 未知/重复键：忽略未知、重复键不重复出列")]
    public void UnknownAndDuplicateKeys_AreIgnored()
    {
        var headers = BuildExportHeaders(new List<string>
        {
            "NoSuchField", "Name", "Name", "BeginTime"
        });

        Assert.Equal(new[] { "项目名称", "开始时间" }, headers);
    }

    [Fact(DisplayName = "TC-PROJEXPFLD-05 全为未知键 → 空表头（由调用方按 M2 拦截）")]
    public void OnlyUnknownKeys_ReturnsEmptyHeaders()
    {
        var headers = BuildExportHeaders(new List<string> { "NoSuchField" });

        Assert.Empty(headers);
    }

    [Fact(DisplayName = "TC-PROJEXPFLD-06 状态列取值 = 行上的流程状态文本（图标接线）")]
    public void StatusColumnSelector_ReadsFlowStatusText()
    {
        var statusColumn = ReadColumnMetadata().Single(c => c.Key == "FlowStatus").Instance;
        var selectorProperty = statusColumn.GetType().GetProperty("ValueSelector")!;
        var selector = (Delegate)selectorProperty.GetValue(statusColumn)!;
        var rowType = selectorProperty.PropertyType.GetGenericArguments()[0];

        var row = Activator.CreateInstance(rowType, nonPublic: true)!;
        rowType.GetProperty("StatusText")!.SetValue(row, "财务审核");

        Assert.Equal("财务审核", selector.DynamicInvoke(row));
    }

    [Fact(DisplayName = "TC-PROJEXPFLD-07 状态接线：伪造流程事实经 ResolveStatusText 三路径")]
    public void StatusResolution_WiresForgedFlowFactsThroughResolver()
    {
        // 回归哨兵：若导出状态改回 LookupStatus（92→「进行中」）或另写一套判定，
        // g1/g2/g3 三条断言会立刻失败，而不像 TC-06 那样只回读预先塞死的 StatusText。
        var observed = RunOnSta(() =>
        {
            var page = new ProjectListPage();
            var resolve = typeof(ProjectListPage).GetMethod(
                "ResolveStatusText", BindingFlags.Instance | BindingFlags.NonPublic)!;

            var nodeNames = new Dictionary<string, (string? OpenNodeName, bool IsTerminal, bool HasHistory)>
            {
                ["g1"] = ("财务审核", false, true),     // open 非终端 → 节点名
                ["g2"] = (null, false, true),            // 无 open 有历史 → 已结束
                ["g3"] = ("报告完成", true, true)        // open 终端 + Status94 → 已结束
            };
            string Resolve(short status, string? guid)
                => (string)resolve.Invoke(page, new object?[] { status, guid, nodeNames })!;

            // 状态字典兜底：无任何流程事实时使用页面真实 _statusLookup（与界面 LookupStatus 同源）
            var lookup = (Dictionary<short, string>)typeof(ProjectListPage)
                .GetField("_statusLookup", BindingFlags.Instance | BindingFlags.NonPublic)!
                .GetValue(page)!;
            var fallbackStatus = lookup.ContainsKey((short)95)
                ? (short)95
                : lookup.Count > 0 ? lookup.Keys.First() : (short)0;
            var expectedFallback = lookup.TryGetValue(fallbackStatus, out var text)
                ? text : fallbackStatus.ToString();

            return (
                openNode: Resolve((short)92, "g1"),
                historyEnded: Resolve((short)92, "g2"),
                terminalEnded: Resolve((short)94, "g3"),
                fallback: Resolve(fallbackStatus, null),
                expectedFallback);
        });

        Assert.Equal("财务审核", observed.openNode);
        Assert.Equal("已结束", observed.historyEnded);
        Assert.Equal("已结束", observed.terminalEnded);
        Assert.Equal(observed.expectedFallback, observed.fallback);
    }

    private static readonly TimeSpan StaTimeout = TimeSpan.FromSeconds(90);

    /// <summary>在 STA 线程构造页面并反射调用实例方法（同 ProjectListPageCheckboxTests 的直测模式；
    /// 本仓无 InternalsVisibleTo，页面未挂窗口也能构造）。</summary>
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
            throw new TimeoutException("STA 测试线程超时");
        if (error != null) throw new Exception("STA 测试线程异常", error);
        return result;
    }

    private sealed record ColumnInfo(string Key, string Header, object Instance);

    private static List<ColumnInfo> ReadColumnMetadata()
    {
        var field = typeof(ProjectListPage).GetField("ExportColumns", PrivateStatic);
        Assert.NotNull(field);
        var items = (IEnumerable)field!.GetValue(null)!;

        var result = new List<ColumnInfo>();
        foreach (var item in items)
        {
            var type = item.GetType();
            result.Add(new ColumnInfo(
                (string)type.GetProperty("Key")!.GetValue(item)!,
                (string)type.GetProperty("Header")!.GetValue(item)!,
                item));
        }
        return result;
    }

    private static string[] BuildExportHeaders(IReadOnlyList<string> selectedKeys)
    {
        var method = typeof(ProjectListPage).GetMethod("BuildExportHeaders", PrivateStatic);
        Assert.NotNull(method);
        return (string[])method!.Invoke(null, new object[] { selectedKeys })!;
    }
}
