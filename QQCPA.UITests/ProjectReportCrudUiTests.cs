using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Views.ProjectManagement;
using Xunit;

namespace QQCPA.UITests;

/// <summary>
/// 项目报告列表页工具栏 + 新建报告窗口的窗口级回归：
/// 新建时必须先选项目，并把所选项目的客户显示出来（没有客户也要有字段）；
/// 列表页“新增/修改/删除”按 003002002 权限位启用。
/// </summary>
[Collection("QQCPA Backend")]
public sealed class ProjectReportCrudUiTests
{
    private static readonly TimeSpan StaTimeout = TimeSpan.FromSeconds(180);

    public ProjectReportCrudUiTests() => TestConfigBootstrap.Ensure();

    [Fact(DisplayName = "TC-RPTNEW-01 新建报告选项目后回填项目名称/编号/客户，保存可用")]
    public void NewReport_SelectProject_FillsCustomerAndEnableSave()
    {
        BackendSession.LoginAsTestUser();

        int projectId = 0;
        string customerName = "";
        string projectNumber = "";
        try
        {
            using (var db = new SageLightDbContext())
            {
                var customer = db.CustOrganizations.AsNoTracking()
                    .Where(c => c.Name != null && c.Name != "")
                    .OrderBy(c => c.CustId).First();
                customerName = customer.Name;

                var project = CreateProject(db, "UITEST_新建报告_" + Guid.NewGuid().ToString("N")[..8],
                    customerIds: customer.CustId.ToString());
                projectId = project.ProjectId;
                // 项目编号可能是库端触发器/默认规则生成的，以落库后的值为准。
                projectNumber = db.ProjBaseInfos.AsNoTracking()
                    .Where(p => p.ProjectId == projectId)
                    .Select(p => p.ProjectNumber)
                    .First() ?? "";
            }

            var s = RunOnSta(() =>
            {
                var window = new ProjectReportWindow();
                window.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
                try
                {
                    window.SelectProjectForTest(projectId);

                    return (
                        ProjectName: ((DevExpress.Xpf.Editors.TextEdit)window.FindName("ProjectNameTextBox")).Text,
                        Customer: ((DevExpress.Xpf.Editors.TextEdit)window.FindName("ProjectCustomerTextBox")).Text,
                        Number: ((DevExpress.Xpf.Editors.TextEdit)window.FindName("ReportProjectNumberTextBox")).Text,
                        SelectVisible: ((UIElement)window.FindName("SelectProjectButton")).Visibility
                            == Visibility.Visible,
                        Save: ((UIElement)window.FindName("SaveButton")).IsEnabled,
                        FileHostVisible: ((UIElement)window.FindName("ReportFileHost")).Visibility
                            == Visibility.Visible);
                }
                finally { window.Close(); }
            });

            Assert.False(string.IsNullOrWhiteSpace(s.ProjectName), "选项目后项目名称应回填");
            Assert.Contains(customerName, s.Customer);
            Assert.Equal(projectNumber, s.Number);
            Assert.True(s.SelectVisible, "新建态应显示项目选择按钮");
            Assert.True(s.Save, "选完项目且状态允许时保存按钮应可用");
            Assert.False(s.FileHostVisible, "未保存的新报告不应显示报告文件面板");
        }
        finally
        {
            using var db = new SageLightDbContext();
            var p = db.ProjBaseInfos.Find(projectId);
            if (p != null) db.ProjBaseInfos.Remove(p);
            db.SaveChanges();
        }
    }

    [Fact(DisplayName = "TC-RPTNEW-02 项目没有客户时客户字段仍显示「（无客户）」")]
    public void NewReport_ProjectWithoutCustomer_ShowsPlaceholder()
    {
        BackendSession.LoginAsTestUser();

        int projectId = 0;
        try
        {
            using (var db = new SageLightDbContext())
            {
                var project = CreateProject(db, "UITEST_无客户_" + Guid.NewGuid().ToString("N")[..8],
                    customerIds: null);
                projectId = project.ProjectId;
            }

            var customer = RunOnSta(() =>
            {
                var window = new ProjectReportWindow();
                window.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
                try
                {
                    window.SelectProjectForTest(projectId);
                    return ((DevExpress.Xpf.Editors.TextEdit)window.FindName("ProjectCustomerTextBox")).Text;
                }
                finally { window.Close(); }
            });

            Assert.Equal("（无客户）", customer);
        }
        finally
        {
            using var db = new SageLightDbContext();
            var p = db.ProjBaseInfos.Find(projectId);
            if (p != null) db.ProjBaseInfos.Remove(p);
            db.SaveChanges();
        }
    }

    [Fact(DisplayName = "TC-RPTTOOL-01 列表页工具栏按 003002002 新增权限位启用「新增」")]
    public void ListToolbar_NewButton_FollowsCreatePermission()
    {
        BackendSession.LoginAsTestUser();

        var (withCreate, withoutCreate) = RunOnSta(() =>
        {
            var oldUser = Session.CurrentUser;
            var oldModule = Session.CurrentModuleId;
            var oldPermissions = Session.RolePermissions;
            try
            {
                using var db = new SageLightDbContext();
                Session.CurrentUser = db.SysUsers.AsNoTracking().First(u => u.LoginName == "aib");
                Session.CurrentModuleId = "003007";

                bool Snapshot(ModuleAccess? access)
                {
                    Session.RolePermissions = access == null
                        ? new Dictionary<string, ModuleAccess>()
                        : new Dictionary<string, ModuleAccess> { ["003002002"] = access };

                    var page = new ProjectReportListPage();
                    page.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
                    try
                    {
                        return ((UIElement)page.FindName("NewButton")).IsEnabled;
                    }
                    finally
                    {
                        page.RaiseEvent(new RoutedEventArgs(FrameworkElement.UnloadedEvent));
                    }
                }

                var allowed = Snapshot(new ModuleAccess(
                    CanLook: true, CanCreate: true, CanModify: false, CanDelete: false, CanManage: false));
                var denied = Snapshot(new ModuleAccess(
                    CanLook: true, CanCreate: false, CanModify: false, CanDelete: false, CanManage: false));
                return (allowed, denied);
            }
            finally
            {
                Session.CurrentUser = oldUser;
                Session.CurrentModuleId = oldModule;
                Session.RolePermissions = oldPermissions;
            }
        });

        Assert.True(withCreate, "有 CanCreate 时「新增」应可用");
        Assert.False(withoutCreate, "无 CanCreate 时「新增」应灰显");
    }

    private static ProjBaseInfo CreateProject(SageLightDbContext db, string name,
        string? customerIds, string? projectNumber = null)
    {
        var project = new ProjBaseInfo
        {
            Name = name,
            InstitutionId = 1,
            ReferenceId = 1,
            Annual = "2026",
            ServiceTypeId = 5,
            CreateTime = DateTime.Now,
            Status = 90,
            CustomerIds = customerIds,
            ProjectNumber = projectNumber
        };
        db.ProjBaseInfos.Add(project);
        db.SaveChanges();
        return project;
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
