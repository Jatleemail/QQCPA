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

    public static string? ValidateReceiveable(string? title, decimal? amount, int? projectId)
    {
        if (string.IsNullOrWhiteSpace(title)) return "请填写应收内容";
        if (amount == null) return "请填写金额";
        if (amount < 0) return "金额不能小于 0";
        if (projectId == null) return "请选择项目";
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
