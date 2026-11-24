using Microsoft.EntityFrameworkCore;
using QQCPA.Server.Data;
using Xunit;

namespace QQCPA.Server.Tests.Data;

public class SageLightDbContextTests
{
    private const string ConnectionString =
        "Server=localhost;Database=sagelightdb;User Id=sa;Password=1qaz!QAZ;TrustServerCertificate=True;Connect Timeout=30;Command Timeout=120";

    [Fact]
    public void Context_maps_shared_tables()
    {
        var options = new DbContextOptionsBuilder<SageLightDbContext>()
            .UseSqlServer(ConnectionString)
            .Options;

        using var db = new SageLightDbContext(options);

        Assert.True(db.SysDictionaries.AsNoTracking().Any());
        Assert.True(db.CustChannels.AsNoTracking().Count() > 0);
        Assert.True(db.ProjBaseInfos.AsNoTracking().Count() > 0);
    }
}
