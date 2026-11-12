using System;
using System.Collections.Generic;
using System.Linq;
using QQCPA.Data;
using QQCPA.Models;

namespace QQCPA.Services;

/// <summary>
/// 合同应收/应付的读取、校验、保存与删除。
/// 写操作使用独立 DbContext，避免与合同基本信息的编辑上下文互相污染。
/// </summary>
public static class ContractFinanceService
{
    /// <summary>Sys_FileDictionary 中「财务服务」的服务类型编号（Level 2）。</summary>
    public const int FinancialServiceTypeId = 68;

    /// <summary>项目服务类型是否为「财务服务」（决定应收/已收是否强制填写起止时间）。</summary>
    public static bool IsFinancialServiceType(int? serviceTypeId)
        => serviceTypeId == FinancialServiceTypeId;

    #region 应收

    public static List<ContractReceiveable> ListReceiveables(int contractId)
    {
        using var db = new SageLightDbContext();
        return db.ContractReceiveables
            .Where(r => r.ContractId == contractId)
            .OrderByDescending(r => r.CreateTime)
            .ThenByDescending(r => r.ReceiveableId)
            .ToList();
    }

    public static string? ValidateReceiveable(string? title, decimal? amount, int? projectId,
        DateTime? beginTime = null, DateTime? endTime = null, bool requirePeriod = false)
    {
        if (string.IsNullOrWhiteSpace(title)) return "请填写应收内容";
        if (amount == null) return "请填写金额";
        if (amount < 0) return "金额不能小于 0";
        if (projectId == null) return "请选择项目";
        if (requirePeriod && (beginTime == null || endTime == null))
            return "财务服务项目的应收信息必须填写开始时间和结束时间";
        return null;
    }

    /// <summary>
    /// 开票金额校验：已选项目时，金额不得超过该项目应收记录的金额合计。
    /// 未选项目不校验；项目无应收记录或合计为 0 时禁止开票。
    /// </summary>
    public static string? ValidateInvoiceAmount(SageLightDbContext db, int? projectId, decimal? amount)
    {
        if (projectId == null) return null;

        var rows = db.ContractReceiveables.Where(r => r.ProjectId == projectId);
        if (!rows.Any()) return "该项目无应收金额，不能开票";

        var sum = rows.Sum(r => (decimal?)r.Amount) ?? 0m;
        var value = amount ?? 0m;
        if (value > sum)
            return $"开票金额 {value:F2} 不能超过项目应收金额 {sum:F2}";
        return null;
    }

    /// <summary>新增（ReceiveableId == 0）或修改应收，返回主键。</summary>
    public static int SaveReceiveable(ContractReceiveable item, int userId)
    {
        using var db = new SageLightDbContext();

        if (item.ReceiveableId <= 0)
        {
            item.CreateTime = DateTime.Now;
            item.CreateUserId = userId;
            if (string.IsNullOrWhiteSpace(item.ReceiveableNumber))
                item.ReceiveableNumber = FinanceNumberService.NextNumber(
                    db, FinanceRecordKind.Receiveable);
            db.ContractReceiveables.Add(item);
            db.SaveChanges();
            return item.ReceiveableId;
        }

        var entity = db.ContractReceiveables.Find(item.ReceiveableId)
            ?? throw new InvalidOperationException("应收信息不存在");
        entity.ContractId = item.ContractId;
        entity.ProjectId = item.ProjectId;
        entity.Title = item.Title;
        entity.Amount = item.Amount;
        entity.BeginTime = item.BeginTime;
        entity.EndTime = item.EndTime;
        entity.ReceiveableType = item.ReceiveableType;
        entity.Description = item.Description;
        entity.ChangeUserId = userId;
        db.SaveChanges();
        return entity.ReceiveableId;
    }

    /// <summary>删除应收；合同下存在任意已收记录时拒绝（复刻老系统 CanDeleteProcedure）。</summary>
    public static string? DeleteReceiveable(int receiveableId)
    {
        using var db = new SageLightDbContext();
        var entity = db.ContractReceiveables.Find(receiveableId);
        if (entity == null) return "应收信息不存在";
        if (db.FinaHasReceiveds.Any(h => h.ContractId == entity.ContractId))
            return "该应收信息已被使用，不能删除";

        db.ContractReceiveables.Remove(entity);
        db.SaveChanges();
        return null;
    }

    #endregion

    #region 应付

    public static List<ContractPayable> ListPayables(int contractId)
    {
        using var db = new SageLightDbContext();
        return db.ContractPayables
            .Where(p => p.ContractId == contractId)
            .OrderByDescending(p => p.CreateTime)
            .ThenByDescending(p => p.PayableId)
            .ToList();
    }

    public static string? ValidatePayable(string? title, decimal? amount)
    {
        if (string.IsNullOrWhiteSpace(title)) return "请填写应付内容";
        if (amount == null) return "请填写金额";
        if (amount < 0) return "金额不能小于 0";
        return null;
    }

    /// <summary>新增（PayableId == 0）或修改应付，返回主键。</summary>
    public static int SavePayable(ContractPayable item, int userId)
    {
        using var db = new SageLightDbContext();

        if (item.PayableId <= 0)
        {
            item.CreateTime = DateTime.Now;
            item.CreateUserId = userId;
            if (string.IsNullOrWhiteSpace(item.PayableNumber))
                item.PayableNumber = FinanceNumberService.NextNumber(
                    db, FinanceRecordKind.Payable);
            db.ContractPayables.Add(item);
            db.SaveChanges();
            return item.PayableId;
        }

        var entity = db.ContractPayables.Find(item.PayableId)
            ?? throw new InvalidOperationException("应付信息不存在");
        entity.ContractId = item.ContractId;
        entity.ProjectId = item.ProjectId;
        entity.Title = item.Title;
        entity.Amount = item.Amount;
        entity.AccountPayableType = item.AccountPayableType;
        entity.AccountPayableWay = item.AccountPayableWay;
        entity.Description = item.Description;
        db.SaveChanges();
        return entity.PayableId;
    }

    /// <summary>删除应付；合同下存在任意已付记录时拒绝（复刻老系统 CanDeleteProcedure）。</summary>
    public static string? DeletePayable(int payableId)
    {
        using var db = new SageLightDbContext();
        var entity = db.ContractPayables.Find(payableId);
        if (entity == null) return "应付信息不存在";
        if (entity.ContractId is int contractId
            && db.FinaHasPayables.Any(h => h.ContractId == contractId))
            return "该应付信息已被使用，不能删除";

        db.ContractPayables.Remove(entity);
        db.SaveChanges();
        return null;
    }

    #endregion
}
