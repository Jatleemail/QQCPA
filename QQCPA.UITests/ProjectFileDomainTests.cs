using QQCPA.Controls;
using QQCPA.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Xunit;

namespace QQCPA.UITests;

/// <summary>spec 2026-09-19 §6/§8：行的域决定可做的操作；导航栈带域。</summary>
[Collection("QQCPA Backend")]
public class ProjectFileDomainTests
{
    private static readonly TimeSpan StaTimeout = TimeSpan.FromSeconds(60);

    public ProjectFileDomainTests() => TestConfigBootstrap.Ensure();

    // ---------- 纯规则（无 UI、无 DB） ----------

    [Fact(DisplayName = "TC-PFDOM-01 下载可用性：仅历史行不可下载（含未选中）")]
    public void CanDownloadRow_Rule()
    {
        Assert.False(ProjectFilePanel.CanDownloadRow(null));                                   // 未选中
        Assert.True(ProjectFilePanel.CanDownloadRow(Vm(FileDomain.Managed)));
        Assert.True(ProjectFilePanel.CanDownloadRow(Vm(FileDomain.Chat)));
        Assert.False(ProjectFilePanel.CanDownloadRow(Vm(FileDomain.Historical)));
    }

    [Fact(DisplayName = "TC-PFDOM-02 删除可用性：仅管理行 + 有权限（含未选中）")]
    public void CanDeleteRow_Rule()
    {
        Assert.False(ProjectFilePanel.CanDeleteRow(null, true));                               // 未选中
        Assert.True(ProjectFilePanel.CanDeleteRow(Vm(FileDomain.Managed), true));
        Assert.False(ProjectFilePanel.CanDeleteRow(Vm(FileDomain.Managed), false));
        Assert.False(ProjectFilePanel.CanDeleteRow(Vm(FileDomain.Chat), true));                // 聊天行只读
        Assert.False(ProjectFilePanel.CanDeleteRow(Vm(FileDomain.Historical), true));
    }

    [Fact(DisplayName = "TC-PFDOM-03 上传门控：聊天域不可上传，即使有权限")]
    public void CanUploadHere_Rule()
    {
        Assert.True(ProjectFilePanel.CanUploadHere(true, FileDomain.Managed));
        Assert.False(ProjectFilePanel.CanUploadHere(false, FileDomain.Managed));
        Assert.False(ProjectFilePanel.CanUploadHere(true, FileDomain.Chat));
        Assert.False(ProjectFilePanel.CanUploadHere(true, FileDomain.Historical));
    }

    [Fact(DisplayName = "TC-PFDOM-04 IsHistorical 由 Domain 派生")]
    public void IsHistorical_DerivesFromDomain()
    {
        Assert.True(Vm(FileDomain.Historical).IsHistorical);
        Assert.False(Vm(FileDomain.Managed).IsHistorical);
        Assert.False(Vm(FileDomain.Chat).IsHistorical);
    }

    // ---------- 面板默认态（无窗口直测） ----------

    [Fact(DisplayName = "TC-PFDOM-05 新建面板默认域为 Managed、返回上级禁用")]
    public void FreshPanel_DefaultsToManaged()
    {
        var state = RunOnSta(() =>
        {
            var panel = new ProjectFilePanel();
            return (panel.CurrentDomain,
                    ((FrameworkElement)panel.FindName("UpBtn")).IsEnabled,
                    ((System.Windows.Controls.ItemsControl)panel.FindName("Breadcrumb")).Items.Count);
        });

        Assert.Equal(FileDomain.Managed, state.Item1);
        Assert.False(state.Item2);
        Assert.Equal(1, state.Item3);   // 只有「项目根」一段
    }

    private static FilePanelItemVm Vm(FileDomain domain) => new()
    {
        Name = "x", RelativePath = "x", Domain = domain, FileSize = 1,
    };

    /// <summary>STA 线程 + DispatcherSynchronizationContext（与 ProjectWindowFilePanelTests 同构，同步动作版）。</summary>
    private T RunOnSta<T>(Func<T> action)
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
        if (error is not null) throw new InvalidOperationException("STA 动作抛出", error);
        return result;
    }
}
