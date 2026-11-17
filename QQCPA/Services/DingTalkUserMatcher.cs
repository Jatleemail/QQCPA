using System;
using System.Collections.Generic;
using System.Linq;
using QQCPA.Models;

namespace QQCPA.Services;

/// <summary>
/// 钉钉通讯录 ↔ sys_user 的纯匹配逻辑：无 DB、无网络，只产出同步计划。
/// 规则见设计文档 §同步流程 / §映射表生命周期：
/// 唯一同名才自动绑定；任一侧同名多人一律跳过不猜；manual 行永不覆盖/删除；
/// auto 行随全量通讯录同步，通讯录里消失的钉钉 userid 对应 auto 行删除。
/// </summary>
public static class DingTalkUserMatcher
{
    private const string AutoMatchType = "auto";
    private const string ManualMatchType = "manual";

    /// <summary>"在职"定义（用户确认）：排除 29（终止）与 0（离职），27（潜在）等其余状态都算在职。</summary>
    public static bool IsActive(short status) => status != 29 && status != 0;

    public static DingTalkSyncPlan Match(
        IReadOnlyList<DingTalkContact> contacts,
        IReadOnlyList<(int UserId, string Name)> activeUsers,
        IReadOnlyList<SysUserDingTalk> existingMaps)
    {
        contacts ??= Array.Empty<DingTalkContact>();
        activeUsers ??= Array.Empty<(int UserId, string Name)>();
        existingMaps ??= Array.Empty<SysUserDingTalk>();

        var toUpsert = new List<(int UserId, string DingTalkUserId, string DingTalkName, string DingTalkDept)>();
        var upsertKeys = new HashSet<(int UserId, string DingTalkUserId)>();
        var autoMapIdsToDelete = new List<int>();
        var conflicts = new List<string>();
        var unmatched = new List<string>();

        var usersByName = activeUsers
            .GroupBy(u => NormalizeName(u.Name), StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);

        var contactsByName = contacts
            .GroupBy(c => NormalizeName(c.Name), StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);

        var contactDingTalkIds = new HashSet<string>(
            contacts.Select(c => c.DingTalkUserId), StringComparer.Ordinal);

        // 全量通讯录是 auto 行的权威来源：钉钉 userid 消失 → 删除该 auto 行。
        // manual 行永不由同步删除（无论其钉钉 userid 是否还在通讯录里）。
        foreach (var map in existingMaps)
        {
            if (IsMatchType(map, AutoMatchType)
                && !contactDingTalkIds.Contains(map.DingTalkUserId ?? string.Empty))
            {
                autoMapIdsToDelete.Add(map.DingTalkMapId);
            }
        }

        // sync 永远不修改 manual 行；所有既有 manual 行都计入保留总数。
        var manualPreserved = existingMaps.Count(m => IsMatchType(m, ManualMatchType));

        foreach (var contact in contacts)
        {
            var name = NormalizeName(contact.Name);
            var dingTalkUserId = contact.DingTalkUserId ?? string.Empty;

            if (name.Length == 0)
            {
                unmatched.Add($"钉钉用户 (userid={dingTalkUserId}) 姓名为空，无法匹配");
                continue;
            }

            // 方向一：钉钉侧姓名必须在本系统唯一命中一个在职用户。
            var sameNameUsers = usersByName.TryGetValue(name, out var users) ? users : null;
            if (sameNameUsers is null || sameNameUsers.Count == 0)
            {
                unmatched.Add($"钉钉用户 {name}({dingTalkUserId}) 在本系统无同名");
                continue;
            }
            if (sameNameUsers.Count > 1)
            {
                unmatched.Add(
                    $"钉钉用户 {name}({dingTalkUserId}) 在本系统同名多人" +
                    $"（{string.Join("、", sameNameUsers.Select(u => $"{NormalizeName(u.Name)}({u.UserId})"))}）");
                continue;
            }

            var user = sameNameUsers[0];

            // 方向二：该在职用户姓名也不得对应 2+ 个不同钉钉 userid（钉钉侧同名多人）。
            var sameNameContacts = contactsByName.TryGetValue(name, out var byName)
                ? byName
                : new List<DingTalkContact>();
            var distinctDingTalkIds = sameNameContacts
                .Select(c => c.DingTalkUserId)
                .Distinct(StringComparer.Ordinal)
                .ToList();
            if (distinctDingTalkIds.Count > 1)
            {
                unmatched.Add(
                    $"钉钉用户 {name}({dingTalkUserId}) 在钉钉通讯录同名多人" +
                    $"（{string.Join("、", distinctDingTalkIds)}）");
                continue;
            }

            // manual 行（同 UserID 或同 DingTalkUserID）优先：不动、不覆盖。
            var manual = existingMaps.FirstOrDefault(m =>
                IsMatchType(m, ManualMatchType)
                && (m.UserId == user.UserId
                    || string.Equals(m.DingTalkUserId, dingTalkUserId, StringComparison.Ordinal)));
            if (manual is not null)
            {
                var samePair = manual.UserId == user.UserId
                    && string.Equals(manual.DingTalkUserId, dingTalkUserId, StringComparison.Ordinal);
                if (!samePair)
                {
                    conflicts.Add(BuildManualConflict(manual, user, name, dingTalkUserId, activeUsers));
                }
                continue;
            }

            // auto 行占用同一 UserID 或同一 DingTalkUserID 但已不是同一对：不自动改绑，进冲突。
            var blocked = false;
            var autoByUser = existingMaps.FirstOrDefault(m =>
                IsMatchType(m, AutoMatchType)
                && m.UserId == user.UserId
                && !string.Equals(m.DingTalkUserId, dingTalkUserId, StringComparison.Ordinal));
            if (autoByUser is not null)
            {
                conflicts.Add(
                    $"{name} 已自动绑定 {autoByUser.DingTalkUserId}，与本次匹配 {dingTalkUserId} 冲突");
                blocked = true;
            }

            var autoByDingTalkId = existingMaps.FirstOrDefault(m =>
                IsMatchType(m, AutoMatchType)
                && string.Equals(m.DingTalkUserId, dingTalkUserId, StringComparison.Ordinal)
                && m.UserId != user.UserId);
            if (autoByDingTalkId is not null)
            {
                var oldName = FindUserName(activeUsers, autoByDingTalkId.UserId)
                              ?? $"用户#{autoByDingTalkId.UserId}";
                conflicts.Add(
                    $"钉钉用户 {name}({dingTalkUserId}) 已自动绑定 {oldName}" +
                    $"({autoByDingTalkId.UserId})，与本次匹配 {name}({user.UserId}) 冲突");
                blocked = true;
            }

            if (blocked) continue;

            // 新绑定与既有同对 auto 行都进入 upsert：调用方据此刷新姓名/部门快照。
            if (upsertKeys.Add((user.UserId, dingTalkUserId)))
            {
                toUpsert.Add((user.UserId, dingTalkUserId, name, contact.DeptNames ?? string.Empty));
            }
        }

        return new DingTalkSyncPlan(toUpsert, autoMapIdsToDelete, conflicts, unmatched, manualPreserved);
    }

    private static bool IsMatchType(SysUserDingTalk map, string expected)
        => string.Equals(map.MatchType, expected, StringComparison.OrdinalIgnoreCase);

    private static string NormalizeName(string name) => (name ?? string.Empty).Trim();

    private static string FindUserName(
        IReadOnlyList<(int UserId, string Name)> users, int userId)
        => users.FirstOrDefault(u => u.UserId == userId).Name;

    private static string BuildManualConflict(
        SysUserDingTalk manual,
        (int UserId, string Name) user,
        string contactName,
        string contactDingTalkUserId,
        IReadOnlyList<(int UserId, string Name)> activeUsers)
    {
        if (manual.UserId == user.UserId)
        {
            return $"{NormalizeName(user.Name)} 已手工绑定 {manual.DingTalkUserId}，" +
                   $"与本次匹配 {contactDingTalkUserId} 冲突";
        }

        var oldName = FindUserName(activeUsers, manual.UserId) ?? $"用户#{manual.UserId}";
        return $"钉钉用户 {contactName}({contactDingTalkUserId}) 已手工绑定 {oldName}" +
               $"({manual.UserId})，与本次匹配 {NormalizeName(user.Name)}({user.UserId}) 冲突";
    }
}

/// <summary>
/// 一次全量同步的纯计划产物：调用方据此 upsert/删除映射行并展示未匹配与冲突清单。
/// ToUpsert 同时覆盖"新建绑定"与"同对 auto 行刷新快照"。
/// </summary>
public record DingTalkSyncPlan(
    List<(int UserId, string DingTalkUserId, string DingTalkName, string DingTalkDept)> ToUpsert,
    List<int> AutoMapIdsToDelete,
    List<string> Conflicts,
    List<string> Unmatched,
    int ManualPreserved);
