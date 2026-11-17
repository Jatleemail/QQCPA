using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace QQCPA.Services;

/// <summary>
/// 全量同步钉钉通讯录到 sys_user_dingtalk：拉通讯录 → 拉在职用户 → Match → 按计划落库。
/// 钉钉 API 异常不吞，直接抛给调用方（用户管理页负责弹错误提示）。
/// manual 行永不改/删；通讯录中消失的 auto 行删除（隐私裁定：不给已离职者留旧映射）。
/// </summary>
public class DingTalkSyncService
{
    private const string AutoMatchType = "auto";
    private const int DingTalkNameMaxLength = 50;
    private const int DingTalkDeptMaxLength = 200;

    private readonly SageLightDbContext _db;
    private readonly IDingTalkClient _dingtalk;

    public DingTalkSyncService(SageLightDbContext db, IDingTalkClient dingtalk)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        _dingtalk = dingtalk ?? throw new ArgumentNullException(nameof(dingtalk));
    }

    public async Task<DingTalkSyncResult> SyncAsync()
    {
        var contacts = await _dingtalk.GetContactsAsync().ConfigureAwait(false)
                       ?? new List<DingTalkContact>();

        // 安全闸：空通讯录几乎一定是权限/网络/钉钉侧故障，而不是「全员离职」。
        // 此时按全量快照继续落库会删光所有 auto 映射，必须在任何删除/写入之前中止。
        if (contacts.Count == 0)
            throw new InvalidOperationException(
                "拉取到的钉钉通讯录为空，已中止同步（不会删除任何映射）。" +
                "请检查钉钉应用权限/网络后重试。");

        // 在职口径与 DingTalkUserMatcher.IsActive 一致（排除终止 29 / 离职 0）。
        var activeRows = await _db.SysUsers.AsNoTracking()
            .Where(u => u.Status != 29 && u.Status != 0)
            .Select(u => new { u.UserId, u.Name })
            .ToListAsync()
            .ConfigureAwait(false);
        var activeUsers = activeRows
            .Select(u => (u.UserId, u.Name ?? string.Empty))
            .ToList();

        var existingMaps = await _db.SysUserDingTalks.AsNoTracking()
            .ToListAsync()
            .ConfigureAwait(false);

        var plan = DingTalkUserMatcher.Match(contacts, activeUsers, existingMaps);

        // 删除 + upsert 必须同事务：落库失败时把已执行的删除一并回滚，
        // 否则一次失败的同步会留下「旧映射已删、新映射没写」的空窗。
        await using var transaction = await _db.Database.BeginTransactionAsync().ConfigureAwait(false);

        // 先删消失的 auto 行（ExecuteDelete 独立于后续 SaveChanges，不受跟踪状态影响）。
        var autoDeleted = 0;
        if (plan.AutoMapIdsToDelete.Count > 0)
        {
            var ids = plan.AutoMapIdsToDelete;
            autoDeleted = await _db.SysUserDingTalks
                .Where(m => ids.Contains(m.DingTalkMapId))
                .ExecuteDeleteAsync()
                .ConfigureAwait(false);
        }

        var now = DateTime.Now;
        var bound = 0;
        var updated = 0;

        foreach (var entry in plan.ToUpsert)
        {
            var existing = existingMaps.FirstOrDefault(m =>
                string.Equals(m.MatchType, AutoMatchType, StringComparison.OrdinalIgnoreCase)
                && m.UserId == entry.UserId
                && string.Equals(m.DingTalkUserId, entry.DingTalkUserId, StringComparison.Ordinal));

            if (existing is not null)
            {
                // 同对 auto 行：只刷新快照，不新建；UNIQUE(UserID/DingTalkUserID) 保持一对一。
                var row = await _db.SysUserDingTalks
                    .FirstOrDefaultAsync(m => m.DingTalkMapId == existing.DingTalkMapId)
                    .ConfigureAwait(false);
                if (row is null) continue; // 理论不可达：AsNoTracking 快照后被并发删除

                row.DingTalkName = Truncate(entry.DingTalkName, DingTalkNameMaxLength);
                row.DingTalkDept = Truncate(entry.DingTalkDept, DingTalkDeptMaxLength);
                row.SyncTime = now;
                updated++;
            }
            else
            {
                _db.SysUserDingTalks.Add(new SysUserDingTalk
                {
                    UserId = entry.UserId,
                    DingTalkUserId = entry.DingTalkUserId,
                    DingTalkName = Truncate(entry.DingTalkName, DingTalkNameMaxLength),
                    DingTalkDept = Truncate(entry.DingTalkDept, DingTalkDeptMaxLength),
                    MatchType = AutoMatchType,
                    SyncTime = now,
                    CreateTime = now,
                });
                bound++;
            }
        }

        if (bound > 0 || updated > 0)
            await _db.SaveChangesAsync().ConfigureAwait(false);

        // 即使本轮只有删除（bound/updated 都 0），也必须提交，否则删除会随事务回滚。
        await transaction.CommitAsync().ConfigureAwait(false);

        return new DingTalkSyncResult(
            bound, updated, autoDeleted, plan.ManualPreserved, plan.Unmatched, plan.Conflicts);
    }

    private static string Truncate(string? value, int maxLength)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;
        return value.Length <= maxLength ? value : value.Substring(0, maxLength);
    }
}

/// <summary>
/// 一次同步的可展示结果。Bound=新建 auto 行，Updated=既有 auto 行刷新快照，
/// AutoDeleted=通讯录中消失被删的 auto 行，ManualPreserved=全部保留的手工绑定行。
/// Unmatched / Conflicts 为逐条文案，供结果弹窗逐行显示。
/// </summary>
public record DingTalkSyncResult(
    int Bound,
    int Updated,
    int AutoDeleted,
    int ManualPreserved,
    List<string> Unmatched,
    List<string> Conflicts);
