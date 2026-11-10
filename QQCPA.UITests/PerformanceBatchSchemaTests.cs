using System.Linq;
using QQCPA.Data;
using Xunit;

namespace QQCPA.UITests;

/// <summary>批处理日志表与 004001002 权限种子必须存在（脚本已执行）。</summary>
[Collection("QQCPA Backend")]
public sealed class PerformanceBatchSchemaTests
{
    public PerformanceBatchSchemaTests() => TestConfigBootstrap.Ensure();

    [Fact(DisplayName = "TC-PBATCH-SCHEMA-01 日志表与权限模块存在")]
    public void TablesAndPermissionSeed_Exist()
    {
        using var db = new SageLightDbContext();

        // 触发真实查询以证明两张表存在（不依赖表内是否有数据）
        _ = db.SysPerformanceBatchLogs.Select(b => b.BatchId).Take(1).ToList();
        _ = db.SysPerformanceBatchLogDetails.Select(d => d.DetailId).Take(1).ToList();

        var module = db.SysModules.Find("004001002");
        Assert.NotNull(module);
        Assert.Equal("批处理日志", module!.ModuleName);
        Assert.Equal("004001001", module.ParentModuleId);

        var roleIds = db.SysRoleModules
            .Where(rm => rm.ModuleId == "004001002" && rm.CanLook == true)
            .Select(rm => rm.RoleId)
            .OrderBy(x => x)
            .ToArray();
        // 只钉住必须有的三个角色；运营中新增授权不应让测试变红。
        Assert.Contains((short)3, roleIds);
        Assert.Contains((short)34, roleIds);
        Assert.Contains((short)35, roleIds);
    }
}
