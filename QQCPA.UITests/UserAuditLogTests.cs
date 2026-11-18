using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Services;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

[Collection("QQCPA Backend")]
public sealed class UserAuditLogTests : IDisposable
{
    private const string Prefix = "UITEST_AUDIT_";
    private readonly ITestOutputHelper _out;

    public UserAuditLogTests(ITestOutputHelper output)
    {
        _out = output;
        TestConfigBootstrap.Ensure();
    }

    [Fact(DisplayName = "TC-AUDIT-SCHEMA-01 用户日志表结构与菜单数据")]
    public void TC_AUDIT_SCHEMA_01()
    {
        using var db = new SageLightDbContext();

        var moduleColumn = db.Database.SqlQueryRaw<int>(
            "SELECT COUNT(*) AS Value FROM INFORMATION_SCHEMA.COLUMNS " +
            "WHERE TABLE_NAME = 'Sys_UserLog' AND COLUMN_NAME = 'ModuleName'").Single();
        Assert.Equal(1, moduleColumn);

        var contentLength = db.Database.SqlQueryRaw<int>(
            "SELECT CHARACTER_MAXIMUM_LENGTH AS Value FROM INFORMATION_SCHEMA.COLUMNS " +
            "WHERE TABLE_NAME = 'Sys_UserLog' AND COLUMN_NAME = 'WorkContent'").Single();
        Assert.Equal(500, contentLength);

        var menu = db.SysModules.AsNoTracking().FirstOrDefault(m => m.ModuleId == "008014");
        Assert.NotNull(menu);
        Assert.Equal("用户日志", menu!.ModuleName);
        Assert.Equal("008", menu.ParentModuleId);
        Assert.Equal("SystemManagement/LogPage.xaml", menu.NavigateUri);
        Assert.True(menu.IsListMenu);
        Assert.Equal((short?)1014, menu.Sort);
        Assert.False(db.SysRoleModules.AsNoTracking().Any(rm => rm.ModuleId == "008014"),
            "008014 默认不授权给任何角色，仅 admin 可见");
    }

    public void Dispose()
    {
        using var db = new SageLightDbContext();
        db.SysUserLogs.RemoveRange(db.SysUserLogs.Where(l => l.WorkContent != null && l.WorkContent.Contains(Prefix)));
        db.SaveChanges();
    }
}
