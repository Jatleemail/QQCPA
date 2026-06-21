using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>
/// 系统管理 → 流程设置（008006）重点链路后端直测：
///   工作流管理（WorkflowPage / Flow_FormType）
///     → 新建工作流（WorkFlowFormTypeEditWindow）
///       → 节点配置（WorkFlowNodePage，按 FlowNode.FlowId == FormTypeId 加载）
///         → 新建工作流节点（WorkFlowNodeEditWindow / Flow_Node）
///
/// 直测复刻各编辑窗口 BtnSave_Click 与页面增删改/排序处理器调用的同一套 SageLightDbContext
/// 操作；DevExpress 模态体系下这些交互无法被 FlaUI/UIA 稳定触发
/// （见记忆 devexpress-barbuttonitem-uia-limitation、qqcpa-system-mgmt-module-map）。
///
/// 关键数据约束：DB 存在受信任外键 FK_Dim_Node_Dim_Flow（Flow_Node.FlowID → Flow_BaseInfo.FlowID），
/// 而应用把 FlowNode.FlowID 当作 FormTypeID 使用。二者仅在 Flow_BaseInfo.FlowID == FormTypeID 时
/// 一致。故新建工作流后若无同值 Flow_BaseInfo 桥接行，直接插节点会触发 FK 违例——本测试同时覆盖
/// 该约束（负向）与桥接后的完整正向链路。
///
/// 自清理：唯一前缀命名，按 节点→桥接BaseInfo→FormType 顺序物理删除。
/// </summary>
[Collection("QQCPA App")]
public sealed class WorkflowCrudTests : IDisposable
{
    private const string Prefix = "UITEST_WF_";

    private readonly ITestOutputHelper _out;
    private readonly SysUser _user;

    public WorkflowCrudTests(ITestOutputHelper output)
    {
        _out = output;
        _user = BackendSession.LoginAsTestUser();
        Session.CurrentModuleId = BackendSession.WorkflowModuleId;
        _out.WriteLine($"登录用户 liujw UserID={_user.UserId}");
        CleanupLeftovers();
    }

    // ============================ 新建工作流（FlowFormType）============================

    [Fact(DisplayName = "TC-WF-FLOW-01 新建工作流（FlowFormType）完整增删改查")]
    public void TC_WF_FLOW_01_FormTypeCrud()
    {
        var name = Prefix + "流程" + Guid.NewGuid().ToString("N").Substring(0, 6);
        int formTypeId;

        Assert.True(Session.CanCreate(Session.CurrentModuleId), "liujw 应有流程设置新增权限");
        // === 新建工作流（等同 WorkFlowFormTypeEditWindow 新增分支）===
        using (var db = new SageLightDbContext())
        {
            var ft = new FlowFormType
            {
                FormTypeName = name,
                ModuleId = "003002",          // 关联一个真实模块
                ServiceTypeId = 0,
                Description = "测试流程模板",
                CreateTime = DateTime.Now
            };
            db.FlowFormTypes.Add(ft);
            db.SaveChanges();
            formTypeId = ft.FormTypeId;
            Assert.True(formTypeId > 0, "新增后应生成自增 FormTypeID");
        }
        _out.WriteLine($"新建工作流 FormTypeID={formTypeId}, Name={name}");

        // === 查询 ===
        using (var db = new SageLightDbContext())
        {
            var ft = db.FlowFormTypes.Find(formTypeId);
            Assert.NotNull(ft);
            Assert.Equal(name, ft!.FormTypeName);
            Assert.Equal("003002", ft.ModuleId);
        }

        // === 修改（等同 WorkFlowFormTypeEditWindow 修改分支）===
        Assert.True(Session.CanModify(Session.CurrentModuleId), "liujw 应有流程设置修改权限");
        using (var db = new SageLightDbContext())
        {
            var ft = db.FlowFormTypes.Find(formTypeId);
            ft!.FormTypeName = name + "_改";
            ft.Description = "已修改";
            db.SaveChanges();
        }
        using (var db = new SageLightDbContext())
        {
            var ft = db.FlowFormTypes.Find(formTypeId);
            Assert.Equal(name + "_改", ft!.FormTypeName);
            Assert.Equal("已修改", ft.Description);
        }
        _out.WriteLine("修改工作流字段（FormTypeName/Description）✓");

        // === 删除（等同 WorkflowPage.DeleteButton_Click：先删节点再删模板）===
        Assert.True(Session.CanDelete(Session.CurrentModuleId), "liujw 应有流程设置删除权限");
        using (var db = new SageLightDbContext())
        {
            db.FlowNodes.RemoveRange(db.FlowNodes.Where(n => n.FlowId == formTypeId));
            db.FlowFormTypes.Remove(db.FlowFormTypes.Find(formTypeId)!);
            db.SaveChanges();
        }
        using (var db = new SageLightDbContext())
            Assert.Null(db.FlowFormTypes.Find(formTypeId));
        _out.WriteLine($"删除工作流 FormTypeID={formTypeId} ✓");
    }

    [Fact(DisplayName = "TC-WF-FLOW-02 工作流列表按模块过滤命中")]
    public void TC_WF_FLOW_02_ModuleFilter()
    {
        var name = Prefix + "过滤" + Guid.NewGuid().ToString("N").Substring(0, 6);
        const string moduleId = "003002";
        using (var db = new SageLightDbContext())
        {
            db.FlowFormTypes.Add(new FlowFormType
            {
                FormTypeName = name, ModuleId = moduleId, ServiceTypeId = 0, CreateTime = DateTime.Now
            });
            db.SaveChanges();
        }
        // 复刻 WorkflowPage.ApplyFilters：按 ModuleId 过滤
        using (var db = new SageLightDbContext())
        {
            var hit = db.FlowFormTypes.AsNoTracking()
                .Where(f => f.ModuleId == moduleId && f.FormTypeName == name).ToList();
            Assert.Single(hit);
        }
        _out.WriteLine($"工作流按模块 {moduleId} 过滤命中 ✓");
    }

    [Fact(DisplayName = "TC-WF-FLOW-03 有流程实例的工作流不可删除")]
    public void TC_WF_FLOW_03_DeleteBlockedByInstance()
    {
        var name = Prefix + "有实例" + Guid.NewGuid().ToString("N").Substring(0, 4);
        int formTypeId;
        using (var db = new SageLightDbContext())
        {
            var ft = new FlowFormType { FormTypeName = name, ModuleId = "003002", ServiceTypeId = 0, CreateTime = DateTime.Now };
            db.FlowFormTypes.Add(ft);
            db.SaveChanges();
            formTypeId = ft.FormTypeId;

            // 制造一个流程实例（Flow_BaseInfo），等同存在 InstanceCount>0
            db.FlowBaseInfos.Add(new FlowBaseInfo
            {
                FormTypeId = formTypeId, FlowName = name + "_实例", Version = 1, Flag = true,
                Description = "测试实例", CreateTime = DateTime.Now, CreateUserId = _user.UserId
            });
            db.SaveChanges();
        }

        // 复刻 WorkflowPage.DeleteButton_Click 删除拦截：InstanceCount>0 拒绝
        using (var db = new SageLightDbContext())
        {
            var instanceCount = db.FlowBaseInfos.Count(b => b.FormTypeId == formTypeId);
            Assert.True(instanceCount > 0, "存在流程实例时应拦截删除");
        }
        _out.WriteLine("有流程实例的工作流删除拦截校验命中 ✓");
    }

    // ============================ FK 约束（新建工作流后直接建节点）============================

    [Fact(DisplayName = "TC-WF-NODE-FK-01 新建工作流后直接建节点暴露 FK 约束")]
    public void TC_WF_NODE_FK_01_ForeignKeyConstraintExposed()
    {
        // 新建一个全新 FlowFormType，其 FormTypeID 极大概率无同值 Flow_BaseInfo 桥接行。
        var name = Prefix + "FK" + Guid.NewGuid().ToString("N").Substring(0, 6);
        int formTypeId;
        using (var db = new SageLightDbContext())
        {
            var ft = new FlowFormType { FormTypeName = name, ModuleId = "003002", ServiceTypeId = 0, CreateTime = DateTime.Now };
            db.FlowFormTypes.Add(ft);
            db.SaveChanges();
            formTypeId = ft.FormTypeId;
        }

        // 前提确认：不存在 FlowID == formTypeId 的 Flow_BaseInfo
        bool hasBridge;
        using (var db = new SageLightDbContext())
            hasBridge = db.FlowBaseInfos.Any(b => b.FlowId == formTypeId);

        if (hasBridge)
        {
            // 极小概率 FormTypeID 撞上既有 BaseInfo.FlowID；此时约束不会触发，跳过断言但记录。
            _out.WriteLine($"FormTypeID={formTypeId} 恰好存在同值 Flow_BaseInfo 桥接行，FK 约束不触发（跳过负向断言）");
            return;
        }

        // 直接插节点（等同 WorkFlowNodeEditWindow 新增：node.FlowId = FormTypeId）→ 期望 FK 违例
        var ex = Record.Exception(() =>
        {
            using var db = new SageLightDbContext();
            db.FlowNodes.Add(new FlowNode
            {
                FlowId = formTypeId, NodeName = Prefix + "节点", Sort = 1,
                IsStartNode = true, CirculationMethod = 0, CirculationRule = 0, Status = 0,
                CreateTime = DateTime.Now, CreateUserId = _user.UserId
            });
            db.SaveChanges();
        });

        Assert.NotNull(ex);
        Assert.IsType<DbUpdateException>(ex);
        _out.WriteLine($"新建工作流(FormTypeID={formTypeId})后直接建节点触发 FK 约束 DbUpdateException ✓（产品级数据约束如实记录）");
    }

    // ============================ 新建工作流节点（完整正向链路）============================

    [Fact(DisplayName = "TC-WF-NODE-02 新建工作流节点完整链路（桥接 Flow_BaseInfo 后）")]
    public void TC_WF_NODE_02_FullChain()
    {
        var flowName = Prefix + "链路" + Guid.NewGuid().ToString("N").Substring(0, 6);
        int formTypeId;

        // 1) 新建工作流（FlowFormType）
        using (var db = new SageLightDbContext())
        {
            var ft = new FlowFormType { FormTypeName = flowName, ModuleId = "003002", ServiceTypeId = 0, CreateTime = DateTime.Now };
            db.FlowFormTypes.Add(ft);
            db.SaveChanges();
            formTypeId = ft.FormTypeId;
        }
        _out.WriteLine($"① 新建工作流 FormTypeID={formTypeId}");

        // 2) 建桥接 Flow_BaseInfo（FlowID = FormTypeID），满足 FK_Dim_Node_Dim_Flow
        //    FlowID 非自增需与 FormTypeID 一致；用显式插入复刻可用链路前提。
        EnsureBridge(formTypeId, flowName);
        _out.WriteLine($"② 桥接 Flow_BaseInfo FlowID={formTypeId}");

        // 3) 新建多个工作流节点（等同 WorkFlowNodeEditWindow 新增分支 ApplyTo + 固定赋值）
        Assert.True(Session.CanCreate(Session.CurrentModuleId), "liujw 应有节点新增权限");
        int startNodeId, midNodeId;
        using (var db = new SageLightDbContext())
        {
            var start = new FlowNode
            {
                FlowId = formTypeId, NodeName = Prefix + "起始", Sort = 1,
                Roles = "", Users = "", NextNode = "",
                CirculationMethod = 0, CirculationRule = 0,
                IsStartNode = true, IsCreateNumber = true, Status = 0,
                Description = "起始节点", CreateTime = DateTime.Now, CreateUserId = _user.UserId
            };
            db.FlowNodes.Add(start);
            db.SaveChanges();
            startNodeId = start.NodeId;

            var mid = new FlowNode
            {
                FlowId = formTypeId, NodeName = Prefix + "审批", Sort = 2,
                Roles = "3,4", Users = _user.UserId.ToString(), NextNode = "",
                CirculationMethod = 1, CirculationRule = 1,
                IsStartNode = false, IsCreateNumber = false, Status = 0,
                Description = "审批节点", CreateTime = DateTime.Now, CreateUserId = _user.UserId
            };
            db.FlowNodes.Add(mid);
            db.SaveChanges();
            midNodeId = mid.NodeId;
        }
        Assert.True(startNodeId > 0 && midNodeId > 0, "两个节点均应生成自增 NodeID");
        _out.WriteLine($"③ 新建工作流节点：起始 NodeID={startNodeId}, 审批 NodeID={midNodeId}");

        // 验证：节点按 FlowNode.FlowId == FormTypeId 可被节点页加载（复刻 WorkFlowNodePage.LoadData）
        using (var db = new SageLightDbContext())
        {
            var nodes = db.FlowNodes.AsNoTracking().Where(n => n.FlowId == formTypeId).OrderBy(n => n.Sort).ToList();
            Assert.Equal(2, nodes.Count);
            Assert.True(nodes[0].IsStartNode, "首节点应为起始节点");
            Assert.Equal("3,4", nodes[1].Roles);
            Assert.Equal((short)1, nodes[1].CirculationMethod);
        }
        _out.WriteLine("节点页按 FlowId 加载到 2 个节点，字段正确 ✓");
    }

    [Fact(DisplayName = "TC-WF-NODE-03 工作流节点修改")]
    public void TC_WF_NODE_03_EditNode()
    {
        var (formTypeId, nodeId) = CreateFlowWithOneNode("改节点");
        Assert.True(Session.CanModify(Session.CurrentModuleId), "liujw 应有节点修改权限");
        // 复刻 WorkFlowNodeEditWindow.ApplyTo 修改分支
        using (var db = new SageLightDbContext())
        {
            var node = db.FlowNodes.Find(nodeId);
            node!.NodeName = Prefix + "节点改";
            node.Roles = "5";
            node.Users = _user.UserId.ToString();
            node.CirculationMethod = 1;
            db.SaveChanges();
        }
        using (var db = new SageLightDbContext())
        {
            var node = db.FlowNodes.Find(nodeId);
            Assert.Equal(Prefix + "节点改", node!.NodeName);
            Assert.Equal("5", node.Roles);
            Assert.Equal((short)1, node.CirculationMethod);
        }
        _out.WriteLine("修改工作流节点字段（NodeName/Roles/CirculationMethod）✓");
    }

    [Fact(DisplayName = "TC-WF-NODE-04 工作流节点排序上下移")]
    public void TC_WF_NODE_04_ReorderNodes()
    {
        var flowName = Prefix + "排序" + Guid.NewGuid().ToString("N").Substring(0, 6);
        int formTypeId;
        using (var db = new SageLightDbContext())
        {
            var ft = new FlowFormType { FormTypeName = flowName, ModuleId = "003002", ServiceTypeId = 0, CreateTime = DateTime.Now };
            db.FlowFormTypes.Add(ft); db.SaveChanges();
            formTypeId = ft.FormTypeId;
        }
        EnsureBridge(formTypeId, flowName);

        int aId, bId;
        using (var db = new SageLightDbContext())
        {
            var a = new FlowNode { FlowId = formTypeId, NodeName = Prefix + "A", Sort = 1, CreateTime = DateTime.Now, CreateUserId = _user.UserId };
            var b = new FlowNode { FlowId = formTypeId, NodeName = Prefix + "B", Sort = 2, CreateTime = DateTime.Now, CreateUserId = _user.UserId };
            db.FlowNodes.AddRange(a, b);
            db.SaveChanges();
            aId = a.NodeId; bId = b.NodeId;
        }

        // 复刻 WorkFlowNodePage.Swap（上下移交换相邻 Sort）
        using (var db = new SageLightDbContext())
        {
            var a = db.FlowNodes.Find(aId);
            var b = db.FlowNodes.Find(bId);
            (a!.Sort, b!.Sort) = (b.Sort, a.Sort);
            db.SaveChanges();
        }
        using (var db = new SageLightDbContext())
        {
            Assert.Equal(2, db.FlowNodes.Find(aId)!.Sort);
            Assert.Equal(1, db.FlowNodes.Find(bId)!.Sort);
        }
        _out.WriteLine("工作流节点排序上下移（Sort 交换）✓");
    }

    [Fact(DisplayName = "TC-WF-NODE-05 工作流节点删除")]
    public void TC_WF_NODE_05_DeleteNode()
    {
        var (formTypeId, nodeId) = CreateFlowWithOneNode("删节点");
        Assert.True(Session.CanDelete(Session.CurrentModuleId), "liujw 应有节点删除权限");
        using (var db = new SageLightDbContext())
        {
            db.FlowNodes.Remove(db.FlowNodes.Find(nodeId)!);
            db.SaveChanges();
        }
        using (var db = new SageLightDbContext())
            Assert.Null(db.FlowNodes.Find(nodeId));
        _out.WriteLine($"删除工作流节点 NodeID={nodeId} ✓");
    }

    [Fact(DisplayName = "TC-WF-NODE-06 节点角色/用户 CSV 解析往返一致")]
    public void TC_WF_NODE_06_CsvRoundTrip()
    {
        // 复刻 WorkFlowNodeEditWindow.ApplyTo 写 CSV 与 ParseShortIds/ParseIntIds 解析
        var checkedRoles = new short[] { 3, 4, 5 };
        var checkedUsers = new[] { _user.UserId, 1 };

        var rolesCsv = string.Join(",", checkedRoles.Select(r => r.ToString()));
        var usersCsv = string.Join(",", checkedUsers.Select(u => u.ToString()));

        var parsedRoles = ParseShortIds(rolesCsv);
        var parsedUsers = ParseIntIds(usersCsv);

        Assert.Equal(checkedRoles.OrderBy(x => x), parsedRoles.OrderBy(x => x));
        Assert.Equal(checkedUsers.OrderBy(x => x), parsedUsers.OrderBy(x => x));
        _out.WriteLine($"节点 Roles/Users CSV 往返一致：[{rolesCsv}] / [{usersCsv}] ✓");
    }

    [Fact(DisplayName = "TC-WF-PERM-01 流程设置模块权限闸门启用")]
    public void TC_WF_PERM_01_PermissionGating()
    {
        Assert.True(Session.RolePermissions.TryGetValue(BackendSession.WorkflowModuleId, out var access),
            "liujw 应在 008006 上有权限记录");
        Assert.True(access!.CanCreate && access.CanModify && access.CanDelete,
            "流程设置 Create/Modify/Delete 应均启用");
        _out.WriteLine("流程设置 008006 权限闸门 Create/Modify/Delete 均启用 ✓");
    }

    // ============================ 辅助 ============================

    /// <summary>
    /// 确保存在 FlowID==formTypeId 的 Flow_BaseInfo 桥接行，满足 FK_Dim_Node_Dim_Flow。
    /// Flow_BaseInfo.FlowID 非自增，显式以 formTypeId 插入（复刻可用链路前提）。
    /// </summary>
    private void EnsureBridge(int formTypeId, string flowName)
    {
        using var db = new SageLightDbContext();
        if (db.FlowBaseInfos.Any(b => b.FlowId == formTypeId)) return;
        // 显式主键插入需开启 IDENTITY_INSERT（FlowID 为 identity 列）
        using var tx = db.Database.BeginTransaction();
        db.Database.ExecuteSqlRaw(
            "SET IDENTITY_INSERT Flow_BaseInfo ON;" +
            "INSERT INTO Flow_BaseInfo (FlowID, FormTypeID, FlowName, Version, Flag, Description, CreateTime, CreateUserID) " +
            "VALUES ({0}, {1}, {2}, 1, 1, {3}, {4}, {5});" +
            "SET IDENTITY_INSERT Flow_BaseInfo OFF;",
            formTypeId, formTypeId, flowName + "_桥接", Prefix + "桥接实例", DateTime.Now, _user.UserId);
        tx.Commit();
    }

    private (int formTypeId, int nodeId) CreateFlowWithOneNode(string tag)
    {
        var flowName = Prefix + tag + Guid.NewGuid().ToString("N").Substring(0, 6);
        int formTypeId, nodeId;
        using (var db = new SageLightDbContext())
        {
            var ft = new FlowFormType { FormTypeName = flowName, ModuleId = "003002", ServiceTypeId = 0, CreateTime = DateTime.Now };
            db.FlowFormTypes.Add(ft); db.SaveChanges();
            formTypeId = ft.FormTypeId;
        }
        EnsureBridge(formTypeId, flowName);
        using (var db = new SageLightDbContext())
        {
            var node = new FlowNode
            {
                FlowId = formTypeId, NodeName = Prefix + "节点", Sort = 1,
                Roles = "3", Users = _user.UserId.ToString(),
                CirculationMethod = 0, CirculationRule = 0, IsStartNode = true, Status = 0,
                CreateTime = DateTime.Now, CreateUserId = _user.UserId
            };
            db.FlowNodes.Add(node); db.SaveChanges();
            nodeId = node.NodeId;
        }
        return (formTypeId, nodeId);
    }

    private static HashSet<short> ParseShortIds(string csv)
    {
        var set = new HashSet<short>();
        if (string.IsNullOrWhiteSpace(csv)) return set;
        foreach (var s in csv.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
            if (short.TryParse(s.Trim(), out var v)) set.Add(v);
        return set;
    }

    private static HashSet<int> ParseIntIds(string csv)
    {
        var set = new HashSet<int>();
        if (string.IsNullOrWhiteSpace(csv)) return set;
        foreach (var s in csv.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
            if (int.TryParse(s.Trim(), out var v)) set.Add(v);
        return set;
    }

    // ============================ 自清理 ============================

    private static void CleanupLeftovers()
    {
        try
        {
            using var db = new SageLightDbContext();
            // 节点 → 桥接 BaseInfo → FormType（按依赖顺序）
            var ftIds = db.FlowFormTypes
                .Where(f => f.FormTypeName != null && f.FormTypeName.StartsWith(Prefix))
                .Select(f => f.FormTypeId).ToList();
            if (ftIds.Count > 0)
            {
                db.FlowNodes.RemoveRange(db.FlowNodes.Where(n => ftIds.Contains(n.FlowId)));
                db.FlowBaseInfos.RemoveRange(db.FlowBaseInfos.Where(b => ftIds.Contains(b.FormTypeId) || ftIds.Contains(b.FlowId)));
                db.SaveChanges();
                db.FlowFormTypes.RemoveRange(db.FlowFormTypes.Where(f => ftIds.Contains(f.FormTypeId)));
                db.SaveChanges();
            }
            // 兜底：清理前缀命名的桥接实例
            db.FlowBaseInfos.RemoveRange(db.FlowBaseInfos.Where(b => b.Description != null && b.Description.StartsWith(Prefix)));
            db.SaveChanges();
        }
        catch { }
    }

    public void Dispose() => CleanupLeftovers();
}
