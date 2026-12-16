using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Views.PersonnelManagement;
using System;
using System.Collections.Generic;
using System.Threading;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>
/// 通知通告页权限门禁（设计 2026-12-16 §2）：
/// 「新增通知」「编辑」按 005004 模块权限位 CanCreate/CanModify 启用/禁用
/// （与 ProjectListPage.SetToolbar 同语义：未登录放行 = 调试/离线模式）。
///
/// in-proc 直测（STA 线程 new InfoListPage()，模式同 ProjectListPageCheckboxTests；
/// 不用 FlaUI——按钮启用态直接读控件属性）。Session 是静态的，用例自还原。
/// </summary>
[Collection("QQCPA Backend")]
public class InfoListPagePermissionTests : IDisposable
{
    private readonly ITestOutputHelper _out;

    private readonly Func<SysInformation, bool> _origOpenEdit;
    private readonly Action<SysInformation> _origOpenDetail;

    public InfoListPagePermissionTests(ITestOutputHelper output)
    {
        _out = output;
        _origOpenEdit = InfoListPage.OpenEditDialog;
        _origOpenDetail = InfoListPage.OpenDetailDialog;
        BackendSession.LoginAsTestUser();
    }

    public void Dispose()
    {
        InfoListPage.OpenEditDialog = _origOpenEdit;
        InfoListPage.OpenDetailDialog = _origOpenDetail;
        Session.Clear();
    }

    private (bool addEnabled, bool editEnabled) NewPageButtons()
        => RunOnSta(() =>
        {
            var page = new InfoListPage();
            return (page.BtnAddForTest.IsEnabled, page.BtnEditForTest.IsEnabled);
        });

    [Fact(DisplayName = "TC-INFO-01 无新增/修改权限位：新增通知与编辑按钮都禁用")]
    public void TC_INFO_01_ButtonsDisabledWithoutPermission()
    {
        Session.RolePermissions["005004"] = new ModuleAccess(true, false, false, false, false);
        var (add, edit) = NewPageButtons();
        _out.WriteLine($"BtnAdd.IsEnabled={add}，BtnEdit.IsEnabled={edit}");
        Assert.False(add);
        Assert.False(edit);
    }

    [Fact(DisplayName = "TC-INFO-02 有新增+修改权限位：两按钮可用")]
    public void TC_INFO_02_ButtonsEnabledWithPermission()
    {
        Session.RolePermissions["005004"] = new ModuleAccess(true, true, true, false, false);
        var (add, edit) = NewPageButtons();
        _out.WriteLine($"BtnAdd.IsEnabled={add}，BtnEdit.IsEnabled={edit}");
        Assert.True(add);
        Assert.True(edit);
    }

    [Fact(DisplayName = "TC-INFO-03 未登录：按钮可用（调试/离线放行，同项目列表语义）")]
    public void TC_INFO_03_ButtonsEnabledWhenLoggedOut()
    {
        Session.Clear();
        var (add, edit) = NewPageButtons();
        Assert.True(add);
        Assert.True(edit);
    }

    [Fact(DisplayName = "TC-INFO-06 FireDingTalkNotification：服务构造抛异常也不向调用方传播（保存结果不受影响）")]
    public void TC_INFO_06_FireWrapperSwallowsFactoryException()
    {
        var ex = Record.Exception(() => InfoListEditWindow.FireDingTalkNotification(
            () => throw new InvalidOperationException("测试：服务构造失败"),
            "211", 211, "标题", "内容"));
        Assert.Null(ex);
    }

    [Fact(DisplayName = "TC-INFO-04 无修改权限：行双击走详情弹窗，不进编辑窗")]
    public void TC_INFO_04_DoubleClickWithoutModifyOpensDetail()
    {
        Session.RolePermissions["005004"] = new ModuleAccess(true, true, false, false, false);
        var detailCalls = 0;
        var editCalls = 0;
        InfoListPage.OpenDetailDialog = _ => detailCalls++;
        InfoListPage.OpenEditDialog = _ => { editCalls++; return false; };

        RunOnSta(() =>
        {
            var page = new InfoListPage();
            page.HandleDoubleClick(new SysInformation { InformationId = 1, Title = "t", Information = "x" });
            return true;
        });

        _out.WriteLine($"detailCalls={detailCalls}，editCalls={editCalls}");
        Assert.Equal(1, detailCalls);
        Assert.Equal(0, editCalls);
    }

    [Fact(DisplayName = "TC-INFO-05 有修改权限：行双击走编辑窗，不进详情弹窗")]
    public void TC_INFO_05_DoubleClickWithModifyOpensEditor()
    {
        Session.RolePermissions["005004"] = new ModuleAccess(true, false, true, false, false);
        var detailCalls = 0;
        var editCalls = 0;
        InfoListPage.OpenDetailDialog = _ => detailCalls++;
        InfoListPage.OpenEditDialog = _ => { editCalls++; return false; };

        RunOnSta(() =>
        {
            var page = new InfoListPage();
            page.HandleDoubleClick(new SysInformation { InformationId = 1, Title = "t", Information = "x" });
            return true;
        });

        _out.WriteLine($"detailCalls={detailCalls}，editCalls={editCalls}");
        Assert.Equal(0, detailCalls);
        Assert.Equal(1, editCalls);
    }

    private static T RunOnSta<T>(Func<T> action)
    {
        T result = default!;
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try { result = action(); }
            catch (Exception ex) { error = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join(TimeSpan.FromSeconds(60));
        if (error != null)
            throw new InvalidOperationException("STA 线程执行失败：" + error.Message, error);
        return result;
    }
}
