using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using DevExpress.Xpf.Grid;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Services;
using QQCPA.Views.SystemManagement;
using Xunit;

namespace QQCPA.UITests;

[Collection("QQCPA Backend")]
public sealed class UserAuditLogTests : IDisposable
{
    private const string Prefix = "UITEST_AUDIT_";
    private readonly bool _originalEnabled;

    public UserAuditLogTests()
    {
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
        // 改成查脚本而非查运行库，管理员事后合法授权也不会让本用例失败；
        // 先剥离 SQL 注释，注释里只是“提到”表名/模块号不应判失败。
        var repoRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));
        var sqlPath = Path.Combine(repoRoot, "database", "user-audit-log.sql");
        Assert.True(File.Exists(sqlPath), $"未找到初始化脚本：{sqlPath}");
        var script = File.ReadAllText(sqlPath);
        var code = Regex.Replace(script, @"--[^\r\n]*|/\*.*?\*/", " ", RegexOptions.Singleline);
        Assert.DoesNotMatch(@"(?is)\binsert\s+into\s+(?:\[?dbo\]?\.)?\[?Sys_RoleModule", code);
        Assert.DoesNotMatch(@"(?is)\bgrant\b[^;]*(?:Sys_RoleModule|008014)", code);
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

    [Fact(DisplayName = "TC-AUDIT-BUILD-08 密码提示不受三字段上限影响")]
    public void TC_AUDIT_BUILD_08()
    {
        LoginForAudit();
        var login = Prefix + "p" + Guid.NewGuid().ToString("N")[..6];
        using var db = new SageLightDbContext();
        var user = new SysUser
        {
            LoginName = login, Name = Prefix + "用户", Sex = "男",
            EncryptPassword = "old", Status = 1,
            UserGuid = Guid.NewGuid().ToString()
        };
        db.SysUsers.Add(user);
        UserAuditLogService.Enabled = false;
        db.SaveChanges();
        UserAuditLogService.Enabled = true;

        // 改 6 个非敏感字段（确保无论属性枚举顺序如何都填满 3 个展示位），再改密码：
        // 密码提示仍必须出现。字段必须覆盖属性名字母序与声明序两种情况。
        var tracked = db.SysUsers.Find(user.UserId)!;
        tracked.Name = Prefix + "改名";
        tracked.Phone = "13800000001";
        tracked.CellPhone = "13900000002";
        tracked.Email = "audit@example.com";
        tracked.Address = "审计路 1 号";
        tracked.Description = "审计字段上限校验";
        tracked.EncryptPassword = "secret-should-not-leak";
        var logs = UserAuditLogService.BuildLogs(db);

        Assert.Single(logs);
        Assert.Equal("修改", logs[0].WorkType);
        Assert.Contains("密码已修改", logs[0].WorkContent);
        Assert.DoesNotContain("secret-should-not-leak", logs[0].WorkContent);
    }

    [Fact(DisplayName = "TC-AUDIT-SAVE-01 SaveChanges 写入审计行")]
    public void TC_AUDIT_SAVE_01()
    {
        var user = LoginForAudit();
        var name = Prefix + "保存" + Guid.NewGuid().ToString("N")[..4];
        try
        {
            using var db = new SageLightDbContext();
            db.CustOrganizations.Add(new CustOrganization { Name = name });
            db.SaveChanges();
            using var verify = new SageLightDbContext();
            var log = verify.SysUserLogs.AsNoTracking()
                .Where(l => l.WorkContent != null && l.WorkContent.Contains(name))
                .OrderByDescending(l => l.UserLogId).FirstOrDefault();
            Assert.NotNull(log);
            Assert.Equal("客户信息", log!.ModuleName);
            Assert.Equal(user.UserId, log.UserId);
        }
        finally
        {
            using var cleanup = new SageLightDbContext();
            using (UserAuditLogService.Suppress())
            {
                cleanup.CustOrganizations.RemoveRange(cleanup.CustOrganizations.Where(c => c.Name.StartsWith(Prefix)));
                cleanup.SaveChanges();
            }
        }
    }

    [Fact(DisplayName = "TC-AUDIT-SAVE-02 事务回滚不留日志")]
    public void TC_AUDIT_SAVE_02()
    {
        LoginForAudit();
        var name = Prefix + "回滚" + Guid.NewGuid().ToString("N")[..4];
        using (var db = new SageLightDbContext())
        using (var tx = db.Database.BeginTransaction())
        {
            db.CustOrganizations.Add(new CustOrganization { Name = name });
            db.SaveChanges();
            // 回滚前先证明日志确实在事务内写过，否则“回滚后无日志”会空洞地通过。
            Assert.True(db.SysUserLogs.Any(l => l.WorkContent != null && l.WorkContent.Contains(name)));
            tx.Rollback();
        }
        using var verify = new SageLightDbContext();
        Assert.False(verify.CustOrganizations.Any(c => c.Name == name));
        Assert.False(verify.SysUserLogs.Any(l => l.WorkContent != null && l.WorkContent.Contains(name)));
    }

    [Fact(DisplayName = "TC-AUDIT-SAVE-03 无登录用户不写日志且不抛异常")]
    public void TC_AUDIT_SAVE_03()
    {
        var saved = Session.CurrentUser;
        try
        {
            UserAuditLogService.Enabled = true; // 确保走的是“无用户”分支，而不是总开关关闭
            Session.CurrentUser = null;
            var name = Prefix + "匿名" + Guid.NewGuid().ToString("N")[..4];
            using var db = new SageLightDbContext();
            db.CustOrganizations.Add(new CustOrganization { Name = name });
            var ex = Record.Exception(() => db.SaveChanges());
            Assert.Null(ex);
            Assert.False(db.SysUserLogs.AsNoTracking()
                .Any(l => l.WorkContent != null && l.WorkContent.Contains(name)));
            using (UserAuditLogService.Suppress())
            {
                db.CustOrganizations.RemoveRange(db.CustOrganizations.Where(c => c.Name == name));
                db.SaveChanges();
            }
        }
        finally { Session.CurrentUser = saved; }
    }

    [Fact(DisplayName = "TC-AUDIT-SAVE-04 抑制作用域关闭自动日志")]
    public void TC_AUDIT_SAVE_04()
    {
        LoginForAudit();
        var a = Prefix + "抑制" + Guid.NewGuid().ToString("N")[..4];
        var b = Prefix + "恢复" + Guid.NewGuid().ToString("N")[..4];
        using var db = new SageLightDbContext();
        using (UserAuditLogService.Suppress())
        {
            db.CustOrganizations.Add(new CustOrganization { Name = a });
            db.SaveChanges();
        }
        db.CustOrganizations.Add(new CustOrganization { Name = b });
        db.SaveChanges();

        Assert.False(db.SysUserLogs.AsNoTracking().Any(l => l.WorkContent!.Contains(a)));
        Assert.True(db.SysUserLogs.AsNoTracking().Any(l => l.WorkContent!.Contains(b)));

        using (UserAuditLogService.Suppress())
        {
            db.CustOrganizations.RemoveRange(db.CustOrganizations.Where(c => c.Name == a || c.Name == b));
            db.SaveChanges();
        }
    }

    [Fact(DisplayName = "TC-AUDIT-SAVE-05 日志写入失败不影响业务")]
    public void TC_AUDIT_SAVE_05()
    {
        LoginForAudit();
        using var db = new SageLightDbContext();
        var logs = new List<SysUserLog>
        {
            new() { ModuleName = "客户信息", WorkType = "新增", WorkContent = "测试", CreateTime = DateTime.Now }
        };
        var ex = Record.Exception(() =>
            UserAuditLogService.WriteLogs(db, logs, () => throw new InvalidOperationException("boom")));
        Assert.Null(ex);
        Assert.All(logs, l => Assert.Equal(EntityState.Detached, db.Entry(l).State));
    }

    [Fact(DisplayName = "TC-AUDIT-SAVE-06 显式写入落库并截断")]
    public void TC_AUDIT_SAVE_06()
    {
        var user = LoginForAudit();
        var marker = Prefix + "显式" + Guid.NewGuid().ToString("N")[..4];
        var content = marker + new string('长', 600);
        UserAuditLogService.WriteExplicit("项目信息", "删除", "项目", content);

        using var db = new SageLightDbContext();
        var log = db.SysUserLogs.AsNoTracking()
            .Where(l => l.WorkContent != null && l.WorkContent.Contains(marker))
            .OrderByDescending(l => l.UserLogId).FirstOrDefault();
        Assert.NotNull(log);
        Assert.Equal("删除", log!.WorkType);
        Assert.Equal("项目信息", log.ModuleName);
        Assert.Equal(user.UserId, log.CreateUserId);
        Assert.True(log.WorkContent!.Length <= 500);
    }

    [Fact(DisplayName = "TC-AUDIT-SAVE-07 SaveChanges(false) 不写审计且不重复提交")]
    public void TC_AUDIT_SAVE_07_SaveChangesFalseSkipsAudit()
    {
        LoginForAudit();
        var name = Prefix + "不审计" + Guid.NewGuid().ToString("N")[..4];

        // acceptAllChangesOnSuccess:false 时不得再写审计：业务实体仍是 Added/Modified，
        // 日志保存会重复提交它们（重复插入或标识键冲突）。上下文直接 Dispose，不再保存。
        var ex = Record.Exception(() =>
        {
            using var db = new SageLightDbContext();
            db.CustOrganizations.Add(new CustOrganization { Name = name });
            db.SaveChanges(acceptAllChangesOnSuccess: false);
        });
        Assert.Null(ex);

        using var verify = new SageLightDbContext();
        Assert.Equal(1, verify.CustOrganizations.Count(c => c.Name == name));
        Assert.False(verify.SysUserLogs.Any(l => l.WorkContent != null && l.WorkContent.Contains(name)));

        using (UserAuditLogService.Suppress())
        {
            verify.CustOrganizations.RemoveRange(verify.CustOrganizations.Where(c => c.Name == name));
            verify.SaveChanges();
        }
    }

    [Fact(DisplayName = "TC-AUDIT-SAVE-08 WriteExplicit 总开关关闭/未登录时不写入")]
    public void TC_AUDIT_SAVE_08_WriteExplicitNoOps()
    {
        LoginForAudit();
        var savedUser = Session.CurrentUser;
        var savedEnabled = UserAuditLogService.Enabled;
        try
        {
            var markerOff = Prefix + "关闭" + Guid.NewGuid().ToString("N")[..4];
            UserAuditLogService.Enabled = false;
            UserAuditLogService.WriteExplicit("客户信息", "新增", "客户", markerOff);

            var markerAnon = Prefix + "匿名显式" + Guid.NewGuid().ToString("N")[..4];
            UserAuditLogService.Enabled = true;
            Session.CurrentUser = null;
            UserAuditLogService.WriteExplicit("客户信息", "新增", "客户", markerAnon);

            using var verify = new SageLightDbContext();
            Assert.False(verify.SysUserLogs.Any(l => l.WorkContent != null && l.WorkContent.Contains(markerOff)));
            Assert.False(verify.SysUserLogs.Any(l => l.WorkContent != null && l.WorkContent.Contains(markerAnon)));
        }
        finally
        {
            Session.CurrentUser = savedUser;
            UserAuditLogService.Enabled = savedEnabled;
        }
    }

    [Fact(DisplayName = "TC-AUDIT-LOGIN-01 登录写中文日志")]
    public void TC_AUDIT_LOGIN_01()
    {
        UserAuditLogService.Enabled = true;
        var before = CurrentMaxLogId();
        try
        {
            using var db = new SageLightDbContext();
            var auth = new AuthService(db);
            var user = auth.Login(TestConfig.LoginName, TestConfig.Password);
            Assert.NotNull(user);

            using var verify = new SageLightDbContext();
            var logs = verify.SysUserLogs.AsNoTracking()
                .Where(l => l.UserLogId > before)
                .OrderByDescending(l => l.UserLogId)
                .ToList();
            Assert.Single(logs);
            Assert.Equal("登录", logs[0].WorkType);
            Assert.Equal("系统登录", logs[0].ModuleName);
            Assert.Contains(TestConfig.LoginName, logs[0].WorkContent);
        }
        finally
        {
            // 断言失败也要清理：登录日志内容不含 UITEST_AUDIT_ 前缀，Dispose 兜不住。
            DeleteLogsAfter(before);
        }
    }

    [Fact(DisplayName = "TC-AUDIT-LOGIN-02 退出写中文日志")]
    public void TC_AUDIT_LOGIN_02_Logout()
    {
        var savedUser = Session.CurrentUser;
        var savedModules = Session.ModulePermissions;
        var savedPermissions = Session.RolePermissions;
        var user = LoginForAudit(); // 结束后 Enabled = true；登录本身不写日志
        var before = CurrentMaxLogId();
        try
        {
            using var db = new SageLightDbContext();
            new AuthService(db).Logout();

            using var verify = new SageLightDbContext();
            var logs = verify.SysUserLogs.AsNoTracking()
                .Where(l => l.UserLogId > before)
                .OrderByDescending(l => l.UserLogId)
                .ToList();
            Assert.Single(logs);
            Assert.Equal("退出", logs[0].WorkType);
            Assert.Equal("系统登录", logs[0].ModuleName);
            Assert.Contains(TestConfig.LoginName, logs[0].WorkContent);
        }
        finally
        {
            DeleteLogsAfter(before);
            // Logout 会清空会话，用例结束前恢复，避免影响同集合后续用例。
            Session.CurrentUser = savedUser;
            Session.ModulePermissions = savedModules;
            Session.RolePermissions = savedPermissions;
        }
    }

    private static int CurrentMaxLogId()
    {
        using var db = new SageLightDbContext();
        return db.SysUserLogs.Max(l => (int?)l.UserLogId) ?? 0;
    }

    private static void DeleteLogsAfter(int before)
    {
        try
        {
            using var db = new SageLightDbContext();
            using (UserAuditLogService.Suppress())
            {
                db.SysUserLogs.RemoveRange(db.SysUserLogs.Where(l => l.UserLogId > before));
                db.SaveChanges();
            }
        }
        catch
        {
            // 收尾清理尽力而为，不得掩盖原始断言失败。
        }
    }

    [Fact(DisplayName = "TC-AUDIT-QUERY-01 按用户与内容过滤")]
    public void TC_AUDIT_QUERY_01()
    {
        var user = LoginForAudit();
        var marker = Prefix + "查询" + Guid.NewGuid().ToString("N")[..4];
        using var db = new SageLightDbContext();
        db.SysUserLogs.Add(new SysUserLog
        {
            UserId = user.UserId, ModuleName = "客户信息", WorkType = "新增",
            WorkContent = marker, CreateTime = DateTime.Now, CreateUserId = user.UserId
        });
        db.SaveChanges();

        var rows = UserLogQueryService.Load(db, new UserLogFilter
        {
            UserId = user.UserId, Keyword = marker,
            From = DateTime.Today.AddDays(-1), To = DateTime.Today.AddDays(1)
        });
        Assert.Single(rows);
        Assert.Equal(marker, rows[0].WorkContent);
    }

    [Fact(DisplayName = "TC-AUDIT-QUERY-02 存量 Login/Logout 归一化")]
    public void TC_AUDIT_QUERY_02()
    {
        var user = LoginForAudit();
        var marker = Prefix + "存量" + Guid.NewGuid().ToString("N")[..4];
        using var db = new SageLightDbContext();
        db.SysUserLogs.Add(new SysUserLog
        {
            UserId = user.UserId, ModuleName = null, WorkType = "Login",
            WorkContent = marker, CreateTime = DateTime.Now, CreateUserId = user.UserId
        });
        db.SaveChanges();

        var rows = UserLogQueryService.Load(db, new UserLogFilter
        {
            UserId = user.UserId, WorkType = "登录", Keyword = marker
        });
        Assert.Single(rows);
        Assert.Equal("登录", UserLogQueryService.NormalizeWorkType(rows[0].WorkType));
        Assert.Equal("系统登录", UserLogQueryService.NormalizeModuleName(rows[0].ModuleName, rows[0].WorkType));
    }

    [Fact(DisplayName = "TC-AUDIT-QUERY-03 同分钟按 UserLogID 倒序")]
    public void TC_AUDIT_QUERY_03()
    {
        var user = LoginForAudit();
        var marker = Prefix + "排序" + Guid.NewGuid().ToString("N")[..4];
        var time = DateTime.Now;
        using var db = new SageLightDbContext();
        db.SysUserLogs.AddRange(
            new SysUserLog { UserId = user.UserId, WorkType = "新增", WorkContent = marker + "1", CreateTime = time },
            new SysUserLog { UserId = user.UserId, WorkType = "新增", WorkContent = marker + "2", CreateTime = time });
        db.SaveChanges();

        var rows = UserLogQueryService.Load(db, new UserLogFilter { UserId = user.UserId, Keyword = marker });
        Assert.Equal(2, rows.Count);
        Assert.True(rows[0].UserLogId > rows[1].UserLogId);
    }

    [Fact(DisplayName = "TC-AUDIT-QUERY-04 空模块名 Login 归入系统登录")]
    public void TC_AUDIT_QUERY_04()
    {
        var user = LoginForAudit();
        var marker = Prefix + "空模块" + Guid.NewGuid().ToString("N")[..4];
        using var db = new SageLightDbContext();
        db.SysUserLogs.Add(new SysUserLog
        {
            UserId = user.UserId, ModuleName = "", WorkType = "Login",
            WorkContent = marker, CreateTime = DateTime.Now, CreateUserId = user.UserId
        });
        db.SaveChanges();

        var rows = UserLogQueryService.Load(db, new UserLogFilter
        {
            UserId = user.UserId, ModuleName = "系统登录", Keyword = marker
        });
        Assert.Single(rows);
        Assert.Equal("系统登录", UserLogQueryService.NormalizeModuleName(rows[0].ModuleName, rows[0].WorkType));
    }

    [Fact(DisplayName = "TC-AUDIT-ACCESS-01 admin 或已授权角色可见")]
    public void TC_AUDIT_ACCESS_01()
    {
        var originalUser = Session.CurrentUser;
        var originalModules = Session.ModulePermissions;
        try
        {
            // 清空环境权限：admin 必须走 LoginName 分支，不能靠残留的 008014 授权通过。
            Session.ModulePermissions = new List<SysModule>();
            Session.CurrentUser = new SysUser { UserId = 999, LoginName = "admin", Name = "管理员" };
            Assert.True(UserLogAccess.CanView);

            Session.CurrentUser = new SysUser { UserId = 1000, LoginName = "liujw", Name = "李剑" };
            Session.ModulePermissions = new List<SysModule>
                { new() { ModuleId = UserLogAccess.ModuleId, ModuleName = "用户日志" } };
            Assert.True(UserLogAccess.CanView);
        }
        finally
        {
            Session.CurrentUser = originalUser;
            Session.ModulePermissions = originalModules;
        }
    }

    [Fact(DisplayName = "TC-AUDIT-ACCESS-02 未授权非 admin 不可见")]
    public void TC_AUDIT_ACCESS_02()
    {
        var originalUser = Session.CurrentUser;
        var originalModules = Session.ModulePermissions;
        try
        {
            Session.CurrentUser = new SysUser { UserId = 1000, LoginName = "liujw", Name = "李剑" };
            Session.ModulePermissions = new List<SysModule>();
            Assert.False(UserLogAccess.CanView);
        }
        finally
        {
            Session.CurrentUser = originalUser;
            Session.ModulePermissions = originalModules;
        }
    }

    [Fact(DisplayName = "TC-AUDIT-ACCESS-03 未授权 LogPage 不加载数据")]
    public void TC_AUDIT_ACCESS_03_LogPageGate()
    {
        var originalUser = Session.CurrentUser;
        var originalModules = Session.ModulePermissions;
        try
        {
            var state = RunOnSta(() =>
            {
                Session.CurrentUser = new SysUser { UserId = 1000, LoginName = "liujw", Name = "李剑" };
                Session.ModulePermissions = new List<SysModule>();

                var page = new LogPage();
                page.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));

                // 工具栏同样是数据入口：未授权时点查询/刷新也不得加载或重绑数据。
                ((Button)page.FindName("SearchButton")!)
                    .RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                ((Button)page.FindName("RefreshButton")!)
                    .RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

                var grid = (GridControl)page.FindName("gridControl")!;
                var count = (TextBlock)page.FindName("DataCountText")!;
                return (grid.Visibility, count.Text, Items: grid.ItemsSource);
            });

            Assert.Equal(Visibility.Collapsed, state.Visibility);
            Assert.Equal("无权限查看用户日志", state.Text);
            Assert.Null(state.Items);
        }
        finally
        {
            Session.CurrentUser = originalUser;
            Session.ModulePermissions = originalModules;
        }
    }

    [Fact(DisplayName = "TC-AUDIT-SOFT-01 用户软删除记删除日志")]
    public void TC_AUDIT_SOFT_01()
    {
        LoginForAudit();
        var login = Prefix + "del" + Guid.NewGuid().ToString("N")[..6];
        var name = Prefix + "离职用户";
        using var db = new SageLightDbContext();
        var user = new SysUser
        {
            LoginName = login, Name = name, Sex = "男", Status = 1, EncryptPassword = "x",
            UserGuid = Guid.NewGuid().ToString()
        };
        db.SysUsers.Add(user);
        UserAuditLogService.Enabled = false;
        db.SaveChanges();
        UserAuditLogService.Enabled = true;

        using (UserAuditLogService.Suppress())
        {
            var tracked = db.SysUsers.Find(user.UserId)!;
            tracked.Status = 0;
            db.SaveChanges();
        }
        UserAuditLogService.WriteExplicit("用户管理", "删除", "用户", $"{name}（标记为离职）");

        var log = db.SysUserLogs.AsNoTracking()
            .Where(l => l.WorkContent != null && l.WorkContent.Contains(name))
            .OrderByDescending(l => l.UserLogId).FirstOrDefault();
        Assert.NotNull(log);
        Assert.Equal("删除", log!.WorkType);
        Assert.Contains("标记为离职", log.WorkContent);

        using (UserAuditLogService.Suppress())
        {
            db.SysUsers.RemoveRange(db.SysUsers.Where(u => u.LoginName.StartsWith(Prefix)));
            db.SaveChanges();
        }
    }

    [Fact(DisplayName = "TC-AUDIT-SOFT-02 客户软删除记删除日志")]
    public void TC_AUDIT_SOFT_02()
    {
        LoginForAudit();
        var name = Prefix + "终止客户";
        using var db = new SageLightDbContext();
        var customer = new CustOrganization { Name = name };
        db.CustOrganizations.Add(customer);
        UserAuditLogService.Enabled = false;
        db.SaveChanges();
        UserAuditLogService.Enabled = true;

        using (UserAuditLogService.Suppress())
        {
            var tracked = db.CustOrganizations.Find(customer.CustId)!;
            tracked.Status = 0;
            db.SaveChanges();
        }
        UserAuditLogService.WriteExplicit("客户信息", "删除", "客户", $"{name}（标记为终止）");

        var log = db.SysUserLogs.AsNoTracking()
            .Where(l => l.WorkContent != null && l.WorkContent.Contains(name))
            .OrderByDescending(l => l.UserLogId).FirstOrDefault();
        Assert.NotNull(log);
        Assert.Equal("删除", log!.WorkType);

        using (UserAuditLogService.Suppress())
        {
            db.CustOrganizations.RemoveRange(db.CustOrganizations.Where(c => c.Name.StartsWith(Prefix)));
            db.SaveChanges();
        }
    }

    private static readonly TimeSpan StaTimeout = TimeSpan.FromSeconds(240);

    /// <summary>同本仓其它直测（各自持有一份，无共享基类）。</summary>
    private static T RunOnSta<T>(Func<T> action)
    {
        Exception? error = null;
        T result = default!;
        using var done = new ManualResetEventSlim(false);
        var thread = new Thread(() =>
        {
            try
            {
                var dispatcher = Dispatcher.CurrentDispatcher;
                SynchronizationContext.SetSynchronizationContext(
                    new DispatcherSynchronizationContext(dispatcher));
                result = action();
            }
            catch (Exception ex) { error = ex; }
            finally { done.Set(); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        if (!done.Wait(StaTimeout))
            throw new TimeoutException($"STA 线程未在 {StaTimeout.TotalSeconds:0} 秒内完成");
        if (error is not null)
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw();
        return result;
    }

    public void Dispose()
    {
        try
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
        }
        finally
        {
            // 清理抛异常也必须还原总开关，避免污染同一集合中的后续用例。
            UserAuditLogService.Enabled = _originalEnabled;
        }
    }
}
