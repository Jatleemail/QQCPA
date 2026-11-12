using System;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Models;
using QQCPA.Services;
using Xunit;

namespace QQCPA.UITests;

/// <summary>
/// 发票冲销后端直测：EF 模型映射、入口校验、可冲销发票查询与冲销完成动作。
/// 每个用例自建合同 + 一张已完成发票，结束物理删除，不残留数据。
/// </summary>
[Collection("QQCPA App")]
public sealed class InvoiceReversalServiceTests : IDisposable
{
    private readonly int _contractId;
    private readonly int _invoiceId;
    private readonly int _userId;

    public InvoiceReversalServiceTests()
    {
        TestConfigBootstrap.Ensure();
        _userId = BackendSession.LoginAsTestUser().UserId;

        using var db = new SageLightDbContext();
        var inst = db.SysInstitutions.OrderBy(i => i.InstitutionId).First();
        var contract = new ContractBaseInfo
        {
            Name = "UITEST_REV_" + Guid.NewGuid().ToString("N")[..8],
            ContractNumber = "REV-" + Guid.NewGuid().ToString("N")[..8],
            InstitutionId = inst.InstitutionId.ToString(),
            InstitutionName = inst.Name,
            Status = 0,
            CreateTime = DateTime.Now,
            CreateUserId = _userId
        };
        db.ContractBaseInfos.Add(contract);
        db.SaveChanges();
        _contractId = contract.ContractId;

        // 已开具完成的原发票，字段取值用于验证负数红字发票逐项复制。
        var invoice = new FinaInvoice
        {
            Title = "UITEST_REV_" + Guid.NewGuid().ToString("N")[..8],
            Amount = 321.00m,
            Type = 3,
            CustomerId = 131,
            InstitutionId = 1,
            ContractId = _contractId,
            Status = InvoiceStatusService.Completed,
            Description = "UITEST_REV 原发票",
            InvoiceDate = new DateTime(2026, 11, 1, 9, 30, 0),
            CompanyName = "UITEST_REV 公司",
            PayTaxesNumber = "UITEST_REV_TAXNO",
            Address = "UITEST_REV 地址",
            PhoneNumber = "13800001111",
            BankNumber = "UITEST_REV_BANK",
            AccountNumber = "UITEST_REV_ACCOUNT",
            OpenBank = "UITEST_REV_开户行",
            CreateTime = DateTime.Now,
            CreateUserId = _userId
        };
        db.FinaInvoices.Add(invoice);
        db.SaveChanges();
        _invoiceId = invoice.InvoiceId;
    }

    [Fact(DisplayName = "TC-REV-00 字典与映射冒烟")]
    public void Model_And_Dictionary_Smoke()
    {
        using var db = new SageLightDbContext();
        var dict = InvoiceStatusService.Load(db).Single(d => d.DictionaryId == InvoiceStatusService.Reversed);
        Assert.Equal("已冲销", dict.Name);
        Assert.Empty(db.FinaInvoiceReversals.AsNoTracking().Where(r => r.Title == "UITEST_NO_SUCH"));
    }

    [Fact(DisplayName = "TC-REV-01 冲销入口校验")]
    public void ValidateReversal_Guards()
    {
        using var db = new SageLightDbContext();

        // 已开具完成且无冲销在途 → 可冲销
        Assert.Null(InvoiceReversalService.ValidateReversal(db, _invoiceId, null));

        // 非 251 发票 → 不可冲销
        var invoice = db.FinaInvoices.Find(_invoiceId)!;
        invoice.Status = InvoiceStatusService.Apply;
        db.SaveChanges();
        Assert.NotNull(InvoiceReversalService.ValidateReversal(db, _invoiceId, null));

        invoice.Status = InvoiceStatusService.Completed;
        db.SaveChanges();

        // 已有在途冲销（249）→ 不可冲销；排除该冲销自身后 → 可冲销
        var guid = Guid.NewGuid().ToString().ToUpperInvariant();
        var reversalId = CreateReversal(_invoiceId, 321m, guid, InvoiceStatusService.Apply);
        Assert.NotNull(InvoiceReversalService.ValidateReversal(db, _invoiceId, null));
        Assert.Null(InvoiceReversalService.ValidateReversal(db, _invoiceId, reversalId));

        // 在途冲销终止（252）后 → 可冲销
        var reversal = db.FinaInvoiceReversals.Find(reversalId)!;
        reversal.Status = InvoiceStatusService.Terminated;
        db.SaveChanges();
        Assert.Null(InvoiceReversalService.ValidateReversal(db, _invoiceId, null));
    }

    [Fact(DisplayName = "TC-REV-02 可冲销发票只含完成且为正数、无在途冲销的发票")]
    public void ListReversibleInvoices_Filters()
    {
        var applyId = CreateInvoice(InvoiceStatusService.Apply, 200m, "UITEST_REV_申请中");
        var negativeId = CreateInvoice(InvoiceStatusService.Completed, -100m, "UITEST_REV_负数");
        var inFlightId = CreateInvoice(InvoiceStatusService.Completed, 300m, "UITEST_REV_已在途");
        CreateReversal(inFlightId, 300m, Guid.NewGuid().ToString().ToUpperInvariant(),
            InvoiceStatusService.Apply);

        using var db = new SageLightDbContext();
        var list = InvoiceReversalService.ListReversibleInvoices(db, _contractId);

        Assert.Equal(new[] { _invoiceId }, list.Select(i => i.InvoiceId).ToArray());
        Assert.DoesNotContain(applyId, list.Select(i => i.InvoiceId));
        Assert.DoesNotContain(negativeId, list.Select(i => i.InvoiceId));
        Assert.DoesNotContain(inFlightId, list.Select(i => i.InvoiceId));
    }

    [Fact(DisplayName = "TC-REV-03 冲销完成：原票已冲销并生成负数红字发票")]
    public void CompleteReversal_MarksOriginal_And_CreatesRedInvoice()
    {
        // 冲销金额可小于原开票金额：负数发票金额取冲销单金额，而不是原票金额。
        var guid = Guid.NewGuid().ToString().ToUpperInvariant();
        var reversalId = CreateReversal(_invoiceId, 100m, guid, InvoiceStatusService.Completed);

        using (var db = new SageLightDbContext())
            Assert.True(InvoiceReversalService.CompleteReversal(db, guid));

        using (var db = new SageLightDbContext())
        {
            var original = db.FinaInvoices.AsNoTracking().Single(i => i.InvoiceId == _invoiceId);
            Assert.Equal(InvoiceStatusService.Reversed, original.Status);
            Assert.Equal(321.00m, original.Amount);

            var red = db.FinaInvoices.AsNoTracking()
                .Single(i => i.Description == $"REVERSAL:{reversalId}");
            Assert.Equal(-100m, red.Amount);
            Assert.Equal(InvoiceStatusService.Completed, red.Status);
            Assert.Null(red.TransationGuid);
            Assert.Null(red.InvoiceCode);
            Assert.Null(red.InvoiceNumber);
            Assert.Equal("【冲销】" + original.Title, red.Title);
            Assert.Equal(original.CustomerId, red.CustomerId);
            Assert.Equal(original.ContractId, red.ContractId);
            Assert.Equal(original.Type, red.Type);
            Assert.Equal(original.InstitutionId, red.InstitutionId);
            Assert.Equal(original.CompanyName, red.CompanyName);
            Assert.Equal(original.PayTaxesNumber, red.PayTaxesNumber);
            Assert.Equal(original.Address, red.Address);
            Assert.Equal(original.PhoneNumber, red.PhoneNumber);
            Assert.Equal(original.BankNumber, red.BankNumber);
            Assert.Equal(original.AccountNumber, red.AccountNumber);
            Assert.Equal(original.OpenBank, red.OpenBank);
            Assert.Equal(original.InvoiceDate, red.InvoiceDate);
        }

        // 原票标题已达 50 字符：红字发票标题为前缀 + 原名后截断到 50。
        var longTitle = "UITEST_REV_" + new string('X', 39); // 50 字符
        var longInvoiceId = CreateInvoice(InvoiceStatusService.Completed, 88m, longTitle);
        var longGuid = Guid.NewGuid().ToString().ToUpperInvariant();
        var longReversalId = CreateReversal(longInvoiceId, 50m, longGuid, InvoiceStatusService.Completed);

        using (var db = new SageLightDbContext())
            Assert.True(InvoiceReversalService.CompleteReversal(db, longGuid));

        using (var db = new SageLightDbContext())
        {
            var red = db.FinaInvoices.AsNoTracking()
                .Single(i => i.Description == $"REVERSAL:{longReversalId}");
            Assert.Equal(50, red.Title.Length);
            Assert.Equal(("【冲销】" + longTitle).Substring(0, 50), red.Title);
            Assert.Equal(-50m, red.Amount);
        }
    }

    [Fact(DisplayName = "TC-REV-04 重复完成冲销不生成第二张负数发票")]
    public void CompleteReversal_Is_Idempotent()
    {
        var guid = Guid.NewGuid().ToString().ToUpperInvariant();
        var reversalId = CreateReversal(_invoiceId, 321m, guid, InvoiceStatusService.Completed);

        using (var db = new SageLightDbContext())
            Assert.True(InvoiceReversalService.CompleteReversal(db, guid));

        using (var db = new SageLightDbContext())
        {
            Assert.False(InvoiceReversalService.CompleteReversal(db, guid));
            Assert.Single(db.FinaInvoices.Where(i => i.Description == $"REVERSAL:{reversalId}"));
        }
    }

    [Fact(DisplayName = "TC-REV-05 原发票已删除时完成冲销返回 false 不抛异常")]
    public void CompleteReversal_Returns_False_When_Original_Missing()
    {
        var guid = Guid.NewGuid().ToString().ToUpperInvariant();
        var reversalId = CreateReversal(_invoiceId, 321m, guid, InvoiceStatusService.Completed);

        using (var db = new SageLightDbContext())
        {
            var invoice = db.FinaInvoices.Find(_invoiceId)!;
            db.FinaInvoices.Remove(invoice);
            db.SaveChanges();
        }

        using (var db = new SageLightDbContext())
        {
            Assert.False(InvoiceReversalService.CompleteReversal(db, guid));
            Assert.Empty(db.FinaInvoices.Where(i => i.Description == $"REVERSAL:{reversalId}"));
        }
    }

    private int CreateInvoice(short status, decimal? amount, string title)
    {
        using var db = new SageLightDbContext();
        var invoice = new FinaInvoice
        {
            Title = title,
            Amount = amount,
            CustomerId = 131,
            InstitutionId = 1,
            ContractId = _contractId,
            Status = status,
            CreateTime = DateTime.Now,
            CreateUserId = _userId
        };
        db.FinaInvoices.Add(invoice);
        db.SaveChanges();
        return invoice.InvoiceId;
    }

    private int CreateReversal(int originalInvoiceId, decimal amount, string transationGuid, short status)
    {
        using var db = new SageLightDbContext();
        var reversal = new FinaInvoiceReversal
        {
            Title = "UITEST_REV 冲销",
            OriginalInvoiceId = originalInvoiceId,
            ContractId = _contractId,
            Amount = amount,
            Reason = "UITEST_REV 重复开票",
            TransationGuid = transationGuid,
            Status = status,
            CreateTime = DateTime.Now,
            CreateUserId = _userId
        };
        db.FinaInvoiceReversals.Add(reversal);
        db.SaveChanges();
        return reversal.ReversalId;
    }

    public void Dispose()
    {
        using var db = new SageLightDbContext();
        var invoiceIds = db.FinaInvoices.Where(i => i.ContractId == _contractId)
            .Select(i => i.InvoiceId).ToList();
        db.FinaInvoiceReversals.RemoveRange(db.FinaInvoiceReversals
            .Where(r => r.ContractId == _contractId || invoiceIds.Contains(r.OriginalInvoiceId)));
        db.FinaInvoices.RemoveRange(db.FinaInvoices.Where(i => i.ContractId == _contractId));
        var contract = db.ContractBaseInfos.Find(_contractId);
        if (contract != null) db.ContractBaseInfos.Remove(contract);
        db.SaveChanges();
    }
}
