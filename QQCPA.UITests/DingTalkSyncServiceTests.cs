using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Models;
using QQCPA.Services;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>
/// 钉钉通讯录同步落库直测：BackendSession 真库 + fake IDingTalkClient，全程不触网。
/// 覆盖新建 auto 绑定、同数据幂等刷新（Bound/Updated）、全量同步删除消失的 auto 行、
/// manual 行保留，以及终止/离职用户不参与匹配。
/// 每个用例用 "dt-test-{guid}" 前缀隔离行，finally 按前缀清理。
/// </summary>
[Collection("QQCPA Backend")]
public class DingTalkSyncServiceTests
{
    private readonly ITestOutputHelper _out;
    private readonly string _prefix = "dt-test-" + Guid.NewGuid().ToString("N");

    public DingTalkSyncServiceTests(ITestOutputHelper output) => _out = output;

    /// <summary>假的钉钉代理：只服务通讯录，机器人发送恒成功（本类不涉及）。</summary>
    private sealed class FakeDingTalkClient : IDingTalkClient
    {
        public List<DingTalkContact> Contacts { get; set; } = new();

        public Task<List<DingTalkContact>> GetContactsAsync() => Task.FromResult(Contacts);

        public Task<(bool Ok, string? Error)> SendRobotMessageAsync(
            IReadOnlyList<string> userIds, string content, string? title) => Task.FromResult((true, (string?)null));
    }

    [Fact(DisplayName = "TC-DTS-01 唯一同名在职用户 → 绑定两行；同数据再同步 Bound=0 Updated=2")]
    public async Task SyncAsync_UniqueActiveUsers_BindsThenIdempotentlyUpdates()
    {
        BackendSession.LoginAsTestUser();
        var snapshot = SnapshotMappings();

        try
        {
            var users = PickUniqueActiveUsersWithoutMapping(2);
            Assert.Equal(2, users.Count);

            var contacts = new List<DingTalkContact>
            {
                new(_prefix + "-1", users[0].Name, "研发部/测试组"),
                new(_prefix + "-2", users[1].Name, "市场部"),
            };
            var client = new FakeDingTalkClient { Contacts = contacts };

            DingTalkSyncResult first;
            using (var db = new SageLightDbContext())
                first = await new DingTalkSyncService(db, client).SyncAsync();

            _out.WriteLine($"首次: Bound={first.Bound} Updated={first.Updated} " +
                           $"AutoDeleted={first.AutoDeleted} ManualPreserved={first.ManualPreserved}");
            Assert.Equal(2, first.Bound);
            Assert.Equal(0, first.Updated);
            Assert.Equal(snapshot.Count(IsAuto), first.AutoDeleted);
            Assert.Empty(first.Unmatched);
            Assert.Empty(first.Conflicts);

            using (var db = new SageLightDbContext())
            {
                var rows = db.SysUserDingTalks.AsNoTracking()
                    .Where(m => m.DingTalkUserId.StartsWith(_prefix))
                    .OrderBy(m => m.UserId)
                    .ToList();
                Assert.Equal(2, rows.Count);
                Assert.All(rows, r => Assert.Equal("auto", r.MatchType));
                Assert.All(rows, r => Assert.True(r.DingTalkMapId > 0, "自增主键未回填"));
                Assert.Contains(rows, r => r.UserId == users[0].UserId
                                           && r.DingTalkName == users[0].Name
                                           && r.DingTalkDept == "研发部/测试组");
                Assert.Contains(rows, r => r.UserId == users[1].UserId
                                           && r.DingTalkName == users[1].Name
                                           && r.DingTalkDept == "市场部");
            }

            // 同数据重复同步：不新增行，只刷新快照（幂等）。
            DingTalkSyncResult second;
            using (var db = new SageLightDbContext())
                second = await new DingTalkSyncService(db, client).SyncAsync();

            _out.WriteLine($"二次: Bound={second.Bound} Updated={second.Updated}");
            Assert.Equal(0, second.Bound);
            Assert.Equal(2, second.Updated);
            Assert.Equal(0, second.AutoDeleted); // 真实 auto 行已在首次同步删除，本次只剩测试两行

            using (var db = new SageLightDbContext())
                Assert.Equal(2, db.SysUserDingTalks.AsNoTracking()
                    .Count(m => m.DingTalkUserId.StartsWith(_prefix)));
        }
        finally
        {
            RestoreSnapshot(snapshot);
        }
    }

    [Fact(DisplayName = "TC-DTS-02 空通讯录 → 抛错中止，既有 auto 行一行都不删")]
    public async Task SyncAsync_EmptyContacts_AbortsWithoutDeleting()
    {
        BackendSession.LoginAsTestUser();
        var snapshot = SnapshotMappings();

        try
        {
            var users = PickUniqueActiveUsersWithoutMapping(2);
            Assert.Equal(2, users.Count);

            // 直接种两行 auto 映射（不跑一次全量同步，避免它按设计删掉真实 auto 行干扰断言）。
            var stamp = new DateTime(2026, 11, 17, 8, 0, 0);
            using (var db = new SageLightDbContext())
            {
                db.SysUserDingTalks.Add(new SysUserDingTalk
                {
                    UserId = users[0].UserId,
                    DingTalkUserId = _prefix + "-1",
                    DingTalkName = users[0].Name,
                    DingTalkDept = "研发部",
                    MatchType = "auto",
                    SyncTime = stamp,
                    CreateTime = stamp,
                });
                db.SysUserDingTalks.Add(new SysUserDingTalk
                {
                    UserId = users[1].UserId,
                    DingTalkUserId = _prefix + "-2",
                    DingTalkName = users[1].Name,
                    DingTalkDept = "市场部",
                    MatchType = "auto",
                    SyncTime = stamp,
                    CreateTime = stamp,
                });
                db.SaveChanges();
            }

            // 空通讯录几乎一定是权限/网络/钉钉侧故障：必须抛错中止，绝不能当成「全员离职」删映射。
            var empty = new FakeDingTalkClient { Contacts = new List<DingTalkContact>() };
            using (var db = new SageLightDbContext())
            {
                var ex = await Assert.ThrowsAsync<InvalidOperationException>(
                    () => new DingTalkSyncService(db, empty).SyncAsync());
                _out.WriteLine($"空通讯录中止: {ex.Message}");
                Assert.Contains("通讯录为空", ex.Message);
            }

            using (var db = new SageLightDbContext())
            {
                // 本用例刚种下的两行与快照里的真实 auto 行都必须原封不动。
                Assert.Equal(2, db.SysUserDingTalks.AsNoTracking()
                    .Count(m => m.DingTalkUserId.StartsWith(_prefix)));
                Assert.Equal(snapshot.Count(IsAuto) + 2,
                    db.SysUserDingTalks.AsNoTracking().ToList().Count(IsAuto));
            }
        }
        finally
        {
            RestoreSnapshot(snapshot);
        }
    }

    [Fact(DisplayName = "TC-DTS-03 手插 manual 行 → 非空同步后保留，ManualPreserved 增 1")]
    public async Task SyncAsync_NonEmptyContacts_ManualRowSurvives()
    {
        BackendSession.LoginAsTestUser();
        var snapshot = SnapshotMappings();
        var preManual = snapshot.Count(IsManual);
        var preAuto = snapshot.Count(IsAuto);

        try
        {
            var userId = PickUniqueActiveUsersWithoutMapping(1).Single().UserId;
            var stamp = new DateTime(2026, 11, 17, 8, 0, 0);

            using (var db = new SageLightDbContext())
            {
                db.SysUserDingTalks.Add(new SysUserDingTalk
                {
                    UserId = userId,
                    DingTalkUserId = _prefix + "-manual",
                    DingTalkName = "手工绑定钉钉",
                    DingTalkDept = "财务部",
                    MatchType = "manual",
                    SyncTime = stamp,
                    CreateTime = stamp
                });
                db.SaveChanges();
            }

            // 空通讯录现在会中止（TC-DTS-02）；用一个必定未匹配的联系人保持"全量同步"语义，
            // 验证 manual 行仍不被删除。
            var syncContacts = new FakeDingTalkClient
            {
                Contacts = new List<DingTalkContact>
                {
                    new(_prefix + "-unmatched", "不存在的同步测试用户" + Guid.NewGuid().ToString("N")[..8], "其他部门")
                }
            };
            DingTalkSyncResult result;
            using (var db = new SageLightDbContext())
                result = await new DingTalkSyncService(db, syncContacts).SyncAsync();

            _out.WriteLine($"manual: Preserved={result.ManualPreserved} AutoDeleted={result.AutoDeleted}");
            // 增量断言：库里有其它 manual/auto 行时也不会永久失败。
            Assert.Equal(preManual + 1, result.ManualPreserved);
            Assert.Equal(preAuto, result.AutoDeleted);

            using (var db = new SageLightDbContext())
            {
                var row = db.SysUserDingTalks.AsNoTracking()
                    .Single(m => m.DingTalkUserId == _prefix + "-manual");
                Assert.Equal("manual", row.MatchType);
                Assert.Equal("手工绑定钉钉", row.DingTalkName);
                Assert.Equal("财务部", row.DingTalkDept);
                Assert.Equal(stamp, row.SyncTime);
                Assert.Equal(stamp, row.CreateTime);
            }
        }
        finally
        {
            RestoreSnapshot(snapshot);
        }
    }

    [Theory(DisplayName = "TC-DTS-04 终止/离职用户（Status 29/0）不参与匹配，即使同名也不绑定")]
    [InlineData((short)29)]
    [InlineData((short)0)]
    public async Task SyncAsync_TerminatedUser_NotMatchedOrBound(short status)
    {
        BackendSession.LoginAsTestUser();
        var snapshot = SnapshotMappings();

        var tempUserId = 0;
        try
        {
            var tempName = "离职同步测试" + Guid.NewGuid().ToString("N")[..8];

            using (var db = new SageLightDbContext())
            {
                var temp = new SysUser
                {
                    UserGuid = Guid.NewGuid().ToString("N"),
                    LoginName = _prefix + "-user",
                    Name = tempName,
                    Sex = "男",
                    Status = status,
                    EncryptPassword = "test",
                };
                db.SysUsers.Add(temp);
                db.SaveChanges();
                tempUserId = temp.UserId;
                _out.WriteLine($"临时 Sys_User UserID={tempUserId}, Status={status}, Name={tempName}");
            }

            var contact = new DingTalkContact(_prefix + "-1", tempName, "离职部门");
            var client = new FakeDingTalkClient { Contacts = new List<DingTalkContact> { contact } };

            DingTalkSyncResult result;
            using (var db = new SageLightDbContext())
                result = await new DingTalkSyncService(db, client).SyncAsync();

            _out.WriteLine($"Unmatched={string.Join(" | ", result.Unmatched)}");
            Assert.Equal(0, result.Bound);
            Assert.Equal(0, result.Updated);
            Assert.Equal(snapshot.Count(IsAuto), result.AutoDeleted); // 本次通讯录只有临时用户一条
            Assert.Contains(result.Unmatched, m => m.Contains(tempName));

            using (var db = new SageLightDbContext())
            {
                Assert.Equal(0, db.SysUserDingTalks.AsNoTracking()
                    .Count(m => m.UserId == tempUserId));
                Assert.Equal(0, db.SysUserDingTalks.AsNoTracking()
                    .Count(m => m.DingTalkUserId == _prefix + "-1"));
            }
        }
        finally
        {
            RestoreSnapshot(snapshot);
            if (tempUserId != 0)
            {
                try
                {
                    using var db = new SageLightDbContext();
                    db.SysUsers.Where(u => u.UserId == tempUserId).ExecuteDelete();
                }
                catch (Exception ex)
                {
                    _out.WriteLine($"清理临时 Sys_User 失败: {ex.Message}");
                }
            }
        }
    }

    [Fact(DisplayName = "TC-DTS-05 upsert 撞 UNIQUE → 事务回滚，已删除的 auto 行恢复")]
    public async Task SyncAsync_SaveFails_RollsBackDeletes()
    {
        BackendSession.LoginAsTestUser();
        var snapshot = SnapshotMappings();
        var preAuto = snapshot.Count(IsAuto);

        try
        {
            var users = PickUniqueActiveUsersWithoutMapping(3);
            Assert.Equal(3, users.Count);

            var stamp = new DateTime(2026, 11, 17, 8, 0, 0);

            // 预置 user0 的 auto 行；本次通讯录不含它 → 计划删除。
            // 若删除与 upsert 不同事务，落库失败后这一行（以及快照里的真实 auto 行）会永久丢失。
            using (var db = new SageLightDbContext())
            {
                db.SysUserDingTalks.Add(new SysUserDingTalk
                {
                    UserId = users[0].UserId,
                    DingTalkUserId = _prefix + "-old",
                    DingTalkName = users[0].Name,
                    DingTalkDept = "旧部门",
                    MatchType = "auto",
                    SyncTime = stamp,
                    CreateTime = stamp,
                });
                db.SaveChanges();
            }

            // 两条不同姓名（各自唯一命中 user1/user2）共用同一钉钉 userid：
            // matcher 会允许两条都进 upsert，两次 INSERT 在
            // UQ_sys_user_dingtalk_DingTalkUserID 上失败 —— 制造真实的落库失败。
            var sharedId = _prefix + "-dup";
            var client = new FakeDingTalkClient
            {
                Contacts = new List<DingTalkContact>
                {
                    new(sharedId, users[1].Name, "部门A"),
                    new(sharedId, users[2].Name, "部门B"),
                }
            };

            using (var db = new SageLightDbContext())
            {
                var ex = await Assert.ThrowsAnyAsync<Exception>(
                    () => new DingTalkSyncService(db, client).SyncAsync());
                _out.WriteLine($"预期落库失败（{ex.GetType().Name}）: {ex}");
                Assert.Contains("UNIQUE", ex.ToString(), StringComparison.OrdinalIgnoreCase);
            }

            using (var db = new SageLightDbContext())
            {
                var rows = db.SysUserDingTalks.AsNoTracking().ToList();
                Assert.Contains(rows, m =>
                    string.Equals(m.DingTalkUserId, _prefix + "-old", StringComparison.Ordinal));
                Assert.Equal(preAuto + 1, rows.Count(IsAuto)); // 删除被回滚，真实 auto 行也都在
            }
        }
        finally
        {
            RestoreSnapshot(snapshot);
        }
    }

    /// <summary>
    /// 选 n 个「在职 + 姓名在本系统唯一 + 尚无钉钉映射」的真实用户，
    /// 与 SyncAsync 的 activeUsers 口径一致，避免同名歧义与 UNIQUE(UserID) 撞行。
    /// </summary>
    private static List<(int UserId, string Name)> PickUniqueActiveUsersWithoutMapping(int count)
    {
        using var db = new SageLightDbContext();
        var active = db.SysUsers.AsNoTracking()
            .Where(u => u.Status != 29 && u.Status != 0)
            .Where(u => !db.SysUserDingTalks.Any(m => m.UserId == u.UserId))
            .Select(u => new { u.UserId, u.Name })
            .ToList();

        return active
            .Where(u => !string.IsNullOrWhiteSpace(u.Name))
            .GroupBy(u => u.Name.Trim(), StringComparer.Ordinal)
            .Where(g => g.Count() == 1)
            .Take(count)
            .Select(g => (g.Single().UserId, g.Key))
            .ToList();
    }

    private static bool IsAuto(SysUserDingTalk map)
        => string.Equals(map.MatchType, "auto", StringComparison.OrdinalIgnoreCase);

    private static bool IsManual(SysUserDingTalk map)
        => string.Equals(map.MatchType, "manual", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// 每次 SyncAsync 都把传入通讯录当作「全量快照」：任何既有 auto 行只要不在本次伪造的
    /// dt-test- 通讯录里，就按设计被删除（manual 行不动）。为不把 dev 库里真实的 auto
    /// 映射当测试燃料，用例开始时快照全表，finally 再按 (UserID, DingTalkUserID) 还原被删行。
    /// 还原会丢失原自增 DingTalkMapID——该列无外键引用，是唯一损失。
    /// </summary>
    private static List<SysUserDingTalk> SnapshotMappings()
    {
        using var db = new SageLightDbContext();
        return db.SysUserDingTalks.AsNoTracking().ToList();
    }

    /// <summary>
    /// 先清掉本用例自己的 dt-test- 行，再把快照里已被全量同步删除的真实行补回。
    /// 若某个 (UserID/DingTalkUserID) 已被其它行占用则跳过，避免撞唯一约束。
    /// </summary>
    private void RestoreSnapshot(IReadOnlyList<SysUserDingTalk> snapshot)
    {
        CleanupByPrefix();
        if (snapshot.Count == 0) return;

        try
        {
            using var db = new SageLightDbContext();
            var existing = db.SysUserDingTalks.AsNoTracking()
                .Select(m => new { m.UserId, m.DingTalkUserId })
                .ToList();

            var missing = snapshot
                .Where(s => !existing.Any(e =>
                    e.UserId == s.UserId
                    || string.Equals(e.DingTalkUserId, s.DingTalkUserId, StringComparison.Ordinal)))
                .ToList();

            foreach (var s in missing)
            {
                db.SysUserDingTalks.Add(new SysUserDingTalk
                {
                    UserId = s.UserId,
                    DingTalkUserId = s.DingTalkUserId,
                    DingTalkName = s.DingTalkName,
                    DingTalkDept = s.DingTalkDept,
                    MatchType = s.MatchType,
                    SyncTime = s.SyncTime,
                    CreateTime = s.CreateTime,
                });
            }

            if (missing.Count > 0)
            {
                db.SaveChanges();
                _out.WriteLine($"已还原 {missing.Count} 行测试期间被全量同步删除的真实映射");
            }
        }
        catch (Exception ex)
        {
            _out.WriteLine($"还原映射行失败: {ex.Message}");
        }
    }

    /// <summary>按本用例唯一前缀清掉映射行，保证表里不留测试残留。</summary>
    private void CleanupByPrefix()
    {
        try
        {
            using var db = new SageLightDbContext();
            db.SysUserDingTalks.Where(m => m.DingTalkUserId.StartsWith(_prefix))
                .ExecuteDelete();
        }
        catch (Exception ex)
        {
            _out.WriteLine($"清理映射行失败: {ex.Message}");
        }
    }
}
