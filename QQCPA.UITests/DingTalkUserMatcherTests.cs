using System;
using System.Linq;
using QQCPA.Models;
using QQCPA.Services;
using Xunit;

namespace QQCPA.UITests;

/// <summary>
/// 钉钉姓名匹配纯逻辑直测：全程内存数据，无 DB、无网络。
/// 覆盖在职判定、唯一同名绑定、双向同名歧义、manual/auto 映射生命周期与换绑冲突。
/// </summary>
public class DingTalkUserMatcherTests
{
    private static SysUserDingTalk Map(
        int mapId, int userId, string dingTalkUserId,
        string matchType = "auto", string dingTalkName = "")
        => new()
        {
            DingTalkMapId = mapId,
            UserId = userId,
            DingTalkUserId = dingTalkUserId,
            DingTalkName = dingTalkName,
            DingTalkDept = "",
            MatchType = matchType,
            SyncTime = new DateTime(2026, 1, 1),
            CreateTime = new DateTime(2026, 1, 1),
        };

    [Fact(DisplayName = "TC-DTM-01 IsActive：27/28 在职，0/29 不在职")]
    public void IsActive_LegacyAndUiStatusCodes()
    {
        Assert.True(DingTalkUserMatcher.IsActive(27));
        Assert.True(DingTalkUserMatcher.IsActive(28));
        Assert.False(DingTalkUserMatcher.IsActive(0));
        Assert.False(DingTalkUserMatcher.IsActive(29));
    }

    [Fact(DisplayName = "TC-DTM-02 唯一同名（两侧空白裁剪）→ 一条 auto upsert")]
    public void Match_UniqueName_Binds()
    {
        var plan = DingTalkUserMatcher.Match(
            new[] { new DingTalkContact("u1", " 张三 ", "研发部,前端组") },
            new[] { (1, "张三 ") },
            Array.Empty<SysUserDingTalk>());

        var entry = Assert.Single(plan.ToUpsert);
        Assert.Equal((1, "u1", "张三", "研发部,前端组"), entry);
        Assert.Empty(plan.AutoMapIdsToDelete);
        Assert.Empty(plan.Conflicts);
        Assert.Empty(plan.Unmatched);
        Assert.Equal(0, plan.ManualPreserved);
    }

    [Fact(DisplayName = "TC-DTM-03 本系统同名多人 → 跳过并列入未匹配")]
    public void Match_SysUserSideDuplicateNames_SkipsAndLists()
    {
        var plan = DingTalkUserMatcher.Match(
            new[] { new DingTalkContact("u1", "张三", "研发部") },
            new[] { (1, "张三"), (2, "张三") },
            Array.Empty<SysUserDingTalk>());

        Assert.Empty(plan.ToUpsert);
        var msg = Assert.Single(plan.Unmatched);
        Assert.Contains("在本系统同名多人", msg);
        Assert.Contains("张三", msg);
        Assert.Contains("u1", msg);
        Assert.Empty(plan.Conflicts);
    }

    [Fact(DisplayName = "TC-DTM-04 钉钉侧同名多人 → 跳过（反向歧义），不绑定")]
    public void Match_DingTalkSideDuplicateNames_Skips()
    {
        var plan = DingTalkUserMatcher.Match(
            new[]
            {
                new DingTalkContact("u1", "张三", "研发部"),
                new DingTalkContact("u2", "张三", "市场部"),
            },
            new[] { (1, "张三") },
            Array.Empty<SysUserDingTalk>());

        Assert.Empty(plan.ToUpsert);
        Assert.Equal(2, plan.Unmatched.Count);
        Assert.All(plan.Unmatched, m => Assert.Contains("同名多人", m));
        Assert.Contains(plan.Unmatched, m => m.Contains("张三") && m.Contains("u1"));
        Assert.Contains(plan.Unmatched, m => m.Contains("张三") && m.Contains("u2"));
        Assert.Empty(plan.Conflicts);
    }

    [Fact(DisplayName = "TC-DTM-05 已存在同对 manual 行 → 保留计数，不覆盖")]
    public void Match_ExistingManualRowSamePair_PreservedCounted_NotOverwritten()
    {
        var plan = DingTalkUserMatcher.Match(
            new[] { new DingTalkContact("u1", "张三", "研发部") },
            new[] { (1, "张三") },
            new[] { Map(5, 1, "u1", "manual", "手工张三") });

        Assert.Empty(plan.ToUpsert);
        Assert.Empty(plan.AutoMapIdsToDelete);
        Assert.Empty(plan.Conflicts);
        Assert.Equal(1, plan.ManualPreserved);
    }

    [Fact(DisplayName = "TC-DTM-06 manual 行占用同一 UserID（旧钉钉 ID）→ 冲突、不自动改绑")]
    public void Match_ManualRowSameUserIdDifferentDingTalkId_ConflictPreserved()
    {
        var plan = DingTalkUserMatcher.Match(
            new[] { new DingTalkContact("new-id", "张三", "研发部") },
            new[] { (1, "张三") },
            new[] { Map(6, 1, "old-id", "manual", "张三") });

        Assert.Empty(plan.ToUpsert);
        Assert.Equal(1, plan.ManualPreserved);
        var msg = Assert.Single(plan.Conflicts);
        Assert.Contains("已手工绑定", msg);
        Assert.Contains("冲突", msg);
        Assert.Contains("张三", msg);
        Assert.Contains("old-id", msg);
        Assert.Contains("new-id", msg);
    }

    [Fact(DisplayName = "TC-DTM-07 manual 行占用同一 DingTalkUserID（别的系统用户）→ 冲突、不自动改绑")]
    public void Match_ManualRowSameDingTalkUserIdDifferentUser_ConflictPreserved()
    {
        var plan = DingTalkUserMatcher.Match(
            new[] { new DingTalkContact("u1", "张三", "研发部") },
            new[] { (1, "张三") },
            new[] { Map(7, 2, "u1", "manual", "李四") });

        Assert.Empty(plan.ToUpsert);
        Assert.Equal(1, plan.ManualPreserved);
        var msg = Assert.Single(plan.Conflicts);
        Assert.Contains("已手工绑定", msg);
        Assert.Contains("冲突", msg);
        Assert.Contains("u1", msg);
    }

    [Fact(DisplayName = "TC-DTM-08 已存在同对 auto 行 → 进入 upsert 更新快照")]
    public void Match_ExistingAutoRowSamePair_AppearsInToUpsert()
    {
        var plan = DingTalkUserMatcher.Match(
            new[] { new DingTalkContact("u1", "张三", "研发部,前端组") },
            new[] { (1, "张三") },
            new[] { Map(9, 1, "u1", "auto", "旧名") });

        var entry = Assert.Single(plan.ToUpsert);
        Assert.Equal((1, "u1", "张三", "研发部,前端组"), entry);
        Assert.Empty(plan.AutoMapIdsToDelete);
        Assert.Empty(plan.Conflicts);
        Assert.Equal(0, plan.ManualPreserved);
    }

    [Fact(DisplayName = "TC-DTM-09 用户已 auto 绑定旧钉钉 ID，现唯一同名新 ID → 冲突、不自动改绑")]
    public void Match_UserAutoBoundToOtherDingTalkId_ConflictNoRebind()
    {
        var plan = DingTalkUserMatcher.Match(
            new[] { new DingTalkContact("new-id", "张三", "研发部") },
            new[] { (1, "张三") },
            new[] { Map(10, 1, "old-id", "auto", "张三") });

        Assert.Empty(plan.ToUpsert);
        // 旧钉钉 ID 已不在通讯录 → auto 行仍按全量同步规则删除（但不改绑到新 ID）
        Assert.Equal(new[] { 10 }, plan.AutoMapIdsToDelete);
        var msg = Assert.Single(plan.Conflicts);
        Assert.Contains("冲突", msg);
        Assert.Contains("张三", msg);
        Assert.Contains("old-id", msg);
        Assert.Contains("new-id", msg);
    }

    [Fact(DisplayName = "TC-DTM-10 通讯录里消失的 auto 行 → 删除；manual 行永不删除")]
    public void Match_AutoRowDingTalkUserVanished_Deleted()
    {
        var plan = DingTalkUserMatcher.Match(
            Array.Empty<DingTalkContact>(),
            new[] { (1, "张三") },
            new[]
            {
                Map(11, 1, "gone-auto", "auto", "张三"),
                Map(12, 2, "gone-manual", "manual", "李四"),
            });

        Assert.Equal(new[] { 11 }, plan.AutoMapIdsToDelete);
        Assert.Equal(1, plan.ManualPreserved);
        Assert.Empty(plan.ToUpsert);
        Assert.Empty(plan.Conflicts);
        Assert.Empty(plan.Unmatched);
    }

    [Fact(DisplayName = "TC-DTM-11 钉钉用户在本系统无同名 → 列入未匹配")]
    public void Match_DingTalkUserWithNoSysUserMatch_Unmatched()
    {
        var plan = DingTalkUserMatcher.Match(
            new[] { new DingTalkContact("u9", "王五", "市场部") },
            new[] { (1, "张三") },
            Array.Empty<SysUserDingTalk>());

        Assert.Empty(plan.ToUpsert);
        var msg = Assert.Single(plan.Unmatched);
        Assert.Contains("在本系统无同名", msg);
        Assert.Contains("王五", msg);
        Assert.Contains("u9", msg);
    }
}
