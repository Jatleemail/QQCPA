using QQCPA.Data;
using QQCPA.Helpers;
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

    public InfoListPagePermissionTests(ITestOutputHelper output)
    {
        _out = output;
        BackendSession.LoginAsTestUser();
    }

    public void Dispose() => Session.Clear();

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
