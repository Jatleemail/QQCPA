using Microsoft.EntityFrameworkCore;
using QQCPA.Server.Data;

namespace QQCPA.Server.Tests;

internal static class TestDb
{
    public const string ConnectionString =
        "Server=localhost;Database=sagelightdb;User Id=sa;Password=1qaz!QAZ;TrustServerCertificate=True;Connect Timeout=30;Command Timeout=120";

    public static SageLightDbContext Create() =>
        new(new DbContextOptionsBuilder<SageLightDbContext>()
            .UseSqlServer(ConnectionString)
            .Options);
}
