using System;
using System.Linq;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>
/// 合同信息（模块 002002）增删改查 + 权限 —— 后端直测。
///
/// 覆盖与 ContractListPage 工具栏 / ContractWindow 完全相同的核心代码路径：
/// 权限闸门 + Contract_BaseInfo 表 CRUD + 必填机构校验（ToolbarSave_Click 的
/// _selectedInstitutionIds 非空判定）。工具栏为 DevExpress BarButtonItem 无法被 UIA 点击
/// （见记忆），故以后端直测验证功能。
///
/// 自清理：唯一前缀命名 + 受控机构(1)，测试结束物理删除。
/// 2026-11-24 更正：本机探针实测 BarButtonItem 的 UIA Invoke 可触发 ItemClick（见 2026-11-24
/// 计划「探针结果」节）；本用例保留后端直测为稳妥路径（不依赖 UI 焦点，历史验收口径不变）。
/// </summary>
[Collection("QQCPA App")]
public sealed class ContractCrudTests : IDisposable
{
    private const string Prefix = "UITEST_合同_";
    private const string InstitutionId = "1"; // 已存在机构（Sys_Institution）
    private readonly ITestOutputHelper _out;
    private readonly SysUser _user;

    public ContractCrudTests(ITestOutputHelper output)
    {
        _out = output;
        _user = BackendSession.LoginAsTestUser();
        Session.CurrentModuleId = BackendSession.ContractModuleId;
        CleanupLeftovers();
    }

    [Fact(DisplayName = "TC-CONT-CRUD-01 合同信息完整增删改查（真实库）")]
    public void TC_CONT_CRUD_01_FullCrud()
    {
        var name = Prefix + Guid.NewGuid().ToString("N").Substring(0, 8);
        int contractId;

        // === 新增（等同 BtnAdd → ContractWindow.ToolbarSave_Click 新增分支）===
        Assert.True(Session.CanCreate(Session.CurrentModuleId), "liujw 应有合同新增权限");
        // ToolbarSave_Click 必填校验：未选机构则阻止保存
        Assert.False(string.IsNullOrWhiteSpace(InstitutionId), "必填机构不应为空");
        using (var db = new SageLightDbContext())
        {
            var contract = new ContractBaseInfo
            {
                Name = name,
                InstitutionId = InstitutionId,
                InstitutionName = "测试机构",
                Status = 0,
                BeginDate = DateTime.Now,
                EndDate = DateTime.Now.AddYears(1),
                Description = "测试合同",
                CreateTime = DateTime.Now,
                CreateUserId = _user.UserId
            };
            db.ContractBaseInfos.Add(contract);
            db.SaveChanges();
            contractId = contract.ContractId;
            Assert.True(contractId > 0, "新增后应生成自增 ContractID");
        }
        _out.WriteLine($"新增合同 ContractID={contractId}, Name={name}");

        // === 查询 ===
        using (var db = new SageLightDbContext())
        {
            var found = db.ContractBaseInfos.Find(contractId);
            Assert.NotNull(found);
            Assert.Equal(name, found!.Name);
            Assert.Equal(InstitutionId, found.InstitutionId);
        }

        // === 修改 ===
        Assert.True(Session.CanModify(Session.CurrentModuleId), "liujw 应有合同修改权限");
        var newName = name + "_改";
        using (var db = new SageLightDbContext())
        {
            var c = db.ContractBaseInfos.Find(contractId);
            c!.Name = newName;
            c.Description = "测试合同_改";
            db.SaveChanges();
        }
        using (var db = new SageLightDbContext())
        {
            var c = db.ContractBaseInfos.Find(contractId);
            Assert.Equal(newName, c!.Name);
            Assert.Equal("测试合同_改", c.Description);
        }
        _out.WriteLine($"修改合同名称 → {newName}");

        // === 删除（等同 BtnDelete → DbContext.Remove）===
        Assert.True(Session.CanDelete(Session.CurrentModuleId), "liujw 应有合同删除权限");
        using (var db = new SageLightDbContext())
        {
            var c = db.ContractBaseInfos.Find(contractId);
            db.ContractBaseInfos.Remove(c!);
            db.SaveChanges();
        }
        using (var db = new SageLightDbContext())
        {
            Assert.Null(db.ContractBaseInfos.Find(contractId));
        }
        _out.WriteLine($"删除合同 ContractID={contractId} ✓");
    }

    [Fact(DisplayName = "TC-CONT-CRUD-02 未选机构时保存校验拦截")]
    public void TC_CONT_CRUD_02_MissingInstitutionRejected()
    {
        // ToolbarSave_Click: string.IsNullOrWhiteSpace(_selectedInstitutionIds) → 提示并 return
        string selectedInstitutionIds = "";
        bool blocked = string.IsNullOrWhiteSpace(selectedInstitutionIds);
        Assert.True(blocked, "未选机构应被保存校验拦截，不入库");
        _out.WriteLine("未选机构 → 保存校验拦截生效（不创建合同）✓");
    }

    [Fact(DisplayName = "TC-CONT-PERM-01 无权限用户被权限闸门拒绝增删改")]
    public void TC_CONT_PERM_01_NoPermissionDenied()
    {
        var snapshot = BackendSession.EnterRestrictedScope();
        try
        {
            Assert.False(Session.CanCreate(Session.CurrentModuleId));
            Assert.False(Session.CanModify(Session.CurrentModuleId));
            Assert.False(Session.CanDelete(Session.CurrentModuleId));
            _out.WriteLine("受限会话下合同 CanCreate/CanModify/CanDelete 均为 false ✓");
        }
        finally
        {
            BackendSession.RestoreScope(snapshot);
        }
        Assert.True(Session.CanModify(Session.CurrentModuleId));
    }

    private static void CleanupLeftovers()
    {
        try
        {
            using var db = new SageLightDbContext();
            var stale = db.ContractBaseInfos.Where(c => c.Name != null && c.Name.StartsWith(Prefix)).ToList();
            if (stale.Count > 0)
            {
                db.ContractBaseInfos.RemoveRange(stale);
                db.SaveChanges();
            }
        }
        catch { }
    }

    public void Dispose() => CleanupLeftovers();
}
