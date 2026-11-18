using System;
using System.Collections.Generic;
using System.IO;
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
    private readonly bool _originalEnabled;

    public UserAuditLogTests(ITestOutputHelper output)
    {
        _out = output;
        TestConfigBootstrap.Ensure();
        _originalEnabled = UserAuditLogService.Enabled;
        UserAuditLogService.Enabled = false; // 用例内再 LoginForAudit() 打开
    }

    private SysUser LoginForAudit()
    {
        var user = BackendSession.LoginAsTestUser();
        Session.CurrentUser = user;
        UserAuditLogService.Enabled = true;
        return user;
    }

    [Fact(DisplayName = "TC-AUDIT-SCHEMA-01 用户日志表结构与菜单数据")]
    public void TC_AUDIT_SCHEMA_01()
    {
        using var db = new SageLightDbContext();

        var moduleColumn = db.Database.SqlQueryRaw<int>(
            "SELECT COUNT(*) AS Value FROM INFORMATION_SCHEMA.COLUMNS " +
            "WHERE TABLE_NAME = 'Sys_UserLog' AND COLUMN_NAME = 'ModuleName'").Single();
        Assert.Equal(1, moduleColumn);

        var moduleLength = db.Database.SqlQueryRaw<int>(
            "SELECT CHARACTER_MAXIMUM_LENGTH AS Value FROM INFORMATION_SCHEMA.COLUMNS " +
            "WHERE TABLE_NAME = 'Sys_UserLog' AND COLUMN_NAME = 'ModuleName'").Single();
        Assert.Equal(50, moduleLength);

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
        Assert.False(menu.IsPublic);
        Assert.Equal("Documents.png", menu.IconUri);
        Assert.Equal((short?)1014, menu.Sort);

        // 静态校验初始化脚本：不得插入 Sys_RoleModule（008014 默认仅 admin 可见）。
        // 改成查脚本而非查运行库，管理员事后合法授权也不会让本用例失败。
        var repoRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));
        var sqlPath = Path.Combine(repoRoot, "database", "user-audit-log.sql");
        Assert.True(File.Exists(sqlPath), $"未找到初始化脚本：{sqlPath}");
        var script = File.ReadAllText(sqlPath);
        Assert.False(script.Contains("Sys_RoleModule"),
            "初始化脚本不得插入角色授权，008014 默认仅 admin 可见");
    }

    [Fact(DisplayName = "TC-AUDIT-BUILD-01 新增客户生成中文摘要")]
    public void TC_AUDIT_BUILD_01()
    {
        LoginForAudit();
        var name = Prefix + "客户" + Guid.NewGuid().ToString("N")[..4];
        using var db = new SageLightDbContext();
        db.CustOrganizations.Add(new CustOrganization { Name = name });

        var logs = UserAuditLogService.BuildLogs(db);

        Assert.Single(logs);
        Assert.Equal("客户信息", logs[0].ModuleName);
        Assert.Equal("新增", logs[0].WorkType);
        Assert.Contains("客户", logs[0].WorkContent);
        Assert.Contains(name, logs[0].WorkContent);
    }

    [Fact(DisplayName = "TC-AUDIT-BUILD-02 修改客户输出字段旧值→新值")]
    public void TC_AUDIT_BUILD_02()
    {
        LoginForAudit();
        var oldName = Prefix + "旧" + Guid.NewGuid().ToString("N")[..4];
        var newName = Prefix + "新" + Guid.NewGuid().ToString("N")[..4];
        using var db = new SageLightDbContext();
        var entity = new CustOrganization { Name = oldName };
        db.CustOrganizations.Add(entity);
        UserAuditLogService.Enabled = false;
        db.SaveChanges();
        UserAuditLogService.Enabled = true;

        var tracked = db.CustOrganizations.Find(entity.CustId)!;
        tracked.Name = newName;
        var logs = UserAuditLogService.BuildLogs(db);

        Assert.Single(logs);
        Assert.Equal("修改", logs[0].WorkType);
        Assert.Contains("名称", logs[0].WorkContent);
        Assert.Contains($"{oldName}→{newName}", logs[0].WorkContent);
    }

    [Fact(DisplayName = "TC-AUDIT-BUILD-03 删除客户生成删除摘要")]
    public void TC_AUDIT_BUILD_03()
    {
        LoginForAudit();
        var name = Prefix + "删" + Guid.NewGuid().ToString("N")[..4];
        using var db = new SageLightDbContext();
        var entity = new CustOrganization { Name = name };
        db.CustOrganizations.Add(entity);
        UserAuditLogService.Enabled = false;
        db.SaveChanges();
        UserAuditLogService.Enabled = true;

        var tracked = db.CustOrganizations.Find(entity.CustId)!;
        db.CustOrganizations.Remove(tracked);
        var logs = UserAuditLogService.BuildLogs(db);

        Assert.Single(logs);
        Assert.Equal("删除", logs[0].WorkType);
        Assert.Contains(name, logs[0].WorkContent);
    }

    [Fact(DisplayName = "TC-AUDIT-BUILD-04 群聊与文件记录被排除")]
    public void TC_AUDIT_BUILD_04()
    {
        LoginForAudit();
        using var db = new SageLightDbContext();
        db.FileManagements.Add(new FileManagement
        {
            Name = Prefix + "文件", CreateTime = DateTime.Now, CreateUserId = 1
        });
        db.ProjChatMessages.Add(new ProjChatMessage { MessageContent = Prefix + "消息" });

        var logs = UserAuditLogService.BuildLogs(db);

        Assert.Empty(logs);
    }

    [Fact(DisplayName = "TC-AUDIT-BUILD-05 文件字典只记业务服务类型")]
    public void TC_AUDIT_BUILD_05()
    {
        LoginForAudit();
        using var db = new SageLightDbContext();
        db.SysFileDictionaries.AddRange(
            new SysFileDictionary { Name = Prefix + "服务", FileType = "ServiceSystem", ParentId = 0 },
            new SysFileDictionary { Name = Prefix + "目录", FileType = "Folder", ParentId = 0 });

        var logs = UserAuditLogService.BuildLogs(db);

        Assert.Single(logs);
        Assert.Equal("服务类型管理", logs[0].ModuleName);
        Assert.Contains("服务", logs[0].WorkContent);
    }

    [Fact(DisplayName = "TC-AUDIT-BUILD-06 密码只记已修改不记值")]
    public void TC_AUDIT_BUILD_06()
    {
        LoginForAudit();
        var login = Prefix + "u" + Guid.NewGuid().ToString("N")[..6];
        using var db = new SageLightDbContext();
        var user = new SysUser
        {
            // Sex 在库中为 NOT NULL（无默认值），brief 的样例漏了它，补上才能落库
            LoginName = login, Name = Prefix + "用户", Sex = "男",
            EncryptPassword = "old", Status = 1,
            UserGuid = Guid.NewGuid().ToString()
        };
        db.SysUsers.Add(user);
        UserAuditLogService.Enabled = false;
        db.SaveChanges();
        UserAuditLogService.Enabled = true;

        var tracked = db.SysUsers.Find(user.UserId)!;
        tracked.EncryptPassword = "new-secret-value";
        var logs = UserAuditLogService.BuildLogs(db);

        Assert.Single(logs);
        Assert.Contains("密码已修改", logs[0].WorkContent);
        Assert.DoesNotContain("new-secret-value", logs[0].WorkContent);
    }

    [Fact(DisplayName = "TC-AUDIT-BUILD-07 同类多条合并为一条")]
    public void TC_AUDIT_BUILD_07()
    {
        LoginForAudit();
        using var db = new SageLightDbContext();
        db.CustOrganizations.AddRange(
            new CustOrganization { Name = Prefix + "甲" + Guid.NewGuid().ToString("N")[..4] },
            new CustOrganization { Name = Prefix + "乙" + Guid.NewGuid().ToString("N")[..4] });

        var logs = UserAuditLogService.BuildLogs(db);

        Assert.Single(logs);
        Assert.Contains("2 条", logs[0].WorkContent);
    }

    public void Dispose()
    {
        UserAuditLogService.Enabled = false;
        using var db = new SageLightDbContext();
        db.SysUserLogs.RemoveRange(db.SysUserLogs.Where(l => l.WorkContent != null && l.WorkContent.Contains(Prefix)));
        using (UserAuditLogService.Suppress())
        {
            db.CustOrganizations.RemoveRange(db.CustOrganizations.Where(c => c.Name.StartsWith(Prefix)));
            db.SysUsers.RemoveRange(db.SysUsers.Where(u => u.LoginName.StartsWith(Prefix)));
            db.FileManagements.RemoveRange(db.FileManagements.Where(f => f.Name.StartsWith(Prefix)));
            db.ProjChatMessages.RemoveRange(db.ProjChatMessages.Where(m => m.MessageContent.StartsWith(Prefix)));
            db.SysFileDictionaries.RemoveRange(db.SysFileDictionaries.Where(f => f.Name.StartsWith(Prefix)));
            db.SaveChanges();
        }
        UserAuditLogService.Enabled = _originalEnabled;
    }
}
