using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using DevExpress.Xpf.Editors;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Services;
using QQCPA.Views.ProjectManagement;
using Xunit;

namespace QQCPA.UITests;

/// <summary>
/// 业务人员（Sys_Role.RoleID=45）在 <see cref="ProjectWindow"/> 里新建项目时的越权拦截。
/// 服务层规则已由 ProjectCustomerOwnershipTests（TC-OWNER-01..06）覆盖；本文件钉的是
/// **窗口保存路径**：SaveProject 在 _isNew 时调用 HasBusinessRole / FindForeignCustomerNames，
/// 命中外客户就弹框并 return，绝不能落库。
///
/// 触发方式沿用既有直测基建：窗口按对话框 Show 出来跑 Window_Loaded（装好下拉数据），
/// RaiseEvent(ClickEvent) 真实派发 XAML 上挂的 BtnSave_Click；模态弹窗由 MessageBoxWatcher
/// 在后台点掉（本机无合成输入）。
///
/// 与 ProjectCustomerOwnershipTests 同属 "QQCPA App" 集合（同集合串行执行），
/// 避免两边同时增删 liujw 的 RoleID=45 行造成互相干扰。角色/客户都在 finally 里清掉。
/// </summary>
[Collection("QQCPA App")]
public sealed class ProjectWindowOwnershipSaveTests
{
    private const string CustomerPrefix = "UITEST_PWOWN_";
    private static readonly TimeSpan StaTimeout = TimeSpan.FromSeconds(180);

    public ProjectWindowOwnershipSaveTests() => TestConfigBootstrap.Ensure();

    // ---------- TC-PW-OWN-01：外客户 → 弹框拦截、不落库 ----------

    [Fact(DisplayName = "TC-PW-OWN-01 业务人员为外客户创建项目被拦截且不落库")]
    public void BusinessRole_ForeignCustomer_IsBlocked()
    {
        var me = BackendSession.LoginAsTestUser().UserId;
        var otherUserId = me + 1;
        var customerIds = new List<int>();
        var roleGranted = false;
        try
        {
            CleanupLeftoverProjects();
            using (var db = new SageLightDbContext())
            {
                CleanupLeftoverCustomers(db);

                var foreign = new CustOrganization
                {
                    Name = CustomerPrefix + Guid.NewGuid().ToString("N")[..8],
                    CreateUserId = otherUserId,
                    Sales = "123", // 也不含自己 → 确定不属于当前用户
                    CreateTime = DateTime.Now,
                    Status = 1
                };
                db.CustOrganizations.Add(foreign);
                db.SaveChanges();
                customerIds.Add(foreign.CustId);
            }

            GrantBusinessRole(me);
            roleGranted = true;

            MessageBoxWatcher.DismissExisting();
            using var watcher = new MessageBoxWatcher("不能创建不属于您的客户的项目");

            var saved = RunOnSta(() =>
            {
                Session.CurrentModuleId = BackendSession.ProjectModuleId;
                var window = new ProjectWindow(); // 无参构造 = 新建态（_isNew = true）
                return RunInDialog(window, () =>
                {
                    PrepareNewProjectForm(window, customerIds[0]);

                    ((ButtonBase)window.FindName("SaveButton"))
                        .RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

                    // 拦截分支在创建事务之前 return：实体上的 ProjectId 应保持 0。
                    return (projectId: window.ProjectForTest.ProjectId,
                            name: window.ProjectForTest.Name);
                });
            });

            Assert.True(watcher.Detected,
                "未捕获到「不能创建不属于您的客户的项目」提示框；最近看到的弹窗：" +
                MessageBoxWatcher.LastSeenDialog);
            Assert.Contains("不能创建不属于您的客户的项目", watcher.Text ?? "",
                StringComparison.Ordinal);
            Assert.Equal(0, saved.projectId);
            Assert.False(string.IsNullOrWhiteSpace(saved.name),
                "保存前应按客户/年度/服务类型生成项目名称，名称不应为空");

            // 落库断言：该客户从未被任何项目引用（外客户拦截必须发生在插入之前）。
            using var checkDb = new SageLightDbContext();
            var projects = checkDb.ProjBaseInfos.AsNoTracking()
                .Select(p => new { p.ProjectId, p.Name, p.CustomerIds })
                .ToList();
            Assert.DoesNotContain(projects, p => p.Name == saved.name);
            Assert.DoesNotContain(projects, p => ParseIds(p.CustomerIds).Contains(customerIds[0]));
        }
        finally
        {
            using (var db = new SageLightDbContext())
            {
                foreach (var id in customerIds)
                {
                    var c = db.CustOrganizations.Find(id);
                    if (c != null) db.CustOrganizations.Remove(c);
                }
                db.SaveChanges();
                CleanupLeftoverCustomers(db);
            }
            CleanupLeftoverProjects();
            if (roleGranted) GrantBusinessRole(me, enabled: false);
        }
    }

    // ---------- TC-PW-OWN-02：自己的客户 → 正常保存 ----------

    [Fact(DisplayName = "TC-PW-OWN-02 业务人员为客户创建项目成功保存")]
    public void BusinessRole_OwnCustomer_IsSaved()
    {
        var me = BackendSession.LoginAsTestUser().UserId;
        var customerIds = new List<int>();
        var roleGranted = false;
        var savedProjectId = 0;
        try
        {
            CleanupLeftoverProjects();
            using (var db = new SageLightDbContext())
            {
                CleanupLeftoverCustomers(db);

                var own = new CustOrganization
                {
                    Name = CustomerPrefix + Guid.NewGuid().ToString("N")[..8],
                    CreateUserId = me, // 自己创建 → 归属自己
                    CreateTime = DateTime.Now,
                    Status = 1
                };
                db.CustOrganizations.Add(own);
                db.SaveChanges();
                customerIds.Add(own.CustId);
            }

            GrantBusinessRole(me);
            roleGranted = true;

            MessageBoxWatcher.DismissExisting();
            using var watcher = new MessageBoxWatcher("保存成功");

            var saved = RunOnSta(() =>
            {
                Session.CurrentModuleId = BackendSession.ProjectModuleId;
                var window = new ProjectWindow();
                return RunInDialog(window, () =>
                {
                    PrepareNewProjectForm(window, customerIds[0]);

                    ((ButtonBase)window.FindName("SaveButton"))
                        .RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

                    return (ProjectId: window.ProjectForTest.ProjectId,
                            ContractId: window.ProjectForTest.ContractId,
                            Name: window.ProjectForTest.Name);
                });
            });

            Assert.True(watcher.Detected,
                "未捕获到「保存成功」提示框；最近看到的弹窗：" + MessageBoxWatcher.LastSeenDialog);
            Assert.Contains("保存成功", watcher.Text ?? "", StringComparison.Ordinal);
            Assert.True(saved.ProjectId > 0, "自己的客户应允许保存，项目未落库");
            savedProjectId = saved.ProjectId;

            using (var db = new SageLightDbContext())
            {
                var row = db.ProjBaseInfos.AsNoTracking()
                    .FirstOrDefault(p => p.ProjectId == saved.ProjectId);
                Assert.NotNull(row);
                Assert.Equal(saved.Name, row!.Name);
                Assert.Contains(customerIds[0].ToString(), row.CustomerIds ?? "");
            }
        }
        finally
        {
            if (savedProjectId > 0)
            {
                using var db = new SageLightDbContext();
                var project = db.ProjBaseInfos.Find(savedProjectId);
                if (project != null)
                {
                    var contractId = project.ContractId;
                    db.ProjBaseInfos.Remove(project);
                    db.SaveChanges();
                    // 本项目自动创建的合同是孤儿，按产品删除路径一并清掉。
                    ProjectContractService.TryDeleteOrphanAutoContract(contractId, savedProjectId, db);
                }
            }
            using (var db = new SageLightDbContext())
            {
                foreach (var id in customerIds)
                {
                    var c = db.CustOrganizations.Find(id);
                    if (c != null) db.CustOrganizations.Remove(c);
                }
                db.SaveChanges();
                CleanupLeftoverCustomers(db);
            }
            CleanupLeftoverProjects();
            if (roleGranted) GrantBusinessRole(me, enabled: false);
        }
    }

    // ---------- 夹具 ----------

    /// <summary>
    /// 让新项目窗口达到「可保存」的最小表单：年度、服务类型、文号、机构、客户。
    /// 与 ReadFormIntoProject 的读取口径一致（年度 string / 服务类型 int /
    /// 文号 short? / 机构 byte?），值一律取库里现成的下拉项。
    /// </summary>
    private static void PrepareNewProjectForm(ProjectWindow window, int customerId)
    {
        var annual = (ComboBoxEdit)window.FindName("AnnualComboBox");
        annual.EditValue = DateTime.Now.Year.ToString();

        var serviceType = (ComboBoxEdit)window.FindName("ServiceTypeComboBox");
        var firstServiceType = ((IEnumerable)serviceType.ItemsSource)
            .Cast<SysFileDictionary>().First();
        serviceType.EditValue = firstServiceType.FileDictionaryId;

        var reference = (ComboBoxEdit)window.FindName("ReferenceComboBox");
        var firstReference = ((IEnumerable)reference.ItemsSource)
            .Cast<SysReferenceNumber>().FirstOrDefault();
        if (firstReference != null) reference.EditValue = firstReference.ReferenceId;

        var institution = (ComboBoxEdit)window.FindName("InstitutionComboBox");
        var firstInstitution = ((IEnumerable)institution.ItemsSource)
            .Cast<SysInstitution>().FirstOrDefault();
        if (firstInstitution != null) institution.EditValue = firstInstitution.InstitutionId;

        var customers = (ComboBoxEdit)window.FindName("CustomerComboBox");
        var customer = ((IEnumerable)customers.ItemsSource)
            .Cast<CustOrganization>().First(c => c.CustId == customerId);
        customers.SelectedItems.Add(customer);
    }

    /// <summary>
    /// 把窗口按对话框 Show 出来，再在 ApplicationIdle（Window_Loaded 的下拉数据装好之后）
    /// 执行测试动作并关窗。必须 ShowDialog 而不能只 RaiseEvent(Loaded)+Close：
    /// SaveProject 成功后 _hasSavedChanges=true，OnClosing 会写 DialogResult，
    /// 非对话框窗口上这行会抛 InvalidOperationException（实测）。
    /// </summary>
    private static T RunInDialog<T>(ProjectWindow window, Func<T> action)
    {
        T result = default!;
        Exception? error = null;
        window.Dispatcher.BeginInvoke(new Action(() =>
        {
            try { result = action(); }
            catch (Exception ex) { error = ex; }
            finally
            {
                try { window.Close(); }
                catch (Exception ex) { error ??= ex; }
            }
        }), DispatcherPriority.ApplicationIdle);

        window.ShowDialog();
        if (error is not null) ExceptionDispatchInfo.Capture(error).Throw();
        return result;
    }

    /// <summary>增删 liujw 的 RoleID=45 行（先删残留，避免主键重复；enabled=false 即清理）。</summary>
    private static void GrantBusinessRole(int userId, bool enabled = true)
    {
        using var db = new SageLightDbContext();
        var rows = db.SysUserRoles
            .Where(r => r.UserId == userId && r.RoleId == ProjectCustomerOwnershipService.BusinessRoleId)
            .ToList();
        if (rows.Count > 0) db.SysUserRoles.RemoveRange(rows);
        if (enabled)
            db.SysUserRoles.Add(new SysUserRole
            {
                UserId = userId,
                RoleId = ProjectCustomerOwnershipService.BusinessRoleId
            });
        db.SaveChanges();
    }

    /// <summary>
    /// 清理历史失败运行残留的项目（名称统一带 UITEST_PWOWN_ 前缀）。
    /// 删除走产品同款路径：先删项目，再清孤立的自动合同（否则合同行会一直留着）。
    /// </summary>
    private static void CleanupLeftoverProjects()
    {
        using var db = new SageLightDbContext();
        var projects = db.ProjBaseInfos
            .Where(p => p.Name.StartsWith(CustomerPrefix))
            .ToList();
        foreach (var project in projects)
        {
            var contractId = project.ContractId;
            db.ProjBaseInfos.Remove(project);
            db.SaveChanges();
            ProjectContractService.TryDeleteOrphanAutoContract(contractId, project.ProjectId, db);
        }
    }

    private static void CleanupLeftoverCustomers(SageLightDbContext db)
    {
        var leftovers = db.CustOrganizations
            .Where(c => c.Name.StartsWith(CustomerPrefix))
            .ToList();
        if (leftovers.Count == 0) return;
        db.CustOrganizations.RemoveRange(leftovers);
        db.SaveChanges();
    }

    private static HashSet<int> ParseIds(string? ids)
    {
        var set = new HashSet<int>();
        if (string.IsNullOrEmpty(ids)) return set;
        foreach (var part in ids.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries))
            if (int.TryParse(part.Trim(), out var id)) set.Add(id);
        return set;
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
                SynchronizationContext.SetSynchronizationContext(
                    new System.Windows.Threading.DispatcherSynchronizationContext(
                        System.Windows.Threading.Dispatcher.CurrentDispatcher));
                result = action();
            }
            catch (Exception ex) { error = ex; }
            finally { done.Set(); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        if (!done.Wait(StaTimeout))
            throw new TimeoutException(
                $"STA 线程未在 {StaTimeout.TotalSeconds:0} 秒内完成；最近弹窗：" +
                MessageBoxWatcher.LastSeenDialog);
        if (error is not null)
            ExceptionDispatchInfo.Capture(error).Throw();
        return result;
    }
}
