using Microsoft.EntityFrameworkCore;
using QQCPA.Server.Data.Entities;
using Xunit;

namespace QQCPA.Server.Tests.Data;

public class FinanceEntityMappingTests
{
    [Fact]
    public async Task RealCollection_insert_returns_identity_with_trigger()
    {
        await using var db = TestDb.Create();
        await using var tx = await db.Database.BeginTransactionAsync();

        var item = new FinaRealCollection
        {
            Title = "ZZTEST-MAP",
            Amount = 1,
            RelationId = Guid.NewGuid().ToString(),
            CreateTime = DateTime.Now,
        };
        db.FinaRealCollections.Add(item);
        await db.SaveChangesAsync();

        Assert.True(item.RealCollectionId > 0);

        await tx.RollbackAsync();
    }

    [Fact]
    public async Task FinaInvoice_new_columns_round_trip()
    {
        await using var db = TestDb.Create();
        await using var tx = await db.Database.BeginTransactionAsync();

        var invoice = new FinaInvoice
        {
            Title = "ZZTEST-MAP-INV",
            CustomerId = 0,
            Status = 249,
            PayTaxesNumber = "TAX-1",
            Address = "ADDR-1",
            PhoneNumber = "010-0000",
            BankNumber = "BANK-1",
            AccountNumber = "ACC-1",
            OpenBank = "OPEN-1",
            InvoiceDate = new DateTime(2026, 12, 13),
        };
        db.FinaInvoices.Add(invoice);
        await db.SaveChangesAsync();

        var loaded = await db.FinaInvoices.AsNoTracking()
            .FirstAsync(i => i.InvoiceId == invoice.InvoiceId);

        Assert.Equal("TAX-1", loaded.PayTaxesNumber);
        Assert.Equal("ADDR-1", loaded.Address);
        Assert.Equal("010-0000", loaded.PhoneNumber);
        Assert.Equal("BANK-1", loaded.BankNumber);
        Assert.Equal("ACC-1", loaded.AccountNumber);
        Assert.Equal("OPEN-1", loaded.OpenBank);
        Assert.Equal(new DateTime(2026, 12, 13), loaded.InvoiceDate);

        await tx.RollbackAsync();
    }
}
