using System;
using System.Collections;
using System.Linq;
using System.Runtime.ExceptionServices;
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
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>
/// 项目信息界面 CRUD（ProjectWindow 窗口级 STA 直测）：真实窗口 + 真实表单控件 +
/// 真实保存/删除按钮处理器，覆盖新增（自动编号/自动合同）、修改、删除及清理。
/// 沿用 ProjectWindowOwnershipSaveTests 的 ShowDialog + ApplicationIdle 驱动模式。
/// </summary>
[Collection("QQCPA App")]
public sealed class ProjectWindowCrudUiTests : IDisposable
{
    private const string Prefix = "UITEST_UI_PROJ_";
    private readonly ITestOutputHelper _out;

    public ProjectWindowCrudUiTests(ITestOutputHelper output)
    {
        _out = output;
        TestConfigBootstrap.Ensure();
        BackendSession.LoginAsTestUser();
        CleanupLeftovers();
    }

    [Fact(DisplayName = "TC-UI-PROJ-01 项目窗口界面完整增改删")]
    public void ProjectWindow_FullCrud()
    {
        Session.CurrentModuleId = BackendSession.ProjectModuleId;
        int customerId;
        using (var db = new SageLightDbContext())
        {
            var c = new CustOrganization
            {
                Name = Prefix + "客户_" + Guid.NewGuid().ToString("N")[..8],
                CreateUserId = Session.CurrentUser!.UserId,
                CreateTime = DateTime.Now,
                Status = 44
            };
            db.CustOrganizations.Add(c);
            db.SaveChanges();
            customerId = c.CustId;
        }

        int projectId = 0, contractId = 0;
        try
        {
            // 新增
            using (var closer = new UiAutoDialogCloser())
            {
                var created = FlowWindowTestKit.RunResult(() =>
                {
                    var window = new ProjectWindow();
                    return RunInDialog(window, () =>
                    {
                        PrepareNewProjectForm(window, customerId);
                        ((ButtonBase)window.FindName("SaveButton"))
                            .RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                        WaitDialog(closer, "保存成功");
                        return (ProjectId: window.ProjectForTest.ProjectId,
                                ContractId: window.ProjectForTest.ContractId,
                                Name: window.ProjectForTest.Name);
                    });
                });
                Assert.True(created.ProjectId > 0, "项目未落库");
                Assert.True(created.ContractId > 0, "自动合同未创建");
                projectId = created.ProjectId;
                contractId = created.ContractId;
                _out.WriteLine($"界面新增项目 ProjectID={projectId}, ContractID={contractId}");
            }

            // 修改：改年度并保存
            using (var closer = new UiAutoDialogCloser())
            {
                FlowWindowTestKit.RunOnSta(() =>
                {
                    using var db = new SageLightDbContext();
                    var entity = db.ProjBaseInfos.AsNoTracking().Single(p => p.ProjectId == projectId);
                    var window = new ProjectWindow(entity);
                    RunInDialog(window, () =>
                    {
                        ((ButtonBase)window.FindName("ModifyButton"))
                            .RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                        ((ComboBoxEdit)window.FindName("AnnualComboBox")).EditValue = "2024";
                        ((ButtonBase)window.FindName("SaveButton"))
                            .RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                        WaitDialog(closer, "保存成功");
                        return true;
                    });
                });
            }
            using (var db = new SageLightDbContext())
            {
                var updated = db.ProjBaseInfos.AsNoTracking().Single(p => p.ProjectId == projectId);
                Assert.Equal("2024", updated.Annual?.Trim());
            }
            _out.WriteLine($"界面修改项目 ProjectID={projectId} Annual→2024");

            // 删除：确认框（是）→ 项目与自动合同清理
            using (var closer = new UiAutoDialogCloser())
            {
                FlowWindowTestKit.RunOnSta(() =>
                {
                    using var db = new SageLightDbContext();
                    var entity = db.ProjBaseInfos.AsNoTracking().Single(p => p.ProjectId == projectId);
                    var window = new ProjectWindow(entity);
                    RunInDialog(window, () =>
                    {
                        ((ButtonBase)window.FindName("DeleteButton"))
                            .RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                        return true;
                    });
                });
            }
            using (var db = new SageLightDbContext())
            {
                Assert.Null(db.ProjBaseInfos.AsNoTracking().SingleOrDefault(p => p.ProjectId == projectId));
                Assert.Null(db.ContractBaseInfos.AsNoTracking().SingleOrDefault(c => c.ContractId == contractId));
            }
            _out.WriteLine($"界面删除项目 ProjectID={projectId} 及自动合同 ✓");
            projectId = 0; contractId = 0;
        }
        finally
        {
            if (projectId > 0)
            {
                using var db = new SageLightDbContext();
                var p = db.ProjBaseInfos.Find(projectId);
                if (p != null) db.ProjBaseInfos.Remove(p);
                if (contractId > 0)
                {
                    var c = db.ContractBaseInfos.Find(contractId);
                    if (c != null) db.ContractBaseInfos.Remove(c);
                }
                db.SaveChanges();
            }
            CleanupLeftovers();
        }
    }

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

    private static void WaitDialog(UiAutoDialogCloser closer, string expected, int timeoutMs = 10000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (DateTime.UtcNow < deadline)
        {
            if (closer.Texts.Any(t => t.Contains(expected))) return;
            System.Threading.Thread.Sleep(50);
        }
        Assert.Fail($"未等到弹窗「{expected}」；已见：{string.Join(" / ", closer.Texts)}");
    }

    private static void CleanupLeftovers()
    {
        try
        {
            using var db = new SageLightDbContext();
            var projects = db.ProjBaseInfos.Where(p => p.Name.StartsWith(Prefix)).ToList();
            foreach (var p in projects)
            {
                var cid = p.ContractId;
                db.ProjBaseInfos.Remove(p);
                db.SaveChanges();
                ProjectContractService.TryDeleteOrphanAutoContract(cid, p.ProjectId, db);
            }
            db.CustOrganizations.RemoveRange(db.CustOrganizations.Where(c => c.Name.StartsWith(Prefix)));
            db.SaveChanges();
        }
        catch { /* 清理失败不影响用例 */ }
    }

    public void Dispose() => CleanupLeftovers();
}
