using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace QQCPA.Services;

/// <summary>「谁能看这个项目的群聊」——规则唯一一份（spec 2026-09-19 §3.1）。
/// 从 ChatService 提取，使文件管理面板无需构造一个带 SignalR HubConnection 的 ChatService
/// 就能判定权限；ChatService 的同名方法改为委托本类，行为不变。</summary>
public static class ProjectChatAccess
{
    /// <summary>把项目关联人（业务员/项目经理/助理/读者/编辑）同步进成员表（不存在才插入）。幂等。</summary>
    public static async Task EnsureMembersAsync(SageLightDbContext db, int projectId)
    {
        var project = await db.ProjBaseInfos.AsNoTracking().FirstOrDefaultAsync(p => p.ProjectId == projectId);
        if (project == null) return;

        var userIds = new HashSet<int>();
        void AddUser(int? id) { if (id is > 0) userIds.Add(id.Value); }
        void AddUsers(string? csv)
        {
            if (string.IsNullOrWhiteSpace(csv)) return;
            foreach (var part in csv.Split(',', StringSplitOptions.RemoveEmptyEntries))
                if (int.TryParse(part.Trim(), out var id) && id > 0) userIds.Add(id);
        }
        AddUser(project.SalesUserId);
        AddUser(project.PmuserId);
        AddUsers(project.AssistantUserIds);
        AddUsers(project.ReaderId);
        AddUsers(project.EditorId);

        if (userIds.Count == 0) return;
        var existing = await db.ProjGroupMembers
            .Where(m => m.ProjectId == projectId && userIds.Contains(m.UserId ?? 0))
            .Select(m => m.UserId)
            .ToListAsync();
        var existingSet = existing.Where(x => x.HasValue).Select(x => x!.Value).ToHashSet();

        foreach (var uid in userIds)
        {
            if (existingSet.Contains(uid)) continue;
            db.ProjGroupMembers.Add(new ProjGroupMember
            {
                ProjectId = projectId,
                UserId = uid,
                IsRead = true,
                IsEdit = false
            });
        }
        await db.SaveChangesAsync();
    }

    /// <summary>双重校验：admin 或（模块 003 权限 且 在成员表中）。纯读，同步。</summary>
    public static bool CanAccess(SageLightDbContext db, int projectId)
    {
        var user = Session.CurrentUser;
        if (user == null) return false;
        if (user.LoginName == "admin") return true;
        if (!Session.HasPermission("003")) return false;
        return db.ProjGroupMembers.AsNoTracking()
            .Any(m => m.ProjectId == projectId && m.UserId == user.UserId);
    }
}
