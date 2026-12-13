using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using QQCPA.Server.Data;
using QQCPA.Server.Data.Entities;

namespace QQCPA.Server.Features.UC012_ProjectDetail;

/// <summary>启动流程时的候选流程（含起始节点名）。</summary>
public sealed record FlowCandidate(int FlowId, string FlowName, string StartNodeName);

/// <summary>流转界面需要的当前流程信息。</summary>
public sealed record FlowCurrentInfo(
    string FlowName,
    string NodeName,
    string DealUserNames,
    IReadOnlyList<FlowNextNode> NextNodes,
    bool CanBack);

public sealed record FlowNextNode(int NodeId, string NodeName, string DealUserNames);

public sealed record FlowActionResult(bool Success, string? Error)
{
    public static FlowActionResult Ok() => new(true, null);
    public static FlowActionResult Fail(string error) => new(false, error);
}

/// <summary>
/// 项目流程引擎（移植 WPF FlowWindow.xaml.cs 的 Start/Goto/Back + ProjectWindow 的
/// StartProject/SetFlowProject 校验 + ProjectNumberService 编号生成 + spSetRecordStatus 状态同步）。
/// 与 WPF 保持同库同表操作，Web 与桌面端可交替推进同一条流程。
/// </summary>
public sealed class FlowActionService : IFlowDialogOperations
{
    /// <summary>项目流程表单类型模块号（ResolveProjectModuleCode()+"001"）。发票冲销等模块不在本服务范围。</summary>
    public const string ProjectFlowModuleId = "003002001";

    /// <summary>项目状态值（移植 DataConfig.xml FlowStatus 段）。</summary>
    public static IReadOnlyDictionary<string, short> ProjectStatusValues { get; } =
        new Dictionary<string, short>
        {
            ["NotStart"] = 90, ["Process"] = 92, ["Verify"] = 93,
            ["Complete"] = 94, ["Finish"] = 95, ["Abort"] = 96,
        };

    private readonly SageLightDbContext _db;

    public FlowActionService(SageLightDbContext db) => _db = db;

    // ---- 查询（界面装配） ----

    /// <summary>启动模式的候选流程（移植 FlowCandidateService.Resolve：模块收窄 + 服务类型收窄 + 回退）。</summary>
    public async Task<List<FlowCandidate>> GetStartCandidatesAsync(int projectId)
    {
        var project = await FindProjectAsync(projectId);
        if (project is null) return new List<FlowCandidate>();
        var serviceTypeId = (int?)project.ServiceTypeId;

        var moduleHasFormTypes = await _db.FlowFormTypes.AsNoTracking()
            .AnyAsync(ft => ft.ModuleId == ProjectFlowModuleId);

        var query = _db.FlowBaseInfos.AsNoTracking()
            .Where(f => f.Flag == true || f.Flag == null);

        if (moduleHasFormTypes)
        {
            var formTypeIds = await _db.FlowFormTypes.AsNoTracking()
                .Where(ft => ft.ModuleId == ProjectFlowModuleId)
                .Select(ft => ft.FormTypeId)
                .ToListAsync();
            query = query.Where(f => formTypeIds.Contains(f.FormTypeId));
        }
        else if (serviceTypeId.HasValue)
        {
            var serviceTypeFormIds = await _db.FlowFormTypes.AsNoTracking()
                .Where(ft => ft.ServiceTypeId == serviceTypeId.Value)
                .Select(ft => ft.FormTypeId)
                .ToListAsync();
            query = query.Where(f => serviceTypeFormIds.Contains(f.FormTypeId));
        }
        else
        {
            return new List<FlowCandidate>();
        }

        var flows = await query.OrderBy(f => f.FlowName).ToListAsync();
        var formTypes = await _db.FlowFormTypes.AsNoTracking().ToListAsync();
        var formTypeById = formTypes.ToDictionary(ft => ft.FormTypeId);

        List<FlowBaseInfo> result = flows;
        if (serviceTypeId.HasValue)
        {
            var narrowed = flows
                .Where(f => f.FormTypeId is int formTypeId
                            && formTypeById.TryGetValue(formTypeId, out var ft)
                            && ft.ServiceTypeId == serviceTypeId.Value)
                .ToList();
            if (narrowed.Count > 0) result = narrowed;
        }

        var candidates = new List<FlowCandidate>();
        foreach (var flow in result)
        {
            var startNode = await _db.FlowNodes.AsNoTracking()
                .FirstOrDefaultAsync(n => n.FlowId == flow.FlowId && n.IsStartNode);
            candidates.Add(new FlowCandidate(flow.FlowId, flow.FlowName, startNode?.NodeName ?? "（未找到起始节点）"));
        }
        return candidates;
    }

    /// <summary>流转模式的当前流程信息（当前节点 + 下一节点选项 + 各自处理人）。</summary>
    public async Task<FlowCurrentInfo?> GetCurrentInfoAsync(int projectId)
    {
        var project = await FindProjectAsync(projectId);
        if (project?.TransationGuid is not string guid || guid.Length == 0) return null;

        var current = await _db.FlowDealTransations.AsNoTracking()
            .FirstOrDefaultAsync(t => t.TransationGuid == guid && t.IsCurrentDeal);
        if (current is null) return null;

        var flow = current.FlowId is int flowId
            ? await _db.FlowBaseInfos.AsNoTracking().FirstOrDefaultAsync(f => f.FlowId == flowId)
            : null;
        var currentNode = current.NodeId is int nodeId
            ? await _db.FlowNodes.AsNoTracking().FirstOrDefaultAsync(n => n.NodeId == nodeId)
            : null;

        var nextNodes = new List<FlowNextNode>();
        if (currentNode?.NextNode is { Length: > 0 } next)
        {
            var nextIds = next.Split(',', StringSplitOptions.RemoveEmptyEntries)
                .Select(s => int.TryParse(s.Trim(), out var id) && id > 0 ? id : 0)
                .Where(id => id > 0)
                .ToList();
            if (nextIds.Count > 0)
            {
                var nodes = await _db.FlowNodes.AsNoTracking()
                    .Where(n => nextIds.Contains(n.NodeId))
                    .OrderBy(n => n.Sort)
                    .ToListAsync();
                foreach (var node in nodes)
                    nextNodes.Add(new FlowNextNode(node.NodeId, node.NodeName, await ResolveNodeDealUsersAsync(node)));
            }
        }

        return new FlowCurrentInfo(
            flow?.FlowName ?? $"流程{current.FlowId}",
            currentNode?.NodeName ?? $"节点{current.NodeId}",
            await ResolveUserNamesAsync(current.ToDoUser),
            nextNodes,
            current.PreviousTransationId != null);
    }

    // ---- 操作 ----

    /// <summary>启动项目流程（移植 FlowWindow.ExecuteStart；报告信息为空的提示由页面在启动前给出）。</summary>
    public async Task<FlowActionResult> StartAsync(int projectId, int userId, int flowId, string? opinion)
    {
        var project = await _db.ProjBaseInfos.FirstOrDefaultAsync(p => p.ProjectId == projectId);
        if (project is null) return FlowActionResult.Fail("项目不存在。");

        if (string.IsNullOrWhiteSpace(project.TransationGuid))
        {
            project.TransationGuid = Guid.NewGuid().ToString().ToUpperInvariant();
            await _db.SaveChangesAsync();
        }

        var startNode = await _db.FlowNodes.AsNoTracking()
            .FirstOrDefaultAsync(n => n.FlowId == flowId && n.IsStartNode);
        if (startNode is null)
            return FlowActionResult.Fail("所选流程没有配置起始节点，请联系管理员。");

        var startNodeTracked = await _db.FlowNodes.FindAsync(startNode.NodeId);

        var transation = new FlowDealTransation
        {
            TransationGuid = project.TransationGuid,
            FlowId = flowId,
            NodeId = startNode.NodeId,
            IsCurrentDeal = true,
            DealFlag = 0,
            DealUser = "",
            ToDoUser = string.Join(",", await GetNodeDealUserIdsAsync(startNodeTracked)),
            CreateTime = DateTime.Now,
            CreateUserId = userId
        };
        _db.FlowDealTransations.Add(transation);
        // 先落库拿到自增主键，意见才能挂 FK（实体不映射导航，WPF 是靠 Transation 导航让 EF 排序的）。
        await _db.SaveChangesAsync();

        if (!string.IsNullOrWhiteSpace(opinion))
        {
            _db.FlowOpinions.Add(new FlowOpinion
            {
                TransationId = transation.TransationId,
                Opinion = opinion,
                CreateTime = DateTime.Now,
                UserId = userId
            });
            await _db.SaveChangesAsync();
        }

        await SyncRecordStatusAsync(flowId, startNode.NodeId, project.TransationGuid);
        await _db.SaveChangesAsync();

        var numberError = await GenerateNumbersIfNeededAsync(startNodeTracked, project.TransationGuid);
        return numberError is null ? FlowActionResult.Ok() : FlowActionResult.Fail(numberError);
    }

    /// <summary>
    /// 流转到下一节点（移植 FlowWindow.ExecuteGoto + ProjectWindow.SetFlowProject 的状态相关报告完整性校验）。
    /// nextNodeId 传空 = 流程结束。
    /// </summary>
    public async Task<FlowActionResult> GotoAsync(int projectId, int userId, int? nextNodeId, string? opinion)
    {
        var project = await FindProjectAsync(projectId);
        if (project is null) return FlowActionResult.Fail("项目不存在。");

        var validationError = await ValidateReportsBeforeGotoAsync(project);
        if (validationError is not null) return FlowActionResult.Fail(validationError);

        var current = await _db.FlowDealTransations
            .FirstOrDefaultAsync(t => t.TransationGuid == project.TransationGuid && t.IsCurrentDeal);
        if (current is null) return FlowActionResult.Fail("未找到当前流程处理记录，流程可能已结束。");

        var currentUserId = userId.ToString();
        if (!(current.DealUser ?? "").Contains(currentUserId))
            current.DealUser = string.IsNullOrEmpty(current.DealUser)
                ? currentUserId
                : current.DealUser + "," + currentUserId;
        current.DealFlag++;
        current.CompleteTime = DateTime.Now;

        if (!string.IsNullOrWhiteSpace(opinion))
        {
            _db.FlowOpinions.Add(new FlowOpinion
            {
                TransationId = current.TransationId,
                Opinion = opinion,
                CreateTime = DateTime.Now,
                UserId = userId
            });
        }

        FlowNode? enteredNode = null;
        if (nextNodeId is int id && id > 0)
        {
            current.IsCurrentDeal = false;
            enteredNode = await _db.FlowNodes.FindAsync(id);
            _db.FlowDealTransations.Add(new FlowDealTransation
            {
                TransationGuid = project.TransationGuid,
                FlowId = current.FlowId,
                NodeId = id,
                PreviousTransationId = current.TransationId,
                IsCurrentDeal = true,
                DealFlag = 0,
                DealUser = "",
                ToDoUser = string.Join(",", await GetNodeDealUserIdsAsync(enteredNode)),
                CreateTime = DateTime.Now,
                CreateUserId = userId
            });
        }
        else
        {
            current.IsCurrentDeal = false;
        }

        await _db.SaveChangesAsync();

        await SyncRecordStatusAsync(current.FlowId, nextNodeId ?? current.NodeId, project.TransationGuid);
        await _db.SaveChangesAsync();

        var numberError = await GenerateNumbersIfNeededAsync(enteredNode, project.TransationGuid);
        return numberError is null ? FlowActionResult.Ok() : FlowActionResult.Fail(numberError);
    }

    /// <summary>退回上一步（移植 FlowWindow.ExecuteBack / 老系统 spBackToLastStep）。</summary>
    public async Task<FlowActionResult> BackAsync(int projectId, int userId, string? opinion)
    {
        var project = await FindProjectAsync(projectId);
        if (project is null) return FlowActionResult.Fail("项目不存在。");

        var current = await _db.FlowDealTransations
            .FirstOrDefaultAsync(t => t.TransationGuid == project.TransationGuid && t.IsCurrentDeal);
        if (current is null) return FlowActionResult.Fail("未找到当前流程处理记录。");
        if (current.PreviousTransationId == null)
            return FlowActionResult.Fail("当前已是流程第一步，无法退回。");

        var prevTrans = await _db.FlowDealTransations.FindAsync(current.PreviousTransationId.Value);
        if (prevTrans is null) return FlowActionResult.Fail("未找到上一步处理记录。");

        // 1) 新增一条当前记录：复制上一节点的处理数据，处理人回到上一节点办理人
        var backTrans = new FlowDealTransation
        {
            TransationGuid = project.TransationGuid,
            FlowId = current.FlowId,
            NodeId = prevTrans.NodeId,
            PreviousTransationId = prevTrans.PreviousTransationId,
            CompleteTime = null,
            Reader = prevTrans.Reader,
            ToDoUser = prevTrans.DealUser,
            IsCurrentDeal = true,
            DealFlag = prevTrans.DealFlag,
            DealUser = userId.ToString(),
            CreateTime = DateTime.Now,
            CreateUserId = userId
        };
        _db.FlowDealTransations.Add(backTrans);
        await _db.SaveChangesAsync();

        // 2) 记录退回意见
        if (!string.IsNullOrWhiteSpace(opinion))
        {
            _db.FlowOpinions.Add(new FlowOpinion
            {
                TransationId = backTrans.TransationId,
                Opinion = opinion,
                CreateTime = DateTime.Now,
                UserId = userId
            });
        }

        // 3) 原当前记录完成并置为非当前
        current.CompleteTime = DateTime.Now;
        current.Reader = FilterUser(current.Reader, userId);
        current.ToDoUser = "";
        current.IsCurrentDeal = false;
        current.DealFlag = 1;
        current.DealUser = userId.ToString();

        await _db.SaveChangesAsync();

        // 4) 同步业务记录状态
        await SyncRecordStatusAsync(current.FlowId, backTrans.NodeId ?? prevTrans.NodeId, project.TransationGuid);
        await _db.SaveChangesAsync();
        return FlowActionResult.Ok();
    }

    /// <summary>当前用户是否流程待处理人（WPF SetCurrentUserControl 的判定）。</summary>
    public async Task<bool> IsCurrentHandlerAsync(int projectId, int userId)
    {
        var project = await FindProjectAsync(projectId);
        if (project?.TransationGuid is not string guid || guid.Length == 0) return false;
        var current = await _db.FlowDealTransations.AsNoTracking()
            .FirstOrDefaultAsync(t => t.TransationGuid == guid && t.IsCurrentDeal);
        var dealUserIds = current?.ToDoUser ?? "";
        var userIdStr = userId.ToString();
        return dealUserIds.Length > 0
            && ("," + dealUserIds + ",").Contains("," + userIdStr + ",");
    }

    // ---- 编号生成（移植 ProjectNumberService：项目编号 spGenerateProjectNumber + 合同编号 spGenerateContractNumber） ----

    /// <summary>合同「履行中」状态值（DataConfig.xml ContractStatus/Activity）。编号生成成功后同步。</summary>
    private const short ContractActivityStatus = 208;

    /// <summary>只有进入 isCreateNumber 节点的流转才生成编号。返回 null = 成功（或不适用）。</summary>
    private async Task<string?> GenerateNumbersIfNeededAsync(FlowNode? node, string? transationGuid)
    {
        if (node?.IsCreateNumber != true || string.IsNullOrWhiteSpace(transationGuid)) return null;
        return await GenerateForProjectByTransationGuidAsync(transationGuid);
    }

    private async Task<string?> GenerateForProjectByTransationGuidAsync(string transationGuid)
    {
        var project = await _db.ProjBaseInfos.FirstOrDefaultAsync(p => p.TransationGuid == transationGuid);
        if (project is null) return "未找到流程对应的项目";

        if (string.IsNullOrWhiteSpace(project.SequenceNumber))
        {
            // spGenerateProjectNumber 用 IS NOT NULL 判断是否已生成，空串会被误判。
            if (project.SequenceNumber != null)
            {
                project.SequenceNumber = null;
                await _db.SaveChangesAsync();
            }

            await ExecuteNumberProcAsync("dbo.spGenerateProjectNumber", "@TransationGUID", transationGuid);
            await _db.Entry(project).ReloadAsync();

            if (string.IsNullOrWhiteSpace(project.SequenceNumber))
                return "未配置项目编号规则（Proj_NumberRule），项目编号未生成";
        }

        if (project.ContractId > 0)
        {
            var contractError = await GenerateContractNumberAsync(project.ContractId);
            if (contractError is not null) return contractError;
        }
        return null;
    }

    private async Task<string?> GenerateContractNumberAsync(int contractId)
    {
        var contract = await _db.ContractBaseInfos.FirstOrDefaultAsync(c => c.ContractId == contractId);
        if (contract is null) return "合同不存在";
        if (!contract.IsAutoCreated || !string.IsNullOrWhiteSpace(contract.ContractNumber)) return null;

        // spGenerateContractNumber 会把 Name 无条件覆盖成 F_GetContracttNumber 的结果，
        // 失败时该值为 NULL——先记下应有名称，失败分支负责还原。
        var project = await _db.ProjBaseInfos.AsNoTracking()
            .FirstOrDefaultAsync(p => p.ContractId == contractId);
        var fallbackName = project?.Name ?? contract.Name;

        if (!string.IsNullOrWhiteSpace(contract.SequenceNumber))
        {
            // 补偿路径：SP 已提交（写入序号并把 Name 改成编号），但后续保存失败。
            contract.ContractNumber = await QueryContractNumberAsync(contractId);
            if (string.IsNullOrWhiteSpace(contract.ContractNumber))
            {
                contract.Name = fallbackName;
                await _db.SaveChangesAsync();
                return "合同编号计算为空（F_GetContracttNumber 返回 NULL）";
            }

            if (project != null) contract.Name = project.Name;
            contract.Status = ContractActivityStatus;
            await _db.SaveChangesAsync();
            return null;
        }

        await ExecuteNumberProcAsync("dbo.spGenerateContractNumber", "@ContractID", contractId);
        await _db.Entry(contract).ReloadAsync();

        if (string.IsNullOrWhiteSpace(contract.SequenceNumber))
        {
            contract.Name = fallbackName;
            await _db.SaveChangesAsync();
            return "未配置合同编号规则（Contract_NumberRule），合同编号未生成";
        }

        contract.ContractNumber = await QueryContractNumberAsync(contractId);
        if (string.IsNullOrWhiteSpace(contract.ContractNumber))
        {
            // 序号已被 SP 消耗，但编号算不出来：报失败并还原名称。
            contract.Name = fallbackName;
            await _db.SaveChangesAsync();
            return "合同编号计算为空（F_GetContracttNumber 返回 NULL）";
        }

        if (project != null) contract.Name = project.Name;
        contract.Status = ContractActivityStatus;
        await _db.SaveChangesAsync();
        return null;
    }

    /// <summary>在 Serializable 事务里执行编号存储过程（移植 ProjectNumberService.ExecuteNumberProc）。</summary>
    private async Task ExecuteNumberProcAsync(string procName, string paramName, object? value)
    {
        await using var tx = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        var conn = _db.Database.GetDbConnection();
        using var cmd = conn.CreateCommand();
        cmd.Transaction = _db.Database.CurrentTransaction!.GetDbTransaction();
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.CommandText = procName;

        var id = cmd.CreateParameter();
        id.ParameterName = paramName;
        id.Value = value ?? DBNull.Value;
        cmd.Parameters.Add(id);

        await cmd.ExecuteNonQueryAsync();
        await tx.CommitAsync();
    }

    private async Task<string?> QueryContractNumberAsync(int contractId)
    {
        var conn = _db.Database.GetDbConnection();
        var shouldOpen = conn.State != System.Data.ConnectionState.Open;
        if (shouldOpen) await conn.OpenAsync();
        try
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT dbo.F_GetContracttNumber(@ContractID)";
            var p = cmd.CreateParameter();
            p.ParameterName = "@ContractID";
            p.Value = contractId;
            cmd.Parameters.Add(p);
            return await cmd.ExecuteScalarAsync() as string;
        }
        finally
        {
            if (shouldOpen) await conn.CloseAsync();
        }
    }

    // ---- 内部：移植的共享逻辑 ----

    /// <summary>流转前按项目状态校验报告完整性（移植 ProjectWindow.SetFlowProject）。</summary>
    private async Task<string?> ValidateReportsBeforeGotoAsync(ProjBaseInfo project)
    {
        var reports = await _db.ProjReportInfos.AsNoTracking()
            .Where(r => r.ProjectId == project.ProjectId)
            .ToListAsync();
        var status = (short?)project.Status;
        var current = await LoadCurrentNodeNameAsync(project.TransationGuid);
        var isAssignNode = current?.Contains("分配") == true;

        if (status == ProjectStatusValues["Process"] && isAssignNode)
        {
            foreach (var r in reports)
            {
                if (r.ServiceCampanyId == null || r.SunServiceTypeId == null || r.ReportType == null)
                    return $"报告【{r.SunReportNumber}】的服务单位、服务子类或报告形式不完整。流转到分配节点前请先完善所有报告的基本信息。";
            }
        }

        if (status == ProjectStatusValues["Complete"])
        {
            foreach (var r in reports)
            {
                if (string.IsNullOrEmpty(r.TakenPerson) || r.TakenType == null || string.IsNullOrEmpty(r.PreventMark))
                    return $"报告【{r.SunReportNumber}】的领取人、领取方式或防伪编号不完整。在项目完成前请先完善所有报告的领取信息。";
            }
        }

        if (status == ProjectStatusValues["Verify"])
        {
            foreach (var r in reports)
            {
                if (r.ServiceCampanyId == null || r.SunServiceTypeId == null || r.ReportType == null
                    || string.IsNullOrEmpty(r.AccountantLeader))
                    return $"报告【{r.SunReportNumber}】的服务单位、服务子类、报告形式或签字人不完整。在审核前请先完善所有报告的基本信息。";
            }
        }

        return null;
    }

    private async Task<string?> LoadCurrentNodeNameAsync(string? transationGuid)
    {
        var current = await _db.FlowDealTransations.AsNoTracking()
            .Include(t => t.Node)
            .FirstOrDefaultAsync(t => t.TransationGuid == transationGuid && t.IsCurrentDeal);
        return current?.Node?.NodeName;
    }

    /// <summary>节点的处理人ID列表（Users 直取 + Roles 展开为用户）。</summary>
    private async Task<List<string>> GetNodeDealUserIdsAsync(FlowNode? node)
    {
        var userIds = new List<string>();
        if (node is null) return userIds;

        if (!string.IsNullOrEmpty(node.Users))
        {
            userIds.AddRange(node.Users.Split(',', StringSplitOptions.RemoveEmptyEntries)
                .Select(u => u.Trim()));
        }

        if (!string.IsNullOrEmpty(node.Roles))
        {
            var roleIds = node.Roles.Split(',', StringSplitOptions.RemoveEmptyEntries)
                .Select(r => short.TryParse(r.Trim(), out var id) ? id : (short?)null)
                .Where(id => id.HasValue)
                .Select(id => id!.Value)
                .ToList();
            if (roleIds.Count > 0)
            {
                var roleUserIds = await _db.SysUserRoles.AsNoTracking()
                    .Where(ur => roleIds.Contains(ur.RoleId))
                    .Select(ur => ur.UserId.ToString())
                    .Distinct()
                    .ToListAsync();
                foreach (var uid in roleUserIds)
                    if (!userIds.Contains(uid)) userIds.Add(uid);
            }
        }
        return userIds;
    }

    private async Task<string> ResolveNodeDealUsersAsync(FlowNode node)
    {
        var names = new List<string>();
        if (!string.IsNullOrEmpty(node.Users))
        {
            foreach (var part in node.Users.Split(',', StringSplitOptions.RemoveEmptyEntries))
            {
                if (int.TryParse(part.Trim(), out var uid))
                {
                    var name = await _db.SysUsers.AsNoTracking()
                        .Where(u => u.UserId == uid).Select(u => u.Name).FirstOrDefaultAsync();
                    if (name != null) names.Add(name);
                }
            }
        }
        if (!string.IsNullOrEmpty(node.Roles))
        {
            var roleIds = node.Roles.Split(',', StringSplitOptions.RemoveEmptyEntries)
                .Select(r => short.TryParse(r.Trim(), out var id) ? id : (short?)null)
                .Where(id => id.HasValue)
                .Select(id => id!.Value)
                .ToList();
            if (roleIds.Count > 0)
            {
                var roleUserNames = await _db.SysUserRoles.AsNoTracking()
                    .Where(ur => roleIds.Contains(ur.RoleId))
                    .Select(ur => ur.User.Name)
                    .ToListAsync();
                foreach (var name in roleUserNames)
                    if (!names.Contains(name)) names.Add(name);
            }
        }
        return names.Count > 0 ? string.Join(", ", names) : "（未指定处理人）";
    }

    private async Task<string> ResolveUserNamesAsync(string? userIdsStr)
    {
        if (string.IsNullOrEmpty(userIdsStr)) return "";
        var names = new List<string>();
        foreach (var part in userIdsStr.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            if (int.TryParse(part.Trim(), out var uid))
            {
                var name = await _db.SysUsers.AsNoTracking()
                    .Where(u => u.UserId == uid).Select(u => u.Name).FirstOrDefaultAsync();
                if (name != null) names.Add(name);
            }
        }
        return names.Count > 0 ? string.Join(", ", names) : userIdsStr;
    }

    /// <summary>
    /// 同步业务记录状态（复刻老系统 spSetRecordStatus，本项目流程只涉及 003002001 → Proj_BaseInfo.Status；
    /// 报告/发票等其他表单类型不属于项目流程模块，出现时直接跳过）。
    /// </summary>
    private async Task SyncRecordStatusAsync(int? flowId, int? nodeId, string transationGuid)
    {
        if (nodeId == null || string.IsNullOrEmpty(transationGuid)) return;

        var node = await _db.FlowNodes.AsNoTracking().FirstOrDefaultAsync(n => n.NodeId == nodeId.Value);
        if (node?.Status == null) return;

        var formTypeId = await _db.FlowBaseInfos.AsNoTracking()
            .Where(f => f.FlowId == flowId)
            .Select(f => (int?)f.FormTypeId)
            .FirstOrDefaultAsync();
        var moduleId = formTypeId is null
            ? null
            : await _db.FlowFormTypes.AsNoTracking()
                .Where(ft => ft.FormTypeId == formTypeId.Value)
                .Select(ft => ft.ModuleId)
                .FirstOrDefaultAsync();

        if (moduleId != ProjectFlowModuleId) return;

        var proj = await _db.ProjBaseInfos.FirstOrDefaultAsync(p => p.TransationGuid == transationGuid);
        if (proj != null) proj.Status = node.Status.Value;
    }

    private async Task<ProjBaseInfo?> FindProjectAsync(int projectId)
        => await _db.ProjBaseInfos.AsNoTracking().FirstOrDefaultAsync(p => p.ProjectId == projectId);

    /// <summary>过滤已处理的用户ID（等价老系统 dbo.F_FilterUserID）。</summary>
    private static string FilterUser(string? reader, int? userId)
    {
        if (string.IsNullOrEmpty(reader) || userId == null) return reader ?? "";
        var parts = reader.Split(new[] { ",", "，" }, StringSplitOptions.RemoveEmptyEntries)
            .Select(p => p.Trim())
            .Where(p => p != userId.Value.ToString())
            .ToList();
        return string.Join(",", parts);
    }
}
