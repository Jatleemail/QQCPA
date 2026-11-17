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
            IReadOnlyList<string> userIds, string content) => Task.FromResult((true, (string?)null));
    }

    [Fact(DisplayName = "TC-DTS-01 唯一同名在职用户 → 绑定两行；同数据再同步 Bound=0 Updated=2")]
    public async Task SyncAsync_UniqueActiveUsers_BindsThenIdempotentlyUpdates()
    {
        BackendSession.LoginAsTestUser();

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

            using (var db = new SageLightDbContext())
                Assert.Equal(2, db.SysUserDingTalks.AsNoTracking()
                    .Count(m => m.DingTalkUserId.StartsWith(_prefix)));
        }
        finally
        {
            CleanupByPrefix();
        }
    }

    [Fact(DisplayName = "TC-DTS-02 通讯录变空 → 既有 auto 行被删，无测试残留")]
    public async Task SyncAsync_EmptyContacts_DeletesVanishedAutoRows()
    {
        BackendSession.LoginAsTestUser();

        try
        {
            var users = PickUniqueActiveUsersWithoutMapping(2);
            Assert.Equal(2, users.Count);

            var populated = new FakeDingTalkClient
            {
                Contacts = new List<DingTalkContact>
                {
                    new(_prefix + "-1", users[0].Name, "研发部"),
                    new(_prefix + "-2", users[1].Name, "市场部"),
                }
            };

            using (var db = new SageLightDbContext())
            {
                var seeded = await new DingTalkSyncService(db, populated).SyncAsync();
                Assert.Equal(2, seeded.Bound);
            }

            var empty = new FakeDingTalkClient { Contacts = new List<DingTalkContact>() };
            DingTalkSyncResult result;
            using (var db = new SageLightDbContext())
                result = await new DingTalkSyncService(db, empty).SyncAsync();

            _out.WriteLine($"空通讯录: AutoDeleted={result.AutoDeleted} Bound={result.Bound}");
            Assert.Equal(2, result.AutoDeleted);
            Assert.Equal(0, result.Bound);
            Assert.Equal(0, result.Updated);

            using (var db = new SageLightDbContext())
                Assert.Equal(0, db.SysUserDingTalks.AsNoTracking()
                    .Count(m => m.DingTalkUserId.StartsWith(_prefix)));
        }
        finally
        {
            CleanupByPrefix();
        }
    }

    [Fact(DisplayName = "TC-DTS-03 手插 manual 行 → 空通讯录同步后保留，ManualPreserved=1")]
    public async Task SyncAsync_EmptyContacts_ManualRowSurvives()
    {
        BackendSession.LoginAsTestUser();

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

            var empty = new FakeDingTalkClient { Contacts = new List<DingTalkContact>() };
            DingTalkSyncResult result;
            using (var db = new SageLightDbContext())
                result = await new DingTalkSyncService(db, empty).SyncAsync();

            _out.WriteLine($"manual: Preserved={result.ManualPreserved} AutoDeleted={result.AutoDeleted}");
            Assert.Equal(1, result.ManualPreserved);
            Assert.Equal(0, result.AutoDeleted);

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
            CleanupByPrefix();
        }
    }

    [Theory(DisplayName = "TC-DTS-04 终止/离职用户（Status 29/0）不参与匹配，即使同名也不绑定")]
    [InlineData((short)29)]
    [InlineData((short)0)]
    public async Task SyncAsync_TerminatedUser_NotMatchedOrBound(short status)
    {
        BackendSession.LoginAsTestUser();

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
            CleanupByPrefix();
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
