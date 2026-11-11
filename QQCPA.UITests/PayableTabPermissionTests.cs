using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Views.ProjectManagement;
using System.Collections.Generic;
using Xunit;

namespace QQCPA.UITests;

/// <summary>spec 2026-11-12（docs/superpowers/specs/2026-11-12-payable-tab-permission-design.md）：
/// ProjectWindow 应付/已付 Tab 改按付款管理(004004) CanLook 判定。
/// 语义 = Session.CurrentUser == null || Session.HasPermission(moduleId)。</summary>
[Collection("QQCPA Backend")]
public class PayableTabPermissionTests
{
    public PayableTabPermissionTests() => TestConfigBootstrap.Ensure();

    [Theory(DisplayName = "TC-PAYTAB-01 004004 CanLook 决定应付/已付 Tab 可见性")]
    [InlineData(true)]   // 会计/出纳/主任会计师等 5 角色：有 004004 → 可见
    [InlineData(false)]  // 市场总监/合同管理员等：无 004004 → 隐藏
    public void CanLook_004004_ByModulePermission(bool hasModule)
    {
        var savedUser = Session.CurrentUser;
        var savedModules = Session.ModulePermissions;
        try
        {
            Session.CurrentUser = new SysUser { UserId = -2, LoginName = "probe" };
            Session.ModulePermissions = hasModule
                ? new List<SysModule> { new() { ModuleId = "004004" } }
                : new List<SysModule>();
            Assert.Equal(hasModule, ProjectWindow.CanLook("004004"));
        }
        finally
        {
            Session.CurrentUser = savedUser;
            Session.ModulePermissions = savedModules;
        }
    }

    [Fact(DisplayName = "TC-PAYTAB-02 未登录（调试直测）→ 放行")]
    public void CanLook_NotLoggedIn_Allowed()
    {
        var savedUser = Session.CurrentUser;
        var savedModules = Session.ModulePermissions;
        try
        {
            Session.CurrentUser = null;
            Session.ModulePermissions = new List<SysModule>();
            Assert.True(ProjectWindow.CanLook("004004"));
        }
        finally
        {
            Session.CurrentUser = savedUser;
            Session.ModulePermissions = savedModules;
        }
    }

    [Fact(DisplayName = "TC-PAYTAB-04 财务Tab权限码映射锁定：应付/已付绑定 004004，其余沿用合同码")]
    public void FinanceTabModuleCodes_PayableTabsBoundTo_004004()
    {
        var codes = ProjectWindow.FinanceTabModuleCodes;
        // 本提交的核心行为：若把任一 Tab 改回老码（002002003/002002005），这里必须红
        Assert.Equal("004004", codes["tabPayable"]);
        Assert.Equal("004004", codes["tabHasPayable"]);
        // 其余 Tab 沿用合同码，不受本次改动影响
        Assert.Equal("002002002", codes["tabReceiveable"]);
        Assert.Equal("002002004", codes["tabHasReceived"]);
        Assert.Equal("002002006", codes["tabInvoice"]);
    }

    [Fact(DisplayName = "TC-PAYTAB-03 老合同码语义不变：仅看 ModulePermissions，不因码特判")]
    public void CanLook_LegacyContractCodes_Unchanged()
    {
        var savedUser = Session.CurrentUser;
        var savedModules = Session.ModulePermissions;
        try
        {
            Session.CurrentUser = new SysUser { UserId = -2, LoginName = "probe" };
            foreach (var code in new[] { "002002002", "002002003", "002002004", "002002006" })
            {
                Session.ModulePermissions = new List<SysModule> { new() { ModuleId = code } };
                Assert.True(ProjectWindow.CanLook(code), $"{code} 在权限表内应放行");

                Session.ModulePermissions = new List<SysModule>();
                Assert.False(ProjectWindow.CanLook(code), $"{code} 不在权限表内应拒绝");
            }
        }
        finally
        {
            Session.CurrentUser = savedUser;
            Session.ModulePermissions = savedModules;
        }
    }
}
