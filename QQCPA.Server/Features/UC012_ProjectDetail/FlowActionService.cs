using System.Data;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using QQCPA.Server.Data;
using QQCPA.Server.Data.Entities;
using QQCPA.Server.Features.Shared;
using QQCPA.Server.Services.Auth;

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
/// 项目流程适配器：流程机制委托给 <see cref="FlowEngine"/>，本类负责项目特有的
/// 报告完整性校验、编号生成与 Proj_BaseInfo.Status 回写。
/// 与 WPF 保持同库同表操作，Web 与桌面端可交替推进同一条流程。
/// </summary>
public sealed class FlowActionService : IFlowDialogOperations, IFlowEntityAdapter
{
    /// <summary>项目流程表单类型模块号（ResolveProjectModuleCode()+"001"）。</summary>
    public const string ProjectFlowModuleId = "003002001";

    /// <summary>项目状态值（移植 DataConfig.xml FlowStatus 段）。</summary>
    public static IReadOnlyDictionary<string, short> ProjectStatusValues { get; } =
        new Dictionary<string, short>
        {
            ["NotStart"] = 90, ["Process"] = 92, ["Verify"] = 93,
            ["Complete"] = 94, ["Finish"] = 95, ["Abort"] = 96,
        };

    /// <summary>合同「履行中」状态值（DataConfig.xml ContractStatus/Activity）。编号生成成功后同步。</summary>
    private const short ContractActivityStatus = 208;

    private readonly SageLightDbContext _db;
    private readonly FlowEngine _engine;
    private readonly PermissionService _permissions;

    public FlowActionService(SageLightDbContext db)
        : this(db, new FlowEngine(db), PermissionService.FromClaims(new ClaimsPrincipal()))
    {
    }

    public FlowActionService(SageLightDbContext db, FlowEngine engine, PermissionService permissions)
    {
        _db = db;
        _engine = engine;
        _permissions = permissions;
    }

    // ---- IFlowDialogOperations（页面只认这组签名） ----

    public Task<List<FlowCandidate>> GetStartCandidatesAsync(int projectId)
        => _engine.GetStartCandidatesAsync(this, projectId);

    public Task<FlowCurrentInfo?> GetCurrentInfoAsync(int projectId)
        => _engine.GetCurrentInfoAsync(this, projectId);

    public Task<FlowActionResult> StartAsync(int projectId, int userId, int flowId, string? opinion)
        => _engine.StartAsync(this, projectId, userId, flowId, opinion);

    public Task<FlowActionResult> GotoAsync(int projectId, int userId, int? nextNodeId, string? opinion)
        => _engine.GotoAsync(this, projectId, userId, nextNodeId, opinion);

    public Task<FlowActionResult> BackAsync(int projectId, int userId, string? opinion)
        => _engine.BackAsync(this, projectId, userId, opinion);

    public Task<bool> IsCurrentHandlerAsync(int projectId, int userId)
        => _engine.IsCurrentHandlerAsync(this, projectId, userId);

    // ---- IFlowEntityAdapter：项目适配 ----

    public string ModuleId => ProjectFlowModuleId;

    public async Task<FlowEntityState?> LoadEntityAsync(int entityId)
    {
        var project = await FindProjectAsync(entityId);
        return project is null
            ? null
            : new FlowEntityState(project.TransationGuid ?? "", project.ServiceTypeId, project.Name ?? "");
    }

    public async Task SaveTransactionGuidAsync(int entityId, string guid)
    {
        var project = await _db.ProjBaseInfos.FirstOrDefaultAsync(p => p.ProjectId == entityId);
        if (project is null) return;
        project.TransationGuid = guid;
        await _db.SaveChangesAsync();
    }

    public async Task<bool> CanStartAsync(int entityId, int userId)
    {
        var project = await FindProjectAsync(entityId);
        return project is not null
               && (project.CreateUserId == userId || _permissions.IsProjectChangeUser);
    }

    public async Task<bool> CanActAsync(int entityId, int userId)
        => await IsCurrentHandlerAsync(entityId, userId) || _permissions.IsProjectChangeUser;

    public async Task<string?> BeforeGotoAsync(int entityId, string guid)
    {
        var project = await FindProjectAsync(entityId);
        return project is null ? "项目不存在。" : await ValidateReportsBeforeGotoAsync(project);
    }

    public Task<string?> AfterEnterNodeAsync(int entityId, FlowNode? node, string guid)
        => GenerateNumbersIfNeededAsync(node, guid);

    public Task<string?> OnFlowEndedAsync(int entityId, string guid, int userId)
        => Task.FromResult<string?>(null);

    /// <summary>
    /// 同步业务记录状态（复刻老系统 spSetRecordStatus）。本项目流程只写 003002001 → Proj_BaseInfo.Status；
    /// 其他表单类型出现时跳过。
    /// </summary>
    public async Task SyncStatusAsync(int? flowId, int? nodeId, string transationGuid)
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

        var project = await _db.ProjBaseInfos.FirstOrDefaultAsync(p => p.TransationGuid == transationGuid);
        if (project != null) project.Status = node.Status.Value;
    }

    // ---- 编号生成（移植 ProjectNumberService：项目编号 spGenerateProjectNumber + 合同编号 spGenerateContractNumber） ----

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
        // 流程流转会在 FlowEngine 的外层事务中进入本方法；已有事务时直接复用，
        // 不能在同一连接上再 BeginTransaction（否则抛异常、整个流转回滚）。
        var existing = _db.Database.CurrentTransaction;
        IDbContextTransaction? owned = existing is null
            ? await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable)
            : null;
        try
        {
            var conn = _db.Database.GetDbConnection();
            using var cmd = conn.CreateCommand();
            cmd.Transaction = (_db.Database.CurrentTransaction ?? owned)!.GetDbTransaction();
            cmd.CommandType = CommandType.StoredProcedure;
            cmd.CommandText = procName;

            var id = cmd.CreateParameter();
            id.ParameterName = paramName;
            id.Value = value ?? DBNull.Value;
            cmd.Parameters.Add(id);

            // 两个编号存储过程都声明了 @RETURN int OUTPUT，缺省会报“未提供参数”异常。
            var ret = cmd.CreateParameter();
            ret.ParameterName = "@RETURN";
            ret.DbType = DbType.Int32;
            ret.Direction = ParameterDirection.Output;
            cmd.Parameters.Add(ret);

            await cmd.ExecuteNonQueryAsync();
            if (owned is not null) await owned.CommitAsync();
        }
        finally
        {
            if (owned is not null) await owned.DisposeAsync();
        }
    }

    private async Task<string?> QueryContractNumberAsync(int contractId)
    {
        var conn = _db.Database.GetDbConnection();
        var shouldOpen = conn.State != System.Data.ConnectionState.Open;
        if (shouldOpen) await conn.OpenAsync();
        try
        {
            using var cmd = conn.CreateCommand();
            cmd.Transaction = _db.Database.CurrentTransaction?.GetDbTransaction();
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

    private async Task<ProjBaseInfo?> FindProjectAsync(int projectId)
        => await _db.ProjBaseInfos.AsNoTracking().FirstOrDefaultAsync(p => p.ProjectId == projectId);
}
