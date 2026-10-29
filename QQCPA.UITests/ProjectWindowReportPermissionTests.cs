using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using DevExpress.Xpf.Core;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Views.ProjectManagement;
using Xunit;

namespace QQCPA.UITests;

/// <summary>报告页独立编辑态/权限位的窗口级回归：
/// 只有 CanCreate 或只有 CanDelete 的角色也必须能使用对应按钮，而不必先拥有 CanModify。
/// 无修改权限时表单控件必须 IsEnabled=false（灰显），不能只是 IsReadOnly——白底看着能改。</summary>
[Collection("QQCPA Backend")]
public class ProjectWindowReportPermissionTests
{
    private const int NotStartProjectId = 33336;   // 状态 90，不受“当前处理人”限制
    private static readonly TimeSpan StaTimeout = TimeSpan.FromSeconds(180);

    private static ModuleAccess ModifyAccess =>
        new(CanLook: true, CanCreate: true, CanModify: true, CanDelete: true, CanManage: false);

    [Fact(DisplayName = "TC-PWREPORT-01 只有新增权限：添加可用，删除/保存/顶部修改不可用")]
    public void CanCreateOnly_ReportButtons()
    {
        var state = RunOnSta(WithReportPermissions(
            new ModuleAccess(CanLook: true, CanCreate: true, CanModify: false, CanDelete: false, CanManage: false)));

        Assert.True(state.Add, "CanCreate 用户应能添加报告");
        Assert.False(state.Delete);
        Assert.False(state.Save);      // 未进入报告编辑态
        Assert.False(state.Modify);    // 顶部“修改”仍按 CanModify
    }

    [Fact(DisplayName = "TC-PWREPORT-02 只有删除权限：删除可用，添加/保存/顶部修改不可用")]
    public void CanDeleteOnly_ReportButtons()
    {
        var state = RunOnSta(WithReportPermissions(
            new ModuleAccess(CanLook: true, CanCreate: false, CanModify: false, CanDelete: true, CanManage: false)));

        Assert.False(state.Add);
        Assert.True(state.Delete, "CanDelete 用户应能删除报告");
        Assert.False(state.Save);
        Assert.False(state.Modify);
    }

    [Fact(DisplayName = "TC-PWREPORT-03 无修改权限：报告表单控件灰显")]
    public void NoModifyPermission_ReportFieldsGreyed()
    {
        var state = RunOnSta(WithReportPermissions(
            new ModuleAccess(CanLook: true, CanCreate: false, CanModify: false, CanDelete: false, CanManage: false)));

        Assert.False(state.SubNumber, "无权限时“子编号”应灰显");
        Assert.False(state.ReportNum, "无权限时“报告份数”应灰显");
        Assert.False(state.SignSelect, "无权限时“选择签字人”应灰显");
        Assert.False(state.ServiceSelect, "无权限时“选择服务单位”应灰显");
        Assert.False(state.Add);
        Assert.False(state.Delete);
    }

    [Fact(DisplayName = "TC-PWREPORT-04 有修改权限：未点“修改”时灰显，进入报告编辑态后恢复可编辑")]
    public void ModifyPermission_GreyedUntilEditMode()
    {
        var readOnly = RunOnSta(WithReportPermissions(ModifyAccess));
        Assert.False(readOnly.SubNumber, "未进入报告编辑态时表单应灰显");
        Assert.False(readOnly.ReportNum);
        Assert.False(readOnly.SignSelect);
        Assert.False(readOnly.ServiceSelect);

        var editing = RunOnSta(WithReportPermissions(ModifyAccess, enterReportEditMode: true));
        Assert.True(editing.SubNumber, "进入报告编辑态后“子编号”应可编辑");
        Assert.True(editing.ReportNum, "进入报告编辑态后“报告份数”应可编辑");
        Assert.True(editing.SignSelect, "进入报告编辑态后“选择签字人”应可用");
        Assert.True(editing.ServiceSelect, "进入报告编辑态后“选择服务单位”应可用");
    }

    private static Func<(bool Add, bool Delete, bool Save, bool Modify,
        bool SubNumber, bool ReportNum, bool SignSelect, bool ServiceSelect)>
        WithReportPermissions(ModuleAccess access, bool enterReportEditMode = false) =>
        () =>
        {
            BackendSession.LoginAsTestUser();
            var oldUser = Session.CurrentUser;
            var oldModule = Session.CurrentModuleId;
            var oldPermissions = Session.RolePermissions;
            try
            {
                using var db = new SageLightDbContext();
                // 测试账号 liujw 是超级角色，会绕过权限位；换成无超级/项目修改角色的普通用户。
                Session.CurrentUser = db.SysUsers.AsNoTracking().First(u => u.LoginName == "aib");
                Session.CurrentModuleId = "003002";
                Session.RolePermissions = new Dictionary<string, ModuleAccess>
                {
                    ["003002002"] = access
                };

                var project = db.ProjBaseInfos.AsNoTracking()
                    .First(p => p.ProjectId == NotStartProjectId);

                var window = new ProjectWindow(project);
                window.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
                try
                {
                    // 切到“报告信息”页签，让 CurrentSubModuleId = 002
                    var tabs = (DXTabControl)window.FindName("ProjectTabControl");
                    var reportTab = tabs.Items.OfType<DXTabItem>()
                        .First(t => t.Header?.ToString() == "报告信息");
                    tabs.SelectedItem = reportTab;

                    if (enterReportEditMode)
                    {
                        // 与 ProjectWindowBasicInfoTests 同法：直接派发 Click 走 BtnModify_Click
                        var modify = (ButtonBase)window.FindName("ModifyButton");
                        modify.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                    }

                    bool IsOn(string name) => ((UIElement)window.FindName(name)).IsEnabled;

                    return (
                        Add: IsOn("AddReportBtn"),
                        Delete: IsOn("DeleteReportBtn"),
                        Save: IsOn("SaveReportBtn"),
                        Modify: IsOn("ModifyButton"),
                        SubNumber: IsOn("ReportSubNumberTextBox"),
                        ReportNum: IsOn("ReportNumTextBox"),
                        SignSelect: IsOn("SelectReportSignBtn"),
                        ServiceSelect: IsOn("SelectReportServiceBtn"));
                }
                finally { window.Close(); }
            }
            finally
            {
                Session.CurrentUser = oldUser;
                Session.CurrentModuleId = oldModule;
                Session.RolePermissions = oldPermissions;
            }
        };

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
        thread.Start();
        if (!done.Wait(StaTimeout))
            throw new TimeoutException("STA 测试线程超时");
        if (error != null) throw new Exception("STA 测试线程异常", error);
        return result;
    }
}
