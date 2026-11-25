using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using QQCPA.Server.Data;
using QQCPA.Server.Data.Entities;

namespace QQCPA.Server.Services.Auth;

public enum BindOutcome
{
    Success,
    UserNotFound,
    WrongPassword,
    AccountDisabled,
    UserBoundToOtherDingTalk,
    DingTalkBoundToOtherUser,
}

/// <summary>
/// 首次绑定：钉钉身份已由免登确认，用户再验证一次系统账号密码，成功后写 manual 映射。
/// 任一侧已被占用时拒绝，不自动替换（由管理员解绑）。
/// </summary>
public sealed class UserBinder
{
    private readonly SageLightDbContext _db;

    public UserBinder(SageLightDbContext db) => _db = db ?? throw new ArgumentNullException(nameof(db));

    public static BindOutcome Evaluate(
        SysUser? user,
        string password,
        string dingTalkUserid,
        SysUserDingTalk? byUser,
        SysUserDingTalk? byDingTalk)
    {
        if (user is null) return BindOutcome.UserNotFound;
        if (!PasswordMatches(user, password)) return BindOutcome.WrongPassword;
        if (!LoginService.IsLoginAllowed(user.Status)) return BindOutcome.AccountDisabled;

        if (byUser is not null
            && !string.Equals(byUser.DingTalkUserId, dingTalkUserid, StringComparison.Ordinal))
        {
            return BindOutcome.UserBoundToOtherDingTalk;
        }

        if (byDingTalk is not null && byDingTalk.UserId != user.UserId)
            return BindOutcome.DingTalkBoundToOtherUser;

        return BindOutcome.Success;
    }

    public async Task<BindOutcome> BindAsync(string dingTalkUserid, string loginName, string password)
    {
        var user = await _db.SysUsers
            .FirstOrDefaultAsync(u => u.LoginName == loginName)
            .ConfigureAwait(false);

        SysUserDingTalk? byUser = null;
        SysUserDingTalk? byDingTalk = null;

        if (user is not null)
        {
            byUser = await _db.SysUserDingTalks
                .FirstOrDefaultAsync(m => m.UserId == user.UserId)
                .ConfigureAwait(false);

            byDingTalk = await _db.SysUserDingTalks
                .FirstOrDefaultAsync(m => m.DingTalkUserId == dingTalkUserid)
                .ConfigureAwait(false);
        }

        var outcome = Evaluate(user, password, dingTalkUserid, byUser, byDingTalk);
        if (outcome != BindOutcome.Success || user is null)
            return outcome;

        // 同一对已存在（manual 或 auto）时视为成功，不新建行。
        var existing = byUser ?? byDingTalk;
        if (existing is not null)
            return BindOutcome.Success;

        var now = DateTime.Now;
        _db.SysUserDingTalks.Add(new SysUserDingTalk
        {
            UserId = user.UserId,
            DingTalkUserId = dingTalkUserid,
            DingTalkName = user.Name,
            MatchType = "manual",
            SyncTime = now,
            CreateTime = now,
        });

        try
        {
            await _db.SaveChangesAsync().ConfigureAwait(false);
            return BindOutcome.Success;
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 })
        {
            // 并发绑定撞唯一索引：重读两侧，给出确定结果而不是 500。
            _db.ChangeTracker.Clear();

            var userNow = await _db.SysUserDingTalks.AsNoTracking()
                .FirstOrDefaultAsync(m => m.UserId == user.UserId).ConfigureAwait(false);
            var dingNow = await _db.SysUserDingTalks.AsNoTracking()
                .FirstOrDefaultAsync(m => m.DingTalkUserId == dingTalkUserid).ConfigureAwait(false);

            if (userNow is not null
                && !string.Equals(userNow.DingTalkUserId, dingTalkUserid, StringComparison.Ordinal))
            {
                return BindOutcome.UserBoundToOtherDingTalk;
            }

            if (dingNow is not null && dingNow.UserId != user.UserId)
                return BindOutcome.DingTalkBoundToOtherUser;

            return BindOutcome.Success;
        }
    }

    private static bool PasswordMatches(SysUser user, string password)
    {
        var stored = user.EncryptPassword ?? string.Empty;
        return stored == password || stored == MD5Helper.ComputeHash(password);
    }
}
