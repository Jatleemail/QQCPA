using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using DevExpress.Xpf.Editors;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Models;
using QQCPA.Views.SystemManagement;
using Xunit;

namespace QQCPA.UITests;

/// <summary>
/// 项目编号规则窗口的「服务类型」下拉（与 ProjectWindow / 列表页同一根因，第三处）。
///
/// 老系统对应页绑的是 DictionaryModel.Instance.ServiceSystemLevel2
/// （老 ProjectNumberPage.xaml.cs:118），也就是服务体系字典的 Level 2。
/// 本仓此前写成 <c>FileType == "Service" || d.FileType == "ServiceType"</c> —— 这两个值
/// 在库里一行都没有（全表只有 ServiceSystem），于是主查询恒空，**静默回落到
/// <c>Take(200)</c> 全表**：下拉里列的是 142 行拍平数据（一/三/四级混在一起）。
///
/// 数据侧：Proj_NumberRule 共 647 行，凡是能对上字典的一律指向 Level 2 节点，
/// 与 Proj_BaseInfo.ServiceTypeID 同一层级，所以这里必须也取 Level 2 才对得上。
/// </summary>
[Collection("QQCPA Backend")]
public class ProjectNumberRuleServiceTypeTests
{
    private const int AuditServiceTypeId = 5;              // 审计（Level 2）
    private const int VerifyCapitalServiceTypeId = 27;     // 验资（Level 2）
    private const int FinanceReportSubId = 6;              // 财务报表审计（Level 3，不该出现）
    private static readonly TimeSpan StaTimeout = TimeSpan.FromSeconds(120);

    public ProjectNumberRuleServiceTypeTests() => TestConfigBootstrap.Ensure();

    [Fact(DisplayName = "TC-PNRSUB-01 项目编号规则的服务类型下拉只含 Level 2，不是 Take(200) 全表回落")]
    public void ServiceTypeCombo_ListsLevel2Only()
    {
        var s = RunOnSta(() =>
        {
            BackendSession.LoginAsTestUser();
            var window = new ProjectNumberEditWindow();
            var all = Items(Combo(window, "CmbServiceType")).Cast<SysFileDictionary>().ToList();

            // 首个是 <无> 占位项（FileDictionaryId=0），字典层级断言要把它排除
            var placeholder = all.Where(d => d.FileDictionaryId == 0).ToList();
            var real = all.Where(d => d.FileDictionaryId != 0).ToList();

            int expectedLevel2;
            using (var db = new SageLightDbContext())
                expectedLevel2 = db.SysFileDictionaries.Count(d => d.FileType == "ServiceSystem" && d.Level == 2);

            return (placeholderCount: placeholder.Count,
                count: real.Count, expectedLevel2,
                allLevel2: real.All(d => d.Level == 2),
                hasAudit: real.Any(d => d.FileDictionaryId == AuditServiceTypeId),
                hasVerifyCapital: real.Any(d => d.FileDictionaryId == VerifyCapitalServiceTypeId),
                hasTopCategory: real.Any(d => d.Name == "鉴证业务"),
                hasLevel3: real.Any(d => d.FileDictionaryId == FinanceReportSubId),
                offending: string.Join(",", real.Where(d => d.Level != 2)
                    .Take(5).Select(d => $"{d.Name}(L{d.Level})")));
        });

        Assert.Equal(1, s.placeholderCount);   // <无> 占位项保留
        Assert.True(s.count > 0, "服务类型下拉不应为空");
        Assert.Equal(s.expectedLevel2, s.count);   // 恰好是 Level 2 的条数，不是 Take(200) 的 142
        Assert.True(s.allLevel2, $"只应含 Level 2 节点，混进来的有 [{s.offending}]");
        Assert.True(s.hasAudit, "应包含「审计」");
        Assert.True(s.hasVerifyCapital, "应包含「验资」");
        Assert.False(s.hasTopCategory, "不应包含一级分类「鉴证业务」");
        Assert.False(s.hasLevel3, "不应包含三级节点「财务报表审计」");
    }

    private static ComboBoxEdit Combo(FrameworkElement host, string name)
    {
        var combo = host.FindName(name) as ComboBoxEdit;
        Assert.NotNull(combo);
        return combo!;
    }

    private static IList Items(ComboBoxEdit combo) =>
        combo.ItemsSource as IList ?? new ArrayList();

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
        if (error is not null) ExceptionDispatchInfo.Capture(error).Throw();
        return result;
    }
}
