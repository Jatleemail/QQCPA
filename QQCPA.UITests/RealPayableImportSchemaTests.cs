using System.Linq;
using QQCPA.Data;
using Xunit;

namespace QQCPA.UITests;

/// <summary>实付导入日志表与 004004004 权限种子必须存在（脚本已执行）。</summary>
[Collection("QQCPA Backend")]
public sealed class RealPayableImportSchemaTests
{
    public RealPayableImportSchemaTests() => TestConfigBootstrap.Ensure();

    [Fact(DisplayName = "TC-RP-IMP-SCHEMA-01 导入日志表与权限模块存在")]
    public void TablesAndPermissionSeed_Exist()
    {
        using var db = new SageLightDbContext();

        _ = db.SysRealPayableImportBatches.Select(b => b.BatchId).Take(1).ToList();
        _ = db.SysRealPayableImportBatchDetails.Select(d => d.DetailId).Take(1).ToList();

        var module = db.SysModules.Find("004004004");
        Assert.NotNull(module);
        Assert.Equal("导入日志", module!.ModuleName);
        Assert.Equal("004004", module.ParentModuleId);

        var roleIds = db.SysRoleModules
            .Where(rm => rm.ModuleId == "004004004" && rm.CanLook == true)
            .Select(rm => rm.RoleId)
            .OrderBy(x => x)
            .ToArray();
        Assert.Contains((short)3, roleIds);
        Assert.Contains((short)34, roleIds);
        Assert.Contains((short)35, roleIds);
    }
}
