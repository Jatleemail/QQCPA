using System;
using System.Data;
using System.Data.Common;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using QQCPA.Config;
using QQCPA.Data;
using QQCPA.Models;

namespace QQCPA.Services;

/// <summary>编号生成结果。</summary>
public sealed class NumberGenerationResult
{
    public bool Success { get; private init; }
    public string? ProjectNumber { get; private init; }
    public string? ContractNumber { get; private init; }
    public string? ErrorMessage { get; private init; }

    public static NumberGenerationResult Ok(string? projectNumber, string? contractNumber) => new()
    {
        Success = true,
        ProjectNumber = projectNumber,
        ContractNumber = contractNumber
    };

    public static NumberGenerationResult Fail(string message, string? projectNumber = null) => new()
    {
        Success = false,
        ErrorMessage = message,
        ProjectNumber = projectNumber
    };
}

public static class ProjectNumberService
{
    public static NumberGenerationResult GenerateForProjectByTransationGuid(string transationGuid)
    {
        if (string.IsNullOrWhiteSpace(transationGuid))
            return NumberGenerationResult.Fail("项目流程标识为空，无法生成编号");

        using var db = new SageLightDbContext();
        var project = db.ProjBaseInfos.FirstOrDefault(p => p.TransationGuid == transationGuid);
        if (project == null)
            return NumberGenerationResult.Fail("未找到流程对应的项目");

        return GenerateForProject(project.ProjectId);
    }

    public static NumberGenerationResult GenerateForProject(int projectId)
    {
        using var db = new SageLightDbContext();
        var project = db.ProjBaseInfos.Find(projectId);
        if (project == null)
            return NumberGenerationResult.Fail("项目不存在");

        var projectNumber = project.ProjectNumber;

        if (string.IsNullOrWhiteSpace(project.SequenceNumber))
        {
            // spGenerateProjectNumber 用 IS NOT NULL 判断是否已生成，空串会被误判。
            if (project.SequenceNumber != null)
            {
                project.SequenceNumber = null;
                db.SaveChanges();
            }

            ExecuteNumberProc(db, "dbo.spGenerateProjectNumber",
                "@TransationGUID", project.TransationGuid);
            db.Entry(project).Reload();

            if (string.IsNullOrWhiteSpace(project.SequenceNumber))
                return NumberGenerationResult.Fail(
                    "未配置项目编号规则（Proj_NumberRule），项目编号未生成", projectNumber);

            projectNumber = project.ProjectNumber;
        }

        string? contractNumber = null;
        if (project.ContractId > 0)
        {
            var contractResult = GenerateContractNumber(project.ContractId);
            if (!contractResult.Success)
                return NumberGenerationResult.Fail(
                    contractResult.ErrorMessage ?? "合同编号生成失败", projectNumber);
            contractNumber = contractResult.ContractNumber;
        }

        return NumberGenerationResult.Ok(projectNumber, contractNumber);
    }

    public static NumberGenerationResult GenerateContractNumber(int contractId)
    {
        using var db = new SageLightDbContext();
        var contract = db.ContractBaseInfos.Find(contractId);
        if (contract == null)
            return NumberGenerationResult.Fail("合同不存在");

        if (!contract.IsAutoCreated)
            return NumberGenerationResult.Ok(null, contract.ContractNumber);

        if (!string.IsNullOrWhiteSpace(contract.ContractNumber))
            return NumberGenerationResult.Ok(null, contract.ContractNumber);

        // spGenerateContractNumber 会把 Name 无条件覆盖成 F_GetContracttNumber 的结果，
        // 失败时该值为 NULL——先记下应有名称，失败分支负责还原。
        var project = db.ProjBaseInfos.FirstOrDefault(p => p.ContractId == contractId);
        var fallbackName = project?.Name ?? contract.Name;

        if (!string.IsNullOrWhiteSpace(contract.SequenceNumber))
        {
            // 补偿路径：SP 已提交（写入序号并把 Name 改成编号），但后续保存失败。
            // 重新计算编号并补齐与主路径一致的收尾（名称/状态）。
            contract.ContractNumber = QueryContractNumber(db, contractId);
            if (string.IsNullOrWhiteSpace(contract.ContractNumber))
            {
                contract.Name = fallbackName;
                db.SaveChanges();
                return NumberGenerationResult.Fail(
                    "合同编号计算为空（F_GetContracttNumber 返回 NULL）");
            }

            if (project != null)
                contract.Name = project.Name;
            contract.Status = ResolveStatus("Activity", 208);
            db.SaveChanges();
            return NumberGenerationResult.Ok(null, contract.ContractNumber);
        }

        ExecuteNumberProc(db, "dbo.spGenerateContractNumber",
            "@ContractID", contractId);
        db.Entry(contract).Reload();

        if (string.IsNullOrWhiteSpace(contract.SequenceNumber))
        {
            contract.Name = fallbackName;
            db.SaveChanges();
            return NumberGenerationResult.Fail(
                "未配置合同编号规则（Contract_NumberRule），合同编号未生成");
        }

        contract.ContractNumber = QueryContractNumber(db, contractId);
        if (string.IsNullOrWhiteSpace(contract.ContractNumber))
        {
            // 序号已被 SP 消耗，但编号算不出来（如首个客户缺失/规则不匹配），
            // 必须报失败并还原名称，不能让调用方误以为成功。
            contract.Name = fallbackName;
            db.SaveChanges();
            return NumberGenerationResult.Fail(
                "合同编号计算为空（F_GetContracttNumber 返回 NULL）");
        }

        if (project != null)
            contract.Name = project.Name;
        contract.Status = ResolveStatus("Activity", 208);
        db.SaveChanges();

        return NumberGenerationResult.Ok(null, contract.ContractNumber);
    }

    private static void ExecuteNumberProc(
        SageLightDbContext db, string procName, string idParamName, object? idValue)
    {
        using var tx = db.Database.BeginTransaction(IsolationLevel.Serializable);
        var conn = db.Database.GetDbConnection();
        using var cmd = conn.CreateCommand();
        cmd.Transaction = db.Database.CurrentTransaction!.GetDbTransaction();
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.CommandText = procName;

        var id = cmd.CreateParameter();
        id.ParameterName = idParamName;
        id.Value = idValue ?? DBNull.Value;
        cmd.Parameters.Add(id);

        var ret = cmd.CreateParameter();
        ret.ParameterName = "@RETURN";
        ret.DbType = DbType.Int32;
        ret.Direction = ParameterDirection.Output;
        cmd.Parameters.Add(ret);

        cmd.ExecuteNonQuery();
        tx.Commit();
    }

    private static string? QueryContractNumber(SageLightDbContext db, int contractId)
    {
        var conn = db.Database.GetDbConnection();
        var shouldClose = conn.State != ConnectionState.Open;
        if (shouldClose) conn.Open();
        try
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT dbo.F_GetContracttNumber(@ContractID)";
            var p = cmd.CreateParameter();
            p.ParameterName = "@ContractID";
            p.Value = contractId;
            cmd.Parameters.Add(p);
            return cmd.ExecuteScalar() as string;
        }
        finally
        {
            if (shouldClose) conn.Close();
        }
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
