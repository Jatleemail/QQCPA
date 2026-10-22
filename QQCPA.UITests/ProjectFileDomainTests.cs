using QQCPA.Controls;
using QQCPA.Services;
using System;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using Xunit;

namespace QQCPA.UITests;

/// <summary>行的域决定可做的操作（spec 2026-10-04 §7：历史域退役，收敛为 Managed + Chat）。</summary>
[Collection("QQCPA Backend")]
public class ProjectFileDomainTests
{
    private static readonly TimeSpan StaTimeout = TimeSpan.FromSeconds(60);

    public ProjectFileDomainTests() => TestConfigBootstrap.Ensure();

    [Fact(DisplayName = "TC-PFDOM-01 下载可用性：选中即可下载（历史域已退役）")]
    public void CanDownloadRow_Rule()
    {
        Assert.False(ProjectFilePanel.CanDownloadRow(null));                                   // 未选中
        Assert.True(ProjectFilePanel.CanDownloadRow(Vm(FileDomain.Managed)));
        Assert.True(ProjectFilePanel.CanDownloadRow(Vm(FileDomain.Chat)));
    }

    [Fact(DisplayName = "TC-PFDOM-02 删除可用性：仅管理行 + 有权限（含未选中）")]
    public void CanDeleteRow_Rule()
    {
        Assert.False(ProjectFilePanel.CanDeleteRow(null, true));                               // 未选中
        Assert.True(ProjectFilePanel.CanDeleteRow(Vm(FileDomain.Managed), true));
        Assert.False(ProjectFilePanel.CanDeleteRow(Vm(FileDomain.Managed), false));
        Assert.False(ProjectFilePanel.CanDeleteRow(Vm(FileDomain.Chat), true));                // 聊天行只读
    }

    [Fact(DisplayName = "TC-PFDOM-03 上传门控：聊天域不可上传，即使有权限")]
    public void CanUploadHere_Rule()
    {
        Assert.True(ProjectFilePanel.CanUploadHere(true, FileDomain.Managed));
        Assert.False(ProjectFilePanel.CanUploadHere(false, FileDomain.Managed));
        Assert.False(ProjectFilePanel.CanUploadHere(true, FileDomain.Chat));
    }

    [Fact(DisplayName = "TC-PFDOM-06 报告文件夹路径识别：只认报告信息/报告修改两类")]
    public void IsReportFolderPath_Rule()
    {
        Assert.True(ProjectFilePanel.IsReportFolderPath("历史文件/报告信息 # 123"));
        Assert.True(ProjectFilePanel.IsReportFolderPath("历史文件/报告修改 # 456/子目录"));
        Assert.False(ProjectFilePanel.IsReportFolderPath("历史文件/基本信息"));
        Assert.False(ProjectFilePanel.IsReportFolderPath("报告信息 # 123"));   // 必须在历史文件下
        Assert.False(ProjectFilePanel.IsReportFolderPath(""));
        Assert.False(ProjectFilePanel.IsReportFolderPath(null));
    }

    [Fact(DisplayName = "TC-PFDOM-07 报告文件夹上传：群成员可传，其他路径仍看 CanManage，聊天域不可传")]
    public void CanUploadHere_ReportFolderRule()
    {
        Assert.True(ProjectFilePanel.CanUploadHere(false, FileDomain.Managed, true, true));
        Assert.True(ProjectFilePanel.CanUploadHere(true, FileDomain.Managed, false, false));
        Assert.False(ProjectFilePanel.CanUploadHere(false, FileDomain.Managed, false, true));
        Assert.False(ProjectFilePanel.CanUploadHere(false, FileDomain.Managed, true, false));
        Assert.False(ProjectFilePanel.CanUploadHere(false, FileDomain.Chat, true, true));
    }

    [Fact(DisplayName = "TC-PFDOM-08 报告文件夹上传受项目状态约束：完成/结束/终止禁止")]
    public void StatusAllowsReportFolderUpload_Rule()
    {
        Assert.True(ProjectFilePanel.StatusAllowsReportFolderUpload(90));   // NotStart
        Assert.True(ProjectFilePanel.StatusAllowsReportFolderUpload(92));   // Process
        Assert.True(ProjectFilePanel.StatusAllowsReportFolderUpload(93));   // Verify
        Assert.False(ProjectFilePanel.StatusAllowsReportFolderUpload(94));  // Complete
        Assert.False(ProjectFilePanel.StatusAllowsReportFolderUpload(95));  // Finish
        Assert.False(ProjectFilePanel.StatusAllowsReportFolderUpload(96));  // Abort
        Assert.False(ProjectFilePanel.StatusAllowsReportFolderUpload(null));
    }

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
