using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Models;
using System;
using System.Collections.Generic;
using System.Linq;

namespace QQCPA.Services;

/// <summary>
/// 工作流配置规则（对应老系统 WorkflowPage / WorkFlowNodePage 中的校验与约束）。
///
/// 数据层次（与老系统一致）：
///   Flow_FormType（表单类型）
///     └─ Flow_BaseInfo（流程，运行期启动的就是它）
///          └─ Flow_Node（节点，FlowID 外键指向 Flow_BaseInfo.FlowID）
///
/// 这些规则被 <c>WorkFlowFormTypeEditWindow</c>、<c>WorkFlowBaseInfoEditWindow</c>、
/// <c>WorkFlowNodeEditWindow</c> 共用；抽成纯规则便于后端直测。
/// </summary>
public static class WorkflowConfigService
{
    /// <summary>老系统 DataValidator.IsNameValid 的同一组标点字符。</summary>
    public const string PunctuationChars = ",.!?，。！——、？/\\";

    /// <summary>发票表单类型的模块编号（决定节点状态取 Sys_Dictionary 的 Fina_InvoiceState）。</summary>
    public const string InvoiceModuleId = "004003001";

    /// <summary>发票冲销表单类型的模块编号（与发票共用 Fina_InvoiceState 状态字典）。</summary>
    public const string ReversalFormTypeModuleId = "004005001";

    /// <summary>
    /// 名称校验：必填、长度、不得含标点。
    /// 返回 null 表示通过；否则返回给用户看的错误消息。
    /// </summary>
    public static string ValidateName(string name, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(name))
            return "名称不能为空值";
        if (name.Length > maxLength)
            return $"名称长度不能超过{maxLength}个字符";
        if (name.Any(c => PunctuationChars.IndexOf(c) >= 0))
            return "名称不能含有标点";
        return null;
    }

    /// <summary>
    /// 流程名称唯一性：老系统按 (FlowName, Version) 全局判重，排除自身 FlowID。
    /// </summary>
    public static bool IsFlowNameDuplicate(
        SageLightDbContext db, string name, short? version, int excludeFlowId)
    {
        return db.FlowBaseInfos.AsNoTracking().Any(f =>
            f.FlowId != excludeFlowId &&
            f.FlowName == name &&
            f.Version == version);
    }

    /// <summary>
    /// 节点名称唯一性：同一流程内唯一，排除自身 NodeID。
    /// </summary>
    public static bool IsNodeNameDuplicate(
        SageLightDbContext db, int flowId, string name, int excludeNodeId)
    {
        return db.FlowNodes.AsNoTracking().Any(n =>
            n.FlowId == flowId &&
            n.NodeId != excludeNodeId &&
            n.NodeName == name);
    }

    /// <summary>
    /// 同一流程只允许一个起始节点：保存时将其他节点清零。
    /// keepNodeId = 0 表示新节点尚未落库，其他节点全部清零。
    /// </summary>
    public static void ClearOtherStartNodes(SageLightDbContext db, int flowId, int keepNodeId)
    {
        var others = db.FlowNodes
            .Where(n => n.FlowId == flowId && n.NodeId != keepNodeId && n.IsStartNode)
            .ToList();
        foreach (var node in others) node.IsStartNode = false;
    }

    /// <summary>
    /// 同一流程只允许一个生成编号节点：保存时将其他节点清零。
    /// </summary>
    public static void ClearOtherCreateNumberNodes(SageLightDbContext db, int flowId, int keepNodeId)
    {
        var others = db.FlowNodes
            .Where(n => n.FlowId == flowId && n.NodeId != keepNodeId && n.IsCreateNumber == true)
            .ToList();
        foreach (var node in others) node.IsCreateNumber = false;
    }

    /// <summary>
    /// 新节点排序号：当前流程最大 Sort + 1（历史数据 Sort 全为 NULL，按 0 处理）。
    /// </summary>
    public static int GetNextSort(SageLightDbContext db, int flowId)
    {
        var max = db.FlowNodes.AsNoTracking()
            .Where(n => n.FlowId == flowId)
            .Max(n => n.Sort);
        return (max ?? 0) + 1;
    }

    /// <summary>
    /// 节点显示顺序：Sort 升序（NULL 视为 0），同序按 NodeID。
    /// 历史数据的 Sort 全为 NULL，因此排在新增节点（Sort ≥ 1）之前；
    /// 上移/下移时会把显示顺序固化 1..N，之后排序即稳定。
    /// </summary>
    public static IEnumerable<FlowNode> OrderNodes(IEnumerable<FlowNode> nodes)
    {
        return nodes.OrderBy(n => n.Sort ?? 0).ThenBy(n => n.NodeId);
    }

    /// <summary>该表单类型是否属于发票模块（决定节点状态字典；冲销流程同属发票模块）。</summary>
    public static bool IsInvoiceModule(string moduleId)
        => string.Equals(moduleId, InvoiceModuleId, StringComparison.OrdinalIgnoreCase)
        || string.Equals(moduleId, ReversalFormTypeModuleId, StringComparison.OrdinalIgnoreCase);

    /// <summary>项目类节点状态：Sys_ProjectDictionary.ProjectDictionary = "Status"。</summary>
    public static List<SysProjectDictionary> LoadProjectStatuses(SageLightDbContext db)
    {
        return db.SysProjectDictionaries.AsNoTracking()
            .Where(d => d.ProjectDictionary == "Status")
            .OrderBy(d => d.Sort)
            .ThenBy(d => d.ProjectDictionaryId)
            .ToList();
    }

    /// <summary>发票类节点状态：Sys_Dictionary TableName='Fina_InvoiceState'。</summary>
    public static List<SysDictionary> LoadInvoiceStates(SageLightDbContext db)
    {
        return db.SysDictionaries.AsNoTracking()
            .Where(d => d.TableName == "Fina_InvoiceState" && d.Type == "Fina_Invoice")
            .OrderBy(d => d.Sort)
            .ThenBy(d => d.DictionaryId)
            .ToList();
    }

    /// <summary>办理方式：215=默认办理人、216=选择办理人。</summary>
    public static List<SysDictionary> LoadCirculationMethods(SageLightDbContext db)
    {
        return db.SysDictionaries.AsNoTracking()
            .Where(d => d.TableName == "Flow_Node" && d.Type == "CirculationMethod")
            .OrderBy(d => d.Sort)
            .ThenBy(d => d.DictionaryId)
            .ToList();
    }

    /// <summary>办理规则：211=单人、214=多人。</summary>
    public static List<SysDictionary> LoadCirculationRules(SageLightDbContext db)
    {
        return db.SysDictionaries.AsNoTracking()
            .Where(d => d.TableName == "Flow_Node" && d.Type == "CirculationRule")
            .OrderBy(d => d.Sort)
            .ThenBy(d => d.DictionaryId)
            .ToList();
    }

    /// <summary>服务类型下拉：老系统取 Sys_FileDictionary 的 Level 1 + Level 2（扁平展示）。</summary>
    public static List<SysFileDictionary> LoadServiceTypes(SageLightDbContext db)
    {
        return db.SysFileDictionaries.AsNoTracking()
            .Where(d => d.FileType == "ServiceSystem" && (d.Level == 1 || d.Level == 2))
            .OrderBy(d => d.Level)
            .ThenBy(d => d.Sort)
            .ThenBy(d => d.FileDictionaryId)
            .ToList();
    }

    /// <summary>解析逗号分隔的 ID 字符串。</summary>
    public static HashSet<short> ParseShortIds(string csv)
    {
        var set = new HashSet<short>();
        if (string.IsNullOrWhiteSpace(csv)) return set;
        foreach (var s in csv.Split(',', StringSplitOptions.RemoveEmptyEntries))
            if (short.TryParse(s.Trim(), out var v)) set.Add(v);
        return set;
    }

    /// <summary>解析逗号分隔的 ID 字符串。</summary>
    public static HashSet<int> ParseIntIds(string csv)
    {
        var set = new HashSet<int>();
        if (string.IsNullOrWhiteSpace(csv)) return set;
        foreach (var s in csv.Split(',', StringSplitOptions.RemoveEmptyEntries))
            if (int.TryParse(s.Trim(), out var v)) set.Add(v);
        return set;
    }
}
