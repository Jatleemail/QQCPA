using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Models;
using QQCPA.Services;
using Xunit;

namespace QQCPA.UITests;

/// <summary>
/// 财务编号与财务服务起止时间规则直测：
///   · FinanceNumberService —— 类型前缀 + 三位全局序号（YS/SK/YF/FK）
///   · 应收/已收在项目服务类型为「财务服务」(68) 时开始/结束时间必填
///   · 四张财务表的新增编号列与已收时间列必须存在于数据库
///
/// 自清理：唯一合同前缀命名，测试结束物理删除。
/// </summary>
[Collection("QQCPA Backend")]
public sealed class FinanceNumberAndPeriodTests : IDisposable
{
    /// <summary>Sys_FileDictionary 中「财务服务」的 ServiceTypeID。</summary>
    private const int FinancialServiceTypeId = 68;

    private readonly int _contractId;
    private int _realCollectionId;
    private int _realPayableId;

    public FinanceNumberAndPeriodTests()
    {
        TestConfigBootstrap.Ensure();

        using var db = new SageLightDbContext();
        var inst = db.SysInstitutions.OrderBy(i => i.InstitutionId).First();
        var contract = new ContractBaseInfo
        {
            Name = "UITEST_FIN_" + Guid.NewGuid().ToString("N")[..8],
            ContractNumber = "FIN-" + Guid.NewGuid().ToString("N")[..8],
            InstitutionId = inst.InstitutionId.ToString(),
            InstitutionName = inst.Name,
            Status = 0,
            CreateTime = DateTime.Now,
            CreateUserId = 0
        };
        db.ContractBaseInfos.Add(contract);
        db.SaveChanges();
        _contractId = contract.ContractId;
    }

    // ============================ 编号格式与递增 ============================

    [Fact(DisplayName = "TC-FIN-01 编号 = 类型前缀 + 三位序号")]
    public void BuildNumber_UsesPrefixAndThreeDigitSuffix()
    {
        Assert.Equal("YS001", FinanceNumberService.BuildNumber(FinanceRecordKind.Receiveable, 1));
        Assert.Equal("SK002", FinanceNumberService.BuildNumber(FinanceRecordKind.HasReceived, 2));
        Assert.Equal("YF999", FinanceNumberService.BuildNumber(FinanceRecordKind.Payable, 999));
        Assert.Equal("FK1000", FinanceNumberService.BuildNumber(FinanceRecordKind.HasPayable, 1000));
    }

    [Fact(DisplayName = "TC-FIN-02 同一类型取号连续递增")]
    public void NextNumber_IncrementsWithinSameKind()
    {
        using var db = new SageLightDbContext();
        var first = FinanceNumberService.NextNumber(db, FinanceRecordKind.Receiveable);
        var second = FinanceNumberService.NextNumber(db, FinanceRecordKind.Receiveable);

        Assert.StartsWith("YS", first);
        Assert.StartsWith("YS", second);
        Assert.Equal(Tail(first) + 1, Tail(second));
    }

    [Fact(DisplayName = "TC-FIN-03 新增应收自动编号，修改不重算")]
    public void SaveReceiveable_NewGetsNumber_EditKeepsIt()
    {
        var userId = 0;
        var id = ContractFinanceService.SaveReceiveable(new ContractReceiveable
        {
            ContractId = _contractId,
            Title = "编号测试应收",
            Amount = 100m
        }, userId);

        var saved = ContractFinanceService.ListReceiveables(_contractId).Single(r => r.ReceiveableId == id);
        Assert.False(string.IsNullOrWhiteSpace(saved.ReceiveableNumber));
        Assert.StartsWith("YS", saved.ReceiveableNumber);

        var originalNumber = saved.ReceiveableNumber;
        saved.Title = "编号测试应收-改";
        ContractFinanceService.SaveReceiveable(saved, userId);

        var updated = ContractFinanceService.ListReceiveables(_contractId).Single(r => r.ReceiveableId == id);
        Assert.Equal(originalNumber, updated.ReceiveableNumber);
    }

    [Fact(DisplayName = "TC-FIN-04 新增应付自动编号")]
    public void SavePayable_NewGetsNumber()
    {
        var id = ContractFinanceService.SavePayable(new ContractPayable
        {
            ContractId = _contractId,
            Title = "编号测试应付",
            Amount = 50m
        }, 0);

        var saved = ContractFinanceService.ListPayables(_contractId).Single(p => p.PayableId == id);
        Assert.False(string.IsNullOrWhiteSpace(saved.PayableNumber));
        Assert.StartsWith("YF", saved.PayableNumber);
    }

    [Fact(DisplayName = "TC-FIN-05 已收拆分明细新增自动编号")]
    public void ApplyPendingDetails_NewHasReceivedGetsNumber()
    {
        int realCollectionId;
        using (var db = new SageLightDbContext())
        {
            var real = new FinaRealCollection
            {
                Title = "编号测试实收",
                Amount = 100m,
                RealCollectionTime = DateTime.Now,
                CreateTime = DateTime.Now,
                CreateUserId = 0
            };
            db.FinaRealCollections.Add(real);
            db.SaveChanges();
            realCollectionId = real.RealCollectionId;
            _realCollectionId = realCollectionId;
        }

        using (var db = new SageLightDbContext())
        {
            var pending = new List<FinaHasReceived>
            {
                new()
                {
                    Title = "编号测试已收",
                    ContractId = _contractId,
                    Amount = 100m,
                    BeginTime = new DateTime(2026, 1, 1),
                    EndTime = new DateTime(2026, 12, 31),
                    Description = ""
                }
            };
            RealCollectionSplitService.ApplyPendingDetails(
                db, realCollectionId, pending, DateTime.Now, 0);
        }

        using (var db = new SageLightDbContext())
        {
            var row = db.FinaHasReceiveds.Single(h => h.RealCollectionId == realCollectionId);
            Assert.False(string.IsNullOrWhiteSpace(row.HasReceivedNumber));
            Assert.StartsWith("SK", row.HasReceivedNumber);
            Assert.Equal(new DateTime(2026, 1, 1), row.BeginTime);
            Assert.Equal(new DateTime(2026, 12, 31), row.EndTime);
        }
    }

    [Fact(DisplayName = "TC-FIN-06 已付拆分明细新增自动编号")]
    public void ApplyPendingDetails_NewHasPayableGetsNumber()
    {
        int realPayableId;
        using (var db = new SageLightDbContext())
        {
            var real = new FinaRealPayable
            {
                Title = "编号测试实付",
                Amount = 100m,
                PayableTime = DateTime.Now,
                CreateTime = DateTime.Now,
                CreateUserId = 0
            };
            db.FinaRealPayables.Add(real);
            db.SaveChanges();
            realPayableId = real.RealPayableId;
            _realPayableId = realPayableId;
        }

        using (var db = new SageLightDbContext())
        {
            var pending = new List<FinaHasPayable>
            {
                new()
                {
                    Title = "编号测试已付",
                    ContractId = _contractId,
                    Amount = 100m,
                    Description = ""
                }
            };
            RealPayableSplitService.ApplyPendingDetails(
                db, realPayableId, pending, DateTime.Now, 0);
        }

        using (var db = new SageLightDbContext())
        {
            var row = db.FinaHasPayables.Single(h => h.RealPayableId == realPayableId);
            Assert.False(string.IsNullOrWhiteSpace(row.HasPayableNumber));
            Assert.StartsWith("FK", row.HasPayableNumber);
        }
    }

    // ============================ 财务服务起止时间必填 ============================

    [Fact(DisplayName = "TC-FIN-07 财务服务项目应收取号时开始/结束时间必填")]
    public void ValidateReceiveable_FinancialProject_RequiresBothPeriods()
    {
        var missing = ContractFinanceService.ValidateReceiveable(
            "应收", 100m, 1, beginTime: null, endTime: null, requirePeriod: true);
        Assert.NotNull(missing);
        Assert.Contains("开始时间", missing);
        Assert.Contains("结束时间", missing);

        Assert.Null(ContractFinanceService.ValidateReceiveable(
            "应收", 100m, 1,
            beginTime: new DateTime(2026, 1, 1),
            endTime: new DateTime(2026, 12, 31),
            requirePeriod: true));

        // 非财务服务项目：不填时间也放行
        Assert.Null(ContractFinanceService.ValidateReceiveable(
            "应收", 100m, 1, beginTime: null, endTime: null, requirePeriod: false));
    }

    [Fact(DisplayName = "TC-FIN-08 已收明细按行项目服务类型校验起止时间")]
    public void ValidateFinancialPeriods_ChecksEachRowByProjectServiceType()
    {
        var entries = new List<RealCollectionSplitService.SplitEntry>
        {
            new(null, 11, 100m, 0, BeginTime: null, EndTime: null)   // 项目 11 = 财务服务
        };
        var serviceTypes = new Dictionary<int, int> { [11] = FinancialServiceTypeId };

        var error = RealCollectionSplitService.ValidateFinancialPeriods(entries, serviceTypes);
        Assert.NotNull(error);
        Assert.Contains("开始时间", error);
        Assert.Contains("结束时间", error);

        var withPeriod = new List<RealCollectionSplitService.SplitEntry>
        {
            new(null, 11, 100m, 0,
                BeginTime: new DateTime(2026, 1, 1),
                EndTime: new DateTime(2026, 12, 31))
        };
        Assert.Null(RealCollectionSplitService.ValidateFinancialPeriods(withPeriod, serviceTypes));

        var nonFinancial = new List<RealCollectionSplitService.SplitEntry>
        {
            new(null, 22, 100m, 0, BeginTime: null, EndTime: null)   // 项目 22 = 非财务服务
        };
        var otherTypes = new Dictionary<int, int> { [22] = 5 };
        Assert.Null(RealCollectionSplitService.ValidateFinancialPeriods(nonFinancial, otherTypes));
    }

    // ============================ 数据库结构 ============================

    [Fact(DisplayName = "TC-FIN-09 四张财务表存在编号列，已收存在起止时间列")]
    public void Schema_HasNumberAndPeriodColumns()
    {
        var expected = new Dictionary<string, string[]>
        {
            ["Contract_Receiveable"] = new[] { "ReceiveableNumber" },
            ["Contract_Payable"] = new[] { "PayableNumber" },
            ["Fina_HasReceived"] = new[] { "HasReceivedNumber", "BeginTime", "EndTime" },
            ["Fina_HasPayable"] = new[] { "HasPayableNumber" }
        };

        using var db = new SageLightDbContext();
        var conn = db.Database.GetDbConnection();
        if (conn.State != ConnectionState.Open) conn.Open();

        foreach (var (table, columns) in expected)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText =
                "SELECT COLUMN_NAME FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_NAME=@t";
            var p = cmd.CreateParameter();
            p.ParameterName = "@t";
            p.Value = table;
            cmd.Parameters.Add(p);
            using var reader = cmd.ExecuteReader();
            var actual = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            while (reader.Read()) actual.Add(reader.GetString(0));

            foreach (var column in columns)
                Assert.True(actual.Contains(column), $"{table}.{column} 不存在");
        }
    }

    // ============================ 辅助 ============================

    private static int Tail(string number)
        => int.TryParse(number[^3..], out var value) ? value : throw new InvalidOperationException(
            $"编号格式不正确：{number}");

    public void Dispose()
    {
        using var db = new SageLightDbContext();
        db.FinaHasReceiveds.RemoveRange(db.FinaHasReceiveds.Where(h => h.ContractId == _contractId));
        db.FinaHasPayables.RemoveRange(db.FinaHasPayables.Where(h => h.ContractId == _contractId));
        db.ContractReceiveables.RemoveRange(db.ContractReceiveables.Where(r => r.ContractId == _contractId));
        db.ContractPayables.RemoveRange(db.ContractPayables.Where(p => p.ContractId == _contractId));
        if (_realCollectionId > 0)
        {
            var real = db.FinaRealCollections.Find(_realCollectionId);
            if (real != null) db.FinaRealCollections.Remove(real);
        }
        if (_realPayableId > 0)
        {
            var real = db.FinaRealPayables.Find(_realPayableId);
            if (real != null) db.FinaRealPayables.Remove(real);
        }
        var c = db.ContractBaseInfos.Find(_contractId);
        if (c != null) db.ContractBaseInfos.Remove(c);
        db.SaveChanges();
    }
}
