using System;
using System.Collections.Generic;
using System.Linq;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Services;

namespace QQCPA.UITests;

/// <summary>
/// 后端直测的登录与权限上下文工具。
///
/// 背景（见记忆 devexpress-barbuttonitem-uia-limitation）：客户信息 / 合同信息 / 销售渠道
/// 三个列表页的「新增/编辑/删除」工具栏均为 DevExpress <c>BarButtonItem</c>，其 <c>ItemClick</c>
/// 无法被 FlaUI/UIA 触发。故 CRUD + 权限改为后端直测：复用应用真正的 <see cref="AuthService"/>
/// 登录（真实 MD5 校验 + 真实角色模块权限聚合），并直接执行工具栏处理器调用的同一套
/// <see cref="SageLightDbContext"/> 操作与 <see cref="Session"/> 权限闸门，覆盖与 UI 点击
/// 完全相同的核心代码路径。
/// 2026-11-24 更正：本机探针实测 BarButtonItem 的 UIA Invoke 可触发 ItemClick（见 2026-11-24
/// 计划「探针结果」节）；本工具仍保留后端直测路径——不依赖 UI 焦点/线程，权限与数据断言更稳定。
/// </summary>
internal static class BackendSession
{
    /// <summary>客户管理子模块编号（与 Sys_Module 对齐）。</summary>
    public const string CustomerModuleId = "002001"; // 客户信息
    public const string ContractModuleId = "002002"; // 合同信息
    public const string ChannelModuleId  = "002004"; // 销售渠道

    /// <summary>项目管理子模块编号（与 Sys_Module 对齐）。</summary>
    public const string ProjectModuleId  = "003002"; // 项目信息

    /// <summary>
    /// 财务管理模块编号（与 Sys_Module 对齐，根节点 004）。
    /// 列表页工具栏（BarButtonItem）的权限闸门直接读取 <see cref="Session.CurrentModuleId"/>，
    /// 因此后端直测时把 CurrentModuleId 设为对应子模块编号即可复刻同一权限路径。
    /// </summary>
    public const string FinanceRootModuleId    = "004";       // 财务管理（根）
    public const string FinanceSummaryModuleId = "004001";    // 财务总表
    public const string CollectionModuleId     = "004002";    // 收款管理（实收 Fina_RealCollection）
    public const string HasReceivedModuleId    = "004002002"; // 已收记录 Fina_HasReceived
    public const string InvoiceModuleId        = "004003";    // 发票管理 Fina_Invoice
    public const string PayableModuleId        = "004004";    // 付款管理（实付 Fina_RealPayable）
    public const string HasPayableModuleId     = "004004003"; // 已付记录 Fina_HasPayable

    /// <summary>
    /// 系统管理模块编号（与 Sys_Module 对齐，根节点 008）。
    /// 各系统管理页面 / 编辑窗口的权限闸门读取 <see cref="Session.CurrentModuleId"/>，
    /// 后端直测时把 CurrentModuleId 设为对应子模块编号即可复刻同一权限路径。
    /// </summary>
    public const string SystemRootModuleId  = "008";    // 系统管理（根）
    public const string InstitutionModuleId = "008001"; // 机构管理 Sys_Institution
    public const string OrganizationModuleId = "008002"; // 部门管理 Sys_Organization
    public const string UserModuleId        = "008003"; // 用户管理 Sys_User
    public const string RoleModuleId        = "008004"; // 角色管理 Sys_Role
    public const string AuthorityModuleId   = "008005"; // 权限查看
    public const string WorkflowModuleId    = "008006"; // 流程设置 Flow_FormType/Flow_Node
    public const string DictionaryModuleId  = "008007"; // 字典管理 Sys_Dictionary
    public const string LogModuleId         = "008009"; // 系统日志 Sys_UserLog
    public const string OtherModuleId       = "008010"; // 其他设置 Sys_ReferenceNumber
    public const string ProjNumberModuleId  = "008012"; // 项目编号规则 Proj_NumberRule
    public const string ServiceTypeModuleId = "008013"; // 服务类型管理 Sys_FileDictionary

    /// <summary>
    /// 以真实用户 liujw/961217 通过应用的 <see cref="AuthService.Login"/> 登录，
    /// 填充 <see cref="Session.CurrentUser"/> 与 <see cref="Session.RolePermissions"/>。
    /// 与登录窗口走完全相同的代码路径（MD5 校验 + 角色模块权限 OR 聚合）。
    /// </summary>
    public static SysUser LoginAsTestUser()
    {
        TestConfigBootstrap.Ensure();
        var db = new SageLightDbContext();
        var auth = new AuthService(db);
        var user = auth.Login(TestConfig.LoginName, TestConfig.Password)
            ?? throw new InvalidOperationException(
                $"测试用户 {TestConfig.LoginName} 登录失败：账号/密码或数据库不可用");
        return user;
    }

    /// <summary>
    /// 构造一个对指定模块「无任何权限」的会话快照（保留当前登录用户），
    /// 用于验证权限闸门拒绝路径（<see cref="Session.CanCreate"/> 等返回 false）。
    /// 返回原始权限字典，便于测试结束后还原。
    /// </summary>
    public static Dictionary<string, ModuleAccess> EnterRestrictedScope()
    {
        var snapshot = Session.RolePermissions;
        Session.RolePermissions = new Dictionary<string, ModuleAccess>();
        return snapshot;
    }

    /// <summary>还原 <see cref="EnterRestrictedScope"/> 之前的权限字典。</summary>
    public static void RestoreScope(Dictionary<string, ModuleAccess> snapshot)
    {
        Session.RolePermissions = snapshot;
    }
}
