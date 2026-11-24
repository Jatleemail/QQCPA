using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using QQCPA.Server.Data;
using QQCPA.Server.Services.Auth;

namespace QQCPA.Server.Features.UC008_ProjectDelete;

public enum DeleteProjectStatus
{
    Ok,
    Forbidden,
    NotFound,
    NotDeletable,
    Referenced,
}

/// <summary>
/// UC-008 项目删除：仅未启动（90，遗留 0 视同）可删；关联数据校验走既有存储过程
/// spDeleteProjectByProjectID（返回 0 表示存在关联数据）；成功后清理孤立自动合同。
/// </summary>
public sealed class ProjectDeleteService
{
    private readonly SageLightDbContext _db;
    private readonly AuditLogService _audit;

    public ProjectDeleteService(SageLightDbContext db, AuditLogService audit)
    {
        _db = db;
        _audit = audit;
    }

    public async Task<DeleteProjectStatus> DeleteAsync(
        int projectId, PermissionService permissions, int userId)
    {
        if (!permissions.CanDelete("003002"))
            return DeleteProjectStatus.Forbidden;

        var project = await _db.ProjBaseInfos.AsNoTracking()
            .FirstOrDefaultAsync(p => p.ProjectId == projectId);

        if (project is null) return DeleteProjectStatus.NotFound;

        if (project.Status is not (0 or 90))
            return DeleteProjectStatus.NotDeletable;

        var name = project.Name;
        var contractId = project.ContractId;
        var success = await ExecuteDeleteProcAsync(projectId);
        if (!success) return DeleteProjectStatus.Referenced;

        _db.ChangeTracker.Clear();
        await TryDeleteOrphanContractAsync(contractId);

        await _audit.WriteAsync(userId, "项目信息", "删除", $"项目 {name}");
        return DeleteProjectStatus.Ok;
    }

    private async Task<bool> ExecuteDeleteProcAsync(int projectId)
    {
        await using var connection = new SqlConnection(_db.Database.GetConnectionString());
        await connection.OpenAsync();

        await using var command = connection.CreateCommand();
        command.CommandType = CommandType.StoredProcedure;
        command.CommandText = "spDeleteProjectByProjectID";

        var id = command.CreateParameter();
        id.ParameterName = "@ProjectID";
        id.Value = 0;
        command.Parameters.Add(id);

        var ids = command.CreateParameter();
        ids.ParameterName = "@ProjectIDStr";
        ids.Value = projectId.ToString();
        command.Parameters.Add(ids);

        var result = command.CreateParameter();
        result.ParameterName = "@Return";
        result.DbType = DbType.Boolean;
        result.Direction = ParameterDirection.Output;
        command.Parameters.Add(result);

        await command.ExecuteNonQueryAsync();
        return result.Value is bool ok && ok;
    }

    private async Task TryDeleteOrphanContractAsync(int contractId)
    {
        if (contractId <= 0) return;

        var contract = await _db.ContractBaseInfos
            .FirstOrDefaultAsync(c => c.ContractId == contractId);
        if (contract is null || !contract.IsAutoCreated) return;

        var referencedByProject = await _db.ProjBaseInfos.AsNoTracking()
            .AnyAsync(p => p.ContractId == contractId);
        if (referencedByProject) return;

        var hasFinance = await _db.Database.SqlQuery<int>($"""
            SELECT CASE WHEN
                EXISTS (SELECT 1 FROM Contract_Receiveable WHERE ContractID = {contractId})
                OR EXISTS (SELECT 1 FROM Contract_Payable WHERE ContractID = {contractId})
                OR EXISTS (SELECT 1 FROM Fina_HasReceived WHERE ContractID = {contractId})
                OR EXISTS (SELECT 1 FROM Fina_HasPayable WHERE ContractID = {contractId})
                OR EXISTS (SELECT 1 FROM Fina_Invoice WHERE ContractID = {contractId})
            THEN 1 ELSE 0 END AS Value
            """).SingleAsync();

        if (hasFinance == 1) return;

        _db.ContractBaseInfos.Remove(contract);
        await _db.SaveChangesAsync();
    }
}
