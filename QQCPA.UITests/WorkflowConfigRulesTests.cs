using System;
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
/// 工作流配置规则直测（老系统 WorkflowPage / WorkFlowNodePage 的校验与约束）：
///   - 名称必填、长度上限、不得含标点（DataValidator.IsNameValid 的同一组字符）
///   - 流程 (FlowName, Version) 全局唯一
///   - 节点名称在同一流程内唯一
///   - 同一流程仅允许一个起始节点、一个生成编号节点
///   - 节点排序号按当前最大值 +1
///
/// 这些规则被 WorkFlowFormTypeEditWindow / WorkFlowBaseInfoEditWindow /
/// WorkFlowNodeEditWindow 共同调用；放在 Service 里便于后端直测。
/// </summary>
[Collection("QQCPA App")]
public sealed class WorkflowConfigRulesTests : IDisposable
{
    private const string Prefix = "UITWFR_";

    private readonly ITestOutputHelper _out;
    private readonly SysUser _user;

    public WorkflowConfigRulesTests(ITestOutputHelper output)
    {
        _out = output;
        _user = BackendSession.LoginAsTestUser();
        Session.CurrentModuleId = BackendSession.WorkflowModuleId;
        CleanupLeftovers();
    }

    [Fact(DisplayName = "TC-WF-RULE-01 名称校验：必填/长度/标点")]
    public void TC_WF_RULE_01_NameValidation()
    {
        Assert.Equal("名称不能为空值", WorkflowConfigService.ValidateName("  ", 20));
        Assert.Equal("名称长度不能超过20个字符", WorkflowConfigService.ValidateName(new string('测', 21), 20));
        Assert.Equal("名称不能含有标点", WorkflowConfigService.ValidateName("项目,流程", 20));
        Assert.Equal("名称不能含有标点", WorkflowConfigService.ValidateName("项目。流程", 20));
        Assert.Equal("名称不能含有标点", WorkflowConfigService.ValidateName("项目/流程", 20));
        Assert.Null(WorkflowConfigService.ValidateName("项目审批流程", 20));
        _out.WriteLine("名称校验（空/超长/中英文标点/合法）✓");
    }

    [Fact(DisplayName = "TC-WF-RULE-02 流程 (名称,版本) 全局唯一")]
    public void TC_WF_RULE_02_FlowNameUnique()
    {
        var name = Prefix + "唯一" + Guid.NewGuid().ToString("N")[..6];
        int formTypeId, flowId;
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

            var flow = new FlowBaseInfo
            {
                FormTypeId = formTypeId, FlowName = name, Version = 1,
                CreateTime = DateTime.Now, CreateUserId = _user.UserId
            };
            db.FlowBaseInfos.Add(flow);
            db.SaveChanges();
            flowId = flow.FlowId;
        }

        using (var db = new SageLightDbContext())
        {
            Assert.True(WorkflowConfigService.IsFlowNameDuplicate(db, name, 1, 0),
                "同名同版本应判重");
            Assert.False(WorkflowConfigService.IsFlowNameDuplicate(db, name, 2, 0),
                "同名不同版本不算重复");
            Assert.False(WorkflowConfigService.IsFlowNameDuplicate(db, name, 1, flowId),
                "排除自身后不算重复");
        }
        _out.WriteLine("流程名称+版本唯一性判定（同名同版/不同版/排除自身）✓");
    }

    [Fact(DisplayName = "TC-WF-RULE-03 节点名称在同一流程内唯一")]
    public void TC_WF_RULE_03_NodeNameUnique()
    {
        var (flowId, nodeId) = CreateFlowWithNode("唯一");
        using var db = new SageLightDbContext();
        Assert.True(WorkflowConfigService.IsNodeNameDuplicate(db, flowId, Prefix + "节点", 0),
            "同流程同名节点应判重");
        Assert.False(WorkflowConfigService.IsNodeNameDuplicate(db, flowId, Prefix + "节点", nodeId),
            "排除自身后不算重复");
        Assert.False(WorkflowConfigService.IsNodeNameDuplicate(db, flowId, Prefix + "另一个节点", 0),
            "不同名称不重复");
        _out.WriteLine("节点名称流程内唯一性判定 ✓");
    }

    [Fact(DisplayName = "TC-WF-RULE-04 起始节点/生成编号节点全流程唯一")]
    public void TC_WF_RULE_04_SingleStartAndCreateNumber()
    {
        var (flowId, firstId) = CreateFlowWithNode("首节点");
        using var db = new SageLightDbContext();
        var second = new FlowNode
        {
            FlowId = flowId, NodeName = Prefix + "次节点", Sort = 2,
            IsStartNode = true, IsCreateNumber = true,
            CirculationMethod = 215, CirculationRule = 211,
            CreateTime = DateTime.Now, CreateUserId = _user.UserId
        };
        db.FlowNodes.Add(second);
        db.SaveChanges();

        WorkflowConfigService.ClearOtherStartNodes(db, flowId, second.NodeId);
        WorkflowConfigService.ClearOtherCreateNumberNodes(db, flowId, second.NodeId);
        db.SaveChanges();

        using var verify = new SageLightDbContext();
        var startNodes = verify.FlowNodes.Where(n => n.FlowId == flowId && n.IsStartNode).ToList();
        var numberNodes = verify.FlowNodes.Where(n => n.FlowId == flowId && n.IsCreateNumber == true).ToList();
        Assert.Single(startNodes);
        Assert.Equal(second.NodeId, startNodes[0].NodeId);
        Assert.Single(numberNodes);
        Assert.Equal(second.NodeId, numberNodes[0].NodeId);
        Assert.False(verify.FlowNodes.Find(firstId)!.IsStartNode, "旧起始节点应被清除");
        _out.WriteLine("起始节点/生成编号节点唯一性（保存时清除其他节点）✓");
    }

    [Fact(DisplayName = "TC-WF-RULE-05 新节点排序号 = 当前最大值 + 1")]
    public void TC_WF_RULE_05_NextSort()
    {
        var (flowId, _) = CreateFlowWithNode("排序");
        using var db = new SageLightDbContext();
        Assert.Equal(2, WorkflowConfigService.GetNextSort(db, flowId));
        _out.WriteLine("节点排序号 max+1 ✓");
    }

    [Fact(DisplayName = "TC-WF-RULE-06 发票冲销表单类型也按发票模块处理")]
    public void TC_WF_RULE_06_ReversalFormTypeIsInvoiceModule()
    {
        // 冲销流程与发票流程共用 Fina_InvoiceState 状态字典；
        // 项目表单类型仍不得被识别为发票模块（否则项目流程会误用发票状态字典/误豁免编号生成）。
        Assert.True(WorkflowConfigService.IsInvoiceModule(WorkflowConfigService.ReversalFormTypeModuleId));
        Assert.True(WorkflowConfigService.IsInvoiceModule(WorkflowConfigService.InvoiceModuleId));
        Assert.False(WorkflowConfigService.IsInvoiceModule("003002001"));
        _out.WriteLine("发票模块判定涵盖 004003001 + 004005001，项目表单仍为 false ✓");
    }

    // ============================ 辅助 ============================

    private (int flowId, int nodeId) CreateFlowWithNode(string tag)
    {
        var name = Prefix + tag + Guid.NewGuid().ToString("N")[..6];
        int flowId, nodeId;
        using var db = new SageLightDbContext();
        var ft = new FlowFormType
        {
            FormTypeName = name + "_类", ModuleId = "003002",
            CreateTime = DateTime.Now, CreateUserId = _user.UserId
        };
        db.FlowFormTypes.Add(ft);
        db.SaveChanges();

        var flow = new FlowBaseInfo
        {
            FormTypeId = ft.FormTypeId, FlowName = name, Version = 1,
            CreateTime = DateTime.Now, CreateUserId = _user.UserId
        };
        db.FlowBaseInfos.Add(flow);
        db.SaveChanges();
        flowId = flow.FlowId;

        var node = new FlowNode
        {
            FlowId = flowId, NodeName = Prefix + "节点", Sort = 1,
            IsStartNode = true, IsCreateNumber = true,
            CirculationMethod = 215, CirculationRule = 211,
            CreateTime = DateTime.Now, CreateUserId = _user.UserId
        };
        db.FlowNodes.Add(node);
        db.SaveChanges();
        nodeId = node.NodeId;
        return (flowId, nodeId);
    }

    private static void CleanupLeftovers()
    {
        try
        {
            using var db = new SageLightDbContext();
            var ftIds = db.FlowFormTypes
                .Where(f => f.FormTypeName != null && f.FormTypeName.StartsWith(Prefix))
                .Select(f => f.FormTypeId).ToList();
            if (ftIds.Count == 0) return;
            var flowIds = db.FlowBaseInfos
                .Where(b => ftIds.Contains(b.FormTypeId))
                .Select(b => b.FlowId).ToList();
            db.FlowNodes.RemoveRange(db.FlowNodes.Where(n => flowIds.Contains(n.FlowId)));
            db.FlowBaseInfos.RemoveRange(db.FlowBaseInfos.Where(b => flowIds.Contains(b.FlowId)));
            db.SaveChanges();
            db.FlowFormTypes.RemoveRange(db.FlowFormTypes.Where(f => ftIds.Contains(f.FormTypeId)));
            db.SaveChanges();
        }
        catch { }
    }

    public void Dispose() => CleanupLeftovers();
}
