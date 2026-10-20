using System;
using System.Linq;
using QQCPA.Config;
using QQCPA.Data;
using QQCPA.Models;

namespace QQCPA.Services;

/// <summary>
/// 项目与自动合同的联动：创建、单向同步、孤立合同删除。
/// 历史合同（IsAutoCreated = false）永远不会被同步或自动删除。
/// </summary>
public static class ProjectContractService
{
    public static ContractBaseInfo? EnsureContractForProject(
        ProjBaseInfo project, SageLightDbContext db, int userId)
    {
        if (project == null) throw new ArgumentNullException(nameof(project));

        if (project.ContractId > 0)
        {
            var existing = db.ContractBaseInfos.Find(project.ContractId);
            if (existing != null)
            {
                if (existing.IsAutoCreated)
                    SyncContractFromProject(existing, project);
                return existing;
            }
            // 悬空引用：按未挂合同处理，继续创建。
        }

        var contract = new ContractBaseInfo
        {
            Name = project.Name,
            Annual = project.Annual,
            InstitutionId = project.InstitutionId.ToString(),
            Customers = project.CustomerIds,
            ServiceOrganization = project.ServiceTargetIds,
            ChannelId = project.ChannelId,
            SalesUserId = project.SalesUserId?.ToString(),
            BeginDate = project.BeginTime,
            EndDate = project.FinishTime ?? project.CompleteTime,
            Description = project.Description,
            Status = ResolveStatus("Latent", 206),
            IsAutoCreated = true,
            CreateTime = DateTime.Now,
            CreateUserId = userId > 0 ? userId : null
        };
        db.ContractBaseInfos.Add(contract);
        db.SaveChanges();
        project.ContractId = contract.ContractId;
        return contract;
    }

    public static void SyncContractFromProject(ContractBaseInfo contract, ProjBaseInfo project)
    {
        if (contract == null || project == null || !contract.IsAutoCreated) return;

        contract.Name = project.Name;
        contract.Annual = project.Annual;
        contract.InstitutionId = project.InstitutionId.ToString();
        contract.Customers = project.CustomerIds;
        contract.ServiceOrganization = project.ServiceTargetIds;
        contract.ChannelId = project.ChannelId;
        contract.SalesUserId = project.SalesUserId?.ToString();
        contract.BeginDate = project.BeginTime;
        contract.EndDate = project.FinishTime ?? project.CompleteTime;
        contract.Description = project.Description;
    }

    public static bool TryDeleteOrphanAutoContract(
        int contractId, int excludeProjectId, SageLightDbContext db)
    {
        if (contractId <= 0) return false;

        var contract = db.ContractBaseInfos.Find(contractId);
        if (contract == null || !contract.IsAutoCreated) return false;

        if (db.ProjBaseInfos.Any(p =>
                p.ContractId == contractId && p.ProjectId != excludeProjectId))
            return false;

        if (db.ContractReceiveables.Any(r => r.ContractId == contractId)) return false;
        if (db.ContractPayables.Any(p => p.ContractId == contractId)) return false;
        if (db.FinaHasReceiveds.Any(h => h.ContractId == contractId)) return false;
        if (db.FinaHasPayables.Any(h => h.ContractId == contractId)) return false;
        if (db.FinaInvoices.Any(i => i.ContractId == contractId)) return false;

        db.ContractBaseInfos.Remove(contract);
        db.SaveChanges();
        return true;
    }

    private static short ResolveStatus(string key, short fallback)
    {
        try
        {
            return DataConfigModel.Instance.ContractStatus.TryGetValue(key, out var value)
                ? value
                : fallback;
        }
        catch
        {
            return fallback;
        }
    }
}
