using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using DevExpress.Xpf.Core;
using Xunit;

namespace QQCPA.UITests;

/// <summary>主菜单二级图标映射：项目报告（003007）必须有 DevExpress 内置 SVG，
/// 且该资源路径在 26.1 中确实存在（写错路径时 DXImageExtension 只会返回 null 并回退 PNG，
/// 表现为“菜单没图标”）。</summary>
[Collection("QQCPA Backend")]
public sealed class MainWindowMenuIconTests
{
    private static readonly TimeSpan StaTimeout = TimeSpan.FromSeconds(60);

    [Fact(DisplayName = "TC-MENUICON-01 项目报告菜单映射到可加载的 bo_report.svg")]
    public void ProjectReportMenu_HasLoadableSvgIcon()
    {
        var field = typeof(MainWindow).GetField("ModuleDevExpressIcons",
            BindingFlags.NonPublic | BindingFlags.Static);
        Assert.NotNull(field);

        var map = (Dictionary<string, string>)field!.GetValue(null)!;
        Assert.True(map.TryGetValue("003007", out var iconPath),
            "003007（项目报告）应配置 DevExpress 内置 SVG 图标");
        Assert.False(string.IsNullOrWhiteSpace(iconPath));
        Assert.Contains("bo_report.svg", iconPath);

        var source = RunOnSta(() =>
            new DXImageExtension(iconPath).ProvideValue(null) as ImageSource);

        Assert.NotNull(source);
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
