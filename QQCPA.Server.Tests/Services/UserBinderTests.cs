using Microsoft.EntityFrameworkCore;
using QQCPA.Server.Data.Entities;
using QQCPA.Server.Services.Auth;
using Xunit;

namespace QQCPA.Server.Tests.Services;

public class UserBinderTests
{
    private static SysUser User(short status = 28, string password = "secret") => new()
    {
        UserId = 7001,
        LoginName = "tester",
        Name = "测试用户",
        Status = status,
        UserGuid = "guid",
        Sex = "男",
        EncryptPassword = password,
    };

    private static SysUserDingTalk Map(int userId, string dingTalkId) => new()
    {
        UserId = userId,
        DingTalkUserId = dingTalkId,
        MatchType = "auto",
        SyncTime = DateTime.Now,
        CreateTime = DateTime.Now,
    };

    [Fact]
    public void Unknown_login_name_is_not_found()
    {
        Assert.Equal(BindOutcome.UserNotFound,
            UserBinder.Evaluate(null, "secret", "dt-1", null, null));
    }

    [Fact]
    public void Plain_password_matches()
    {
        Assert.Equal(BindOutcome.Success,
            UserBinder.Evaluate(User(), "secret", "dt-1", null, null));
    }

    [Fact]
    public void Md5_password_matches()
    {
        var user = User(password: MD5Helper.ComputeHash("secret"));

        Assert.Equal(BindOutcome.Success,
            UserBinder.Evaluate(user, "secret", "dt-1", null, null));
    }

    [Fact]
    public void Wrong_password_is_rejected()
    {
        Assert.Equal(BindOutcome.WrongPassword,
            UserBinder.Evaluate(User(), "wrong", "dt-1", null, null));
    }

    [Fact]
    public void Disabled_account_is_rejected()
    {
        Assert.Equal(BindOutcome.AccountDisabled,
            UserBinder.Evaluate(User(status: 29), "secret", "dt-1", null, null));
    }

    [Fact]
    public void Account_bound_to_other_dingtalk_is_rejected()
    {
        Assert.Equal(BindOutcome.UserBoundToOtherDingTalk,
            UserBinder.Evaluate(User(), "secret", "dt-1", Map(7001, "dt-other"), null));
    }

    [Fact]
    public void Dingtalk_bound_to_other_account_is_rejected()
    {
        Assert.Equal(BindOutcome.DingTalkBoundToOtherUser,
            UserBinder.Evaluate(User(), "secret", "dt-1", null, Map(7002, "dt-1")));
    }

    [Fact]
    public void Same_pair_is_success_without_rebinding()
    {
        Assert.Equal(BindOutcome.Success,
            UserBinder.Evaluate(User(), "secret", "dt-1", Map(7001, "dt-1"), Map(7001, "dt-1")));
    }

    [Fact]
    public async Task Bind_writes_manual_mapping_and_rolls_back()
    {
        await using var db = TestDb.Create();
        await using var transaction = await db.Database.BeginTransactionAsync();

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var user = new SysUser
        {
            UserGuid = Guid.NewGuid().ToString(),
            LoginName = $"E2E-BIND-{suffix}",
            Name = $"E2E 绑定 {suffix}",
            Sex = "男",
            Status = 28,
            EncryptPassword = "E2E-PWD",
            CreateTime = DateTime.Now,
        };
        db.SysUsers.Add(user);
        await db.SaveChangesAsync();

        var dingTalkId = $"E2E-DT-{suffix}";
        var binder = new UserBinder(db);

        var wrong = await binder.BindAsync(dingTalkId, user.LoginName, "wrong");
        Assert.Equal(BindOutcome.WrongPassword, wrong);

        var outcome = await binder.BindAsync(dingTalkId, user.LoginName, "E2E-PWD");
        Assert.Equal(BindOutcome.Success, outcome);

        var row = await db.SysUserDingTalks.AsNoTracking()
            .FirstOrDefaultAsync(m => m.DingTalkUserId == dingTalkId);
        Assert.NotNull(row);
        Assert.Equal(user.UserId, row!.UserId);
        Assert.Equal("manual", row.MatchType);

        await transaction.RollbackAsync();
    }
}
