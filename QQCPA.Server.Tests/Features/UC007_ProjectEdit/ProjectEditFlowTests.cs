using Microsoft.Extensions.Logging.Abstractions;
using QQCPA.Server.Features.UC007_ProjectEdit;
using QQCPA.Server.Services.Auth;
using Xunit;

namespace QQCPA.Server.Tests.Features.UC007_ProjectEdit;

public class ProjectEditFlowTests
{
    [Fact]
    public async Task Load_returns_transation_guid_for_started_project()
    {
        await using var db = TestDb.Create();
        var service = new ProjectEditService(db, new AuditLogService(db, NullLogger<AuditLogService>.Instance));

        var model = await service.LoadAsync(27339);

        Assert.NotNull(model);
        Assert.False(string.IsNullOrWhiteSpace(model!.TransationGuid));
    }

    [Fact]
    public async Task Load_returns_null_for_missing_project()
    {
        await using var db = TestDb.Create();
        var service = new ProjectEditService(db, new AuditLogService(db, NullLogger<AuditLogService>.Instance));

        var model = await service.LoadAsync(999999);

        Assert.Null(model);
    }
}
