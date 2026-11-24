using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using QQCPA.Server.Services.Auth;
using Xunit;

namespace QQCPA.Server.Tests.Services;

public class AuditLogServiceTests
{
    [Fact]
    public async Task Audit_log_writes_one_row_transactionally()
    {
        await using var db = TestDb.Create();
        await using var transaction = await db.Database.BeginTransactionAsync();

        var service = new AuditLogService(db, NullLogger<AuditLogService>.Instance);
        await service.WriteAsync(211, "客户信息", "新建", "E2E 审计测试");

        var row = await db.SysUserLogs.AsNoTracking()
            .FirstOrDefaultAsync(l => l.UserId == 211
                && l.ModuleName == "客户信息"
                && l.WorkContent == "E2E 审计测试");

        Assert.NotNull(row);
        Assert.Equal("新建", row!.WorkType);
        Assert.NotNull(row.CreateTime);

        await transaction.RollbackAsync();
    }

    [Fact]
    public async Task Audit_log_failure_does_not_throw()
    {
        var db = TestDb.Create();
        await db.DisposeAsync();

        var service = new AuditLogService(db, NullLogger<AuditLogService>.Instance);

        await service.WriteAsync(211, "客户信息", "删除", "should not throw");
    }
}
