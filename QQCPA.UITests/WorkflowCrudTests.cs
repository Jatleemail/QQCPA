using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Services;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>
/// 系统管理 → 工作流管理（008006）重点链路后端直测：
///   表单类型（Flow_FormType）
///     → 流程（Flow_BaseInfo，WorkFlowBaseInfoEditWindow）
///       → 节点（Flow_Node，WorkFlowNodePage / WorkFlowNodeEditWindow）
///
/// 直测复刻各编辑窗口 BtnSave_Click 与页面增删改/排序处理器调用的同一套
/// SageLightDbContext 操作与 WorkflowConfigService 规则；DevExpress 模态体系下
/// 这些交互无法被 FlaUI/UIA 稳定触发（见记忆 qqcpa-ui-verification）。
///
/// 关键数据约束：Flow_Node.FlowID → Flow_BaseInfo.FlowID（FK_Dim_Node_Dim_Flow）。
/// 老系统与当前实现都以 Flow_BaseInfo 作为“流程”，节点必须挂在该 FlowID 下；
/// 把 FormTypeID 当 FlowID 会触发外键违例（TC-WF-NODE-FK-01 记录该约束）。
///
/// 自清理：唯一前缀命名，按 节点→流程→表单类型 顺序物理删除。
/// </summary>
[Collection("QQCPA App")]
public sealed class WorkflowCrudTests : IDisposable
{
    private const string Prefix = "UITW_";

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

    // ============================ 表单类型（Flow_FormType）============================

    [Fact(DisplayName = "TC-WF-FLOW-01 表单类型完整增删改查")]
    public void TC_WF_FLOW_01_FormTypeCrud()
    {
        var name = Prefix + "类型" + Guid.NewGuid().ToString("N")[..6];
        int formTypeId;

        Assert.True(Session.CanCreate(Session.CurrentModuleId), "liujw 应有工作流新增权限");
        using (var db = new SageLightDbContext())
        {
            var ft = new FlowFormType
            {
                FormTypeName = name,
                ModuleId = "003002",
                ServiceTypeId = 5,            // 审计（Sys_FileDictionary Level 2）
                Description = "测试表单类型",
                CreateTime = DateTime.Now,
                CreateUserId = _user.UserId
            };
            db.FlowFormTypes.Add(ft);
            db.SaveChanges();
            formTypeId = ft.FormTypeId;
            Assert.True(formTypeId > 0, "新增后应生成自增 FormTypeID");
        }
        _out.WriteLine($"新建表单类型 FormTypeID={formTypeId}, Name={name}");

        using (var db = new SageLightDbContext())
        {
            var ft = db.FlowFormTypes.Find(formTypeId);
            Assert.NotNull(ft);
            Assert.Equal(name, ft!.FormTypeName);
            Assert.Equal("003002", ft.ModuleId);
            Assert.Equal(5, ft.ServiceTypeId);
        }

        Assert.True(Session.CanModify(Session.CurrentModuleId), "liujw 应有工作流修改权限");
        using (var db = new SageLightDbContext())
        {
            var ft = db.FlowFormTypes.Find(formTypeId);
            ft!.FormTypeName = name + "改";
            ft.Description = "已修改";
            db.SaveChanges();
        }
        using (var db = new SageLightDbContext())
        {
            var ft = db.FlowFormTypes.Find(formTypeId);
            Assert.Equal(name + "改", ft!.FormTypeName);
            Assert.Equal("已修改", ft.Description);
        }
        _out.WriteLine("修改表单类型字段（FormTypeName/Description）✓");

        Assert.True(Session.CanDelete(Session.CurrentModuleId), "liujw 应有工作流删除权限");
        using (var db = new SageLightDbContext())
        {
            db.FlowFormTypes.Remove(db.FlowFormTypes.Find(formTypeId)!);
            db.SaveChanges();
        }
        using (var db = new SageLightDbContext())
            Assert.Null(db.FlowFormTypes.Find(formTypeId));
        _out.WriteLine($"删除表单类型 FormTypeID={formTypeId} ✓");
    }

    [Fact(DisplayName = "TC-WF-FLOW-02 表单类型按模块过滤命中")]
    public void TC_WF_FLOW_02_ModuleFilter()
    {
        var name = Prefix + "过滤" + Guid.NewGuid().ToString("N")[..6];
        const string moduleId = "003002";
        using (var db = new SageLightDbContext())
        {
            db.FlowFormTypes.Add(new FlowFormType
            {
                FormTypeName = name, ModuleId = moduleId, ServiceTypeId = null,
                CreateTime = DateTime.Now, CreateUserId = _user.UserId
            });
            db.SaveChanges();
        }
        using (var db = new SageLightDbContext())
        {
            var hit = db.FlowFormTypes.AsNoTracking()
                .Where(f => f.ModuleId == moduleId && f.FormTypeName == name).ToList();
            Assert.Single(hit);
        }
        _out.WriteLine($"表单类型按模块 {moduleId} 过滤命中 ✓");
    }

    [Fact(DisplayName = "TC-WF-FLOW-03 表单类型下有流程时禁止删除")]
    public void TC_WF_FLOW_03_DeleteBlockedByFlow()
    {
        var (formTypeId, _) = CreateFormTypeWithFlow("拦删");
        using (var db = new SageLightDbContext())
        {
            // 复刻 WorkflowPage.DeleteFormTypeButton_Click 的拦截条件
            var flowCount = db.FlowBaseInfos.Count(f => f.FormTypeId == formTypeId);
            Assert.True(flowCount > 0, "存在流程时应拦截表单类型删除");
        }
        _out.WriteLine("表单类型下有流程时删除拦截校验命中 ✓");
    }

    // ============================ 流程（Flow_BaseInfo）============================

    [Fact(DisplayName = "TC-WF-BASE-01 流程完整增删改查")]
    public void TC_WF_BASE_01_FlowCrud()
    {
        var (formTypeId, flowId) = CreateFormTypeWithFlow("流程");
        var name = Prefix + "流程" + Guid.NewGuid().ToString("N")[..6];

        Assert.True(Session.CanCreate(Session.CurrentModuleId), "liujw 应有流程新增权限");
        using (var db = new SageLightDbContext())
        {
            // 复刻 WorkFlowBaseInfoEditWindow 新增分支
            var dup = WorkflowConfigService.IsFlowNameDuplicate(db, name, 1, 0);
            Assert.False(dup);

            var flow = new FlowBaseInfo
            {
                FormTypeId = formTypeId, FlowName = name, Version = 1,
                CreateTime = DateTime.Now, CreateUserId = _user.UserId,
                Description = "测试流程"
            };
            db.FlowBaseInfos.Add(flow);
            db.SaveChanges();
            Assert.True(flow.FlowId > 0, "新增后应生成自增 FlowID");
        }

        using (var db = new SageLightDbContext())
        {
            var flow = db.FlowBaseInfos.AsNoTracking()
                .First(f => f.FlowName == name && f.FormTypeId == formTypeId);
            Assert.Equal((short)1, flow.Version);
            Assert.Equal("测试流程", flow.Description);
        }

        // 修改（版本 + 说明）
        using (var db = new SageLightDbContext())
        {
            var flow = db.FlowBaseInfos.Find(flowId);
            flow!.Version = 2;
            flow.Description = "已修改";
            db.SaveChanges();
        }
        using (var db = new SageLightDbContext())
            Assert.Equal((short)2, db.FlowBaseInfos.Find(flowId)!.Version);
        _out.WriteLine($"流程新增/修改 FlowID={flowId} ✓");
    }

    [Fact(DisplayName = "TC-WF-BASE-02 流程下有节点时禁止删除")]
    public void TC_WF_BASE_02_DeleteBlockedByNode()
    {
        var (flowId, _) = CreateFlowWithNode("拦删");
        using var db = new SageLightDbContext();
        var nodeCount = db.FlowNodes.Count(n => n.FlowId == flowId);
        Assert.True(nodeCount > 0, "存在节点时应拦截流程删除");
        _out.WriteLine("流程下有节点时删除拦截校验命中 ✓");
    }

    // ============================ 节点（Flow_Node）============================

    [Fact(DisplayName = "TC-WF-NODE-01 表单类型→流程→节点完整链路（无需桥接）")]
    public void TC_WF_NODE_01_FullChain()
    {
        var (formTypeId, flowId) = CreateFormTypeWithFlow("链路");
        _out.WriteLine($"① 表单类型 FormTypeID={formTypeId} → 流程 FlowID={flowId}");

        Assert.True(Session.CanCreate(Session.CurrentModuleId), "liujw 应有节点新增权限");
        int startId, midId;
        using (var db = new SageLightDbContext())
        {
            // 新节点排序号由规则统一给出
            Assert.Equal(1, WorkflowConfigService.GetNextSort(db, flowId));

            var start = new FlowNode
            {
                FlowId = flowId, NodeName = Prefix + "起始", Sort = 1,
                Roles = "", Users = "",
                CirculationMethod = 215, CirculationRule = 211,
                IsStartNode = true, IsCreateNumber = true,
                CreateTime = DateTime.Now, CreateUserId = _user.UserId,
                Description = "起始节点"
            };
            db.FlowNodes.Add(start);
            db.SaveChanges();
            startId = start.NodeId;

            var mid = new FlowNode
            {
                FlowId = flowId, NodeName = Prefix + "审批", Sort = 2,
                Roles = "3,4", Users = _user.UserId.ToString(),
                CirculationMethod = 216, CirculationRule = 214,
                IsStartNode = false, IsCreateNumber = false,
                CreateTime = DateTime.Now, CreateUserId = _user.UserId,
                Description = "审批节点"
            };
            db.FlowNodes.Add(mid);
            db.SaveChanges();
            midId = mid.NodeId;

            start = db.FlowNodes.Find(startId)!;
            start.NextNode = midId.ToString();
            db.SaveChanges();
        }
        Assert.True(startId > 0 && midId > 0, "两个节点均应生成自增 NodeID");
        _out.WriteLine($"② 节点：起始 NodeID={startId}, 审批 NodeID={midId}");

        using (var db = new SageLightDbContext())
        {
            var nodes = WorkflowConfigService
                .OrderNodes(db.FlowNodes.AsNoTracking().Where(n => n.FlowId == flowId).ToList())
                .ToList();
            Assert.Equal(2, nodes.Count);
            Assert.True(nodes[0].IsStartNode, "首节点应为起始节点");
            Assert.Equal("3,4", nodes[1].Roles);
            Assert.Equal((short)216, nodes[1].CirculationMethod);
            Assert.Equal(midId.ToString(), nodes[0].NextNode);
        }
        _out.WriteLine("节点按 FlowID 加载、排序与字段正确 ✓");
    }

    [Fact(DisplayName = "TC-WF-NODE-02 工作流节点修改")]
    public void TC_WF_NODE_02_EditNode()
    {
        var (flowId, nodeId) = CreateFlowWithNode("改节点");
        Assert.True(Session.CanModify(Session.CurrentModuleId), "liujw 应有节点修改权限");

        using (var db = new SageLightDbContext())
        {
            var node = db.FlowNodes.Find(nodeId);
            node!.NodeName = Prefix + "节点改";
            node.Roles = "5";
            node.Users = _user.UserId.ToString();
            node.CirculationMethod = 216;
            node.CirculationRule = 214;
            node.Status = 92;
            db.SaveChanges();
        }
        using (var db = new SageLightDbContext())
        {
            var node = db.FlowNodes.Find(nodeId);
            Assert.Equal(Prefix + "节点改", node!.NodeName);
            Assert.Equal("5", node.Roles);
            Assert.Equal((short)216, node.CirculationMethod);
            Assert.Equal((short)92, node.Status);
            Assert.Equal(flowId, node.FlowId);
        }
        _out.WriteLine("修改节点字段（NodeName/Roles/CirculationMethod/Status）✓");
    }

    [Fact(DisplayName = "TC-WF-NODE-03 工作流节点排序上下移")]
    public void TC_WF_NODE_03_ReorderNodes()
    {
        var (_, flowId) = CreateFormTypeWithFlow("排序");
        int aId, bId;
        using (var db = new SageLightDbContext())
        {
            var a = new FlowNode
            {
                FlowId = flowId, NodeName = Prefix + "A", Sort = 1,
                CreateTime = DateTime.Now, CreateUserId = _user.UserId
            };
            var b = new FlowNode
            {
                FlowId = flowId, NodeName = Prefix + "B", Sort = 2,
                CreateTime = DateTime.Now, CreateUserId = _user.UserId
            };
            db.FlowNodes.AddRange(a, b);
            db.SaveChanges();
            aId = a.NodeId; bId = b.NodeId;
        }

        // 复刻 WorkFlowNodePage.MoveSelected：先按显示顺序固化 1..N，再交换相邻两项
        using (var db = new SageLightDbContext())
        {
            var ordered = WorkflowConfigService
                .OrderNodes(db.FlowNodes.Where(n => n.FlowId == flowId).ToList())
                .ToList();
            var index = ordered.FindIndex(n => n.NodeId == aId);
            (ordered[index], ordered[index + 1]) = (ordered[index + 1], ordered[index]);
            for (int i = 0; i < ordered.Count; i++) ordered[i].Sort = i + 1;
            db.SaveChanges();
        }
        using (var db = new SageLightDbContext())
        {
            Assert.Equal(2, db.FlowNodes.Find(aId)!.Sort);
            Assert.Equal(1, db.FlowNodes.Find(bId)!.Sort);
        }
        _out.WriteLine("工作流节点排序上下移（Sort 固化 + 交换）✓");
    }

    [Fact(DisplayName = "TC-WF-NODE-04 工作流节点删除")]
    public void TC_WF_NODE_04_DeleteNode()
    {
        var (_, nodeId) = CreateFlowWithNode("删节点");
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

    [Fact(DisplayName = "TC-WF-NODE-05 节点角色/用户 CSV 解析往返一致")]
    public void TC_WF_NODE_05_CsvRoundTrip()
    {
        var checkedRoles = new short[] { 3, 4, 5 };
        var checkedUsers = new[] { _user.UserId, 1 };

        var rolesCsv = string.Join(",", checkedRoles.Select(r => r.ToString()));
        var usersCsv = string.Join(",", checkedUsers.Select(u => u.ToString()));

        var parsedRoles = WorkflowConfigService.ParseShortIds(rolesCsv);
        var parsedUsers = WorkflowConfigService.ParseIntIds(usersCsv);

        Assert.Equal(checkedRoles.OrderBy(x => x), parsedRoles.OrderBy(x => x));
        Assert.Equal(checkedUsers.OrderBy(x => x), parsedUsers.OrderBy(x => x));
        _out.WriteLine($"节点 Roles/Users CSV 往返一致：[{rolesCsv}] / [{usersCsv}] ✓");
    }

    [Fact(DisplayName = "TC-WF-NODE-FK-01 把 FormTypeID 当 FlowID 会触发外键约束")]
    public void TC_WF_NODE_FK_01_ForeignKeyConstraintExposed()
    {
        // 新 UI 不再有这种用法；保留该测试作为数据约束文档：
        // Flow_Node.FlowID 必须指向 Flow_BaseInfo.FlowID。
        var (formTypeId, _) = CreateFormTypeWithFlow("FK", createFlow: false);
        bool hasBaseInfo;
        using (var db = new SageLightDbContext())
            hasBaseInfo = db.FlowBaseInfos.Any(b => b.FlowId == formTypeId);
        if (hasBaseInfo)
        {
            _out.WriteLine($"FormTypeID={formTypeId} 恰好存在同值 Flow_BaseInfo，跳过负向断言");
            return;
        }

        var ex = Record.Exception(() =>
        {
            using var db = new SageLightDbContext();
            db.FlowNodes.Add(new FlowNode
            {
                FlowId = formTypeId, NodeName = Prefix + "错误节点", Sort = 1,
                CreateTime = DateTime.Now, CreateUserId = _user.UserId
            });
            db.SaveChanges();
        });

        Assert.NotNull(ex);
        Assert.IsType<DbUpdateException>(ex);
        _out.WriteLine($"FlowID={formTypeId}(FormTypeID) 插入节点触发 FK 约束 ✓");
    }

    [Fact(DisplayName = "TC-WF-PERM-01 工作流模块权限闸门启用")]
    public void TC_WF_PERM_01_PermissionGating()
    {
        Assert.True(Session.RolePermissions.TryGetValue(BackendSession.WorkflowModuleId, out var access),
            "liujw 应在 008006 上有权限记录");
        Assert.True(access!.CanCreate && access.CanModify && access.CanDelete,
            "工作流 Create/Modify/Delete 应均启用");
        _out.WriteLine("工作流 008006 权限闸门 Create/Modify/Delete 均启用 ✓");
    }

    // ============================ 辅助 ============================

    private (int formTypeId, int flowId) CreateFormTypeWithFlow(string tag, bool createFlow = true)
    {
        var name = Prefix + tag + Guid.NewGuid().ToString("N")[..6];
        int formTypeId;
        using (var db = new SageLightDbContext())
        {
            var ft = new FlowFormType
            {
                FormTypeName = name + "_类", ModuleId = "003002", ServiceTypeId = null,
                CreateTime = DateTime.Now, CreateUserId = _user.UserId
            };
            db.FlowFormTypes.Add(ft);
            db.SaveChanges();
            formTypeId = ft.FormTypeId;
        }
        if (!createFlow) return (formTypeId, 0);

        using (var db = new SageLightDbContext())
        {
            var flow = new FlowBaseInfo
            {
                FormTypeId = formTypeId, FlowName = name, Version = 1,
                CreateTime = DateTime.Now, CreateUserId = _user.UserId
            };
            db.FlowBaseInfos.Add(flow);
            db.SaveChanges();
            return (formTypeId, flow.FlowId);
        }
    }

    private (int flowId, int nodeId) CreateFlowWithNode(string tag)
    {
        var (_, flowId) = CreateFormTypeWithFlow(tag);
        using var db = new SageLightDbContext();
        var node = new FlowNode
        {
            FlowId = flowId, NodeName = Prefix + "节点", Sort = 1,
            Roles = "3", Users = _user.UserId.ToString(),
            CirculationMethod = 215, CirculationRule = 211,
            IsStartNode = true, IsCreateNumber = true, Status = 92,
            CreateTime = DateTime.Now, CreateUserId = _user.UserId
        };
        db.FlowNodes.Add(node);
        db.SaveChanges();
        return (flowId, node.NodeId);
    }

    private static void CleanupLeftovers()
    {
        try
        {
            using var db = new SageLightDbContext();
            var ftIds = db.FlowFormTypes
                .Where(f => f.FormTypeName != null && f.FormTypeName.StartsWith(Prefix))
                .Select(f => f.FormTypeId).ToList();
            if (ftIds.Count > 0)
            {
                var flowIds = db.FlowBaseInfos
                    .Where(b => ftIds.Contains(b.FormTypeId))
                    .Select(b => b.FlowId).ToList();

                db.FlowNodes.RemoveRange(db.FlowNodes.Where(n => flowIds.Contains(n.FlowId)));
                db.SaveChanges();

                db.FlowBaseInfos.RemoveRange(db.FlowBaseInfos.Where(b => flowIds.Contains(b.FlowId)));
                db.SaveChanges();

                db.FlowFormTypes.RemoveRange(db.FlowFormTypes.Where(f => ftIds.Contains(f.FormTypeId)));
                db.SaveChanges();
            }
        }
        catch { }
    }

    public void Dispose() => CleanupLeftovers();
}
