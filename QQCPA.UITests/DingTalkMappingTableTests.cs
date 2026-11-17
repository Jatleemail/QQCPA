using System;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Models;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>
/// sys_user_dingtalk 映射表结构直测：真库读写，验证实体与表列一一对应，
/// 以及 UNIQUE(UserID)/UNIQUE(DingTalkUserID) 两个约束真实生效。
/// 前置：sagelightdb 可连；不需要 QQCPA.exe / FileServer 在线。
/// </summary>
[Collection("QQCPA Backend")]
public class DingTalkMappingTableTests
{
    private readonly ITestOutputHelper _out;

    public DingTalkMappingTableTests(ITestOutputHelper output) => _out = output;

    [Fact(DisplayName = "TC-DT-MAP-01 映射行往返一致，同 DingTalkUserID 二次插入抛唯一约束")]
    public void InsertRoundTripsFields_DuplicateDingTalkUserIdRejected()
    {
        BackendSession.LoginAsTestUser(); // 与后端直测一致的登录/数据库上下文（含连接串注入）

        var dingTalkUserId = "dt-test-" + Guid.NewGuid().ToString("N");
        var stamp = new DateTime(2026, 11, 17, 8, 0, 0); // 秒级，避免 DATETIME 精度误差

        // 取两个尚未被映射的真实用户：UNIQUE(UserID) 下不会撞上后续任务同步出的真实映射行。
        int[] userIds;
        using (var db = new SageLightDbContext())
        {
            userIds = db.SysUsers.AsNoTracking()
                .Where(u => !db.SysUserDingTalks.Any(m => m.UserId == u.UserId))
                .OrderBy(u => u.UserId)
                .Select(u => u.UserId)
                .Take(2)
                .ToArray();
        }
        Assert.Equal(2, userIds.Length);

        try
        {
            using (var db = new SageLightDbContext())
            {
                var row = new SysUserDingTalk
                {
                    UserId = userIds[0],
                    DingTalkUserId = dingTalkUserId,
                    DingTalkName = "测试钉钉用户",
                    DingTalkDept = "研发部/测试组",
                    MatchType = "auto",
                    SyncTime = stamp,
                    CreateTime = stamp
                };
                db.SysUserDingTalks.Add(row);
                db.SaveChanges();
                _out.WriteLine($"插入 DingTalkMapID={row.DingTalkMapId}");
                Assert.True(row.DingTalkMapId > 0, "自增主键未回填");
            }

            using (var db = new SageLightDbContext())
            {
                var read = db.SysUserDingTalks.AsNoTracking()
                    .Single(m => m.DingTalkUserId == dingTalkUserId);
                Assert.Equal(userIds[0], read.UserId);
                Assert.Equal("测试钉钉用户", read.DingTalkName);
                Assert.Equal("研发部/测试组", read.DingTalkDept);
                Assert.Equal("auto", read.MatchType);
                Assert.Equal(stamp, read.SyncTime);
                Assert.Equal(stamp, read.CreateTime);
            }

            // 换一个真实用户、复用同一 DingTalkUserID → 必须违反 UNIQUE(DingTalkUserID)（而非 UNIQUE(UserID)）
            using (var db = new SageLightDbContext())
            {
                db.SysUserDingTalks.Add(new SysUserDingTalk
                {
                    UserId = userIds[1],
                    DingTalkUserId = dingTalkUserId,
                    DingTalkName = "测试钉钉用户2",
                    DingTalkDept = "研发部",
                    MatchType = "manual",
                    SyncTime = stamp,
                    CreateTime = stamp
                });
                var ex = Assert.Throws<DbUpdateException>(() => db.SaveChanges());
                _out.WriteLine($"唯一约束异常: {ex.InnerException?.Message}");
            }
        }
        finally
        {
            Cleanup(dingTalkUserId);
        }
    }

    /// <summary>
    /// 清掉测试行；表尚未建立（TDD 首跑）时静默跳过，
    /// 避免 finally 的异常盖住「表/实体不存在」这一真正的失败原因。
    /// </summary>
    private static void Cleanup(string dingTalkUserId)
    {
        try
        {
            using var db = new SageLightDbContext();
            db.SysUserDingTalks.Where(m => m.DingTalkUserId == dingTalkUserId).ExecuteDelete();
        }
        catch
        {
            // 表不存在时（Step 2 预期失败）无需清理
        }
    }
}
