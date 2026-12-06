using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using QQCPA.Server.Data;
using QQCPA.Server.Data.Entities;
using QQCPA.Server.Services.Auth;

namespace QQCPA.Server.Features.UC012_ProjectDetail;

/// <summary>报告页签行（列口径复刻 WPF ProjectWindow.LoadReports：修改次数/报告编号/流程状态/子编号/服务对象/子类/份数/形式/签字人/防伪编号）。</summary>
public sealed record ProjectReportRow(
    int ReportId,
    string ReportNumber,
    string SunReportNumber,
    int ModifyCount,
    string FlowStatusText,
    string SunServiceTypeName,
    int ReportNum,
    string ReportTypeName,
    string AccountantLeaderName,
    string PreventMark,
    DateTime? BeginTime,
    DateTime? EndTime);

public sealed record CreateReportResult(int? ReportId, string? Error);

/// <summary>
/// 项目详情页「报告信息」页签：列表 + 添加（创建后跳 /reports/{id} 编辑，编辑复用 UC010）
/// + 删除（复用 UC011 ReportDeleteService）。权限与状态规则同 WPF：003002002 + ReportPermission 口径。
/// </summary>
public sealed class ProjectReportTabService
{
    private readonly SageLightDbContext _db;

    public ProjectReportTabService(SageLightDbContext db) => _db = db;

    /// <summary>项目下的报告列表（含修改次数与报告流程状态，口径复刻 ReportListQuery 的状态列）。</summary>
    public async Task<List<ProjectReportRow>> ListAsync(int projectId)
    {
        await using var connection = new SqlConnection(_db.Database.GetConnectionString());
        await connection.OpenAsync();

        var rows = new List<ProjectReportRow>();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT
                r.ReportID,
                ISNULL(r.ReportNumber, '') AS ReportNumber,
                ISNULL(r.SunReportNumber, '') AS SunReportNumber,
                (SELECT COUNT(*) FROM Proj_SignReport s WHERE s.ReportID = r.ReportID) AS ModifyCount,
                CASE
                    WHEN cur.NodeName IS NOT NULL
                         AND ISNULL(LTRIM(RTRIM(REPLACE(REPLACE(cur.NextNode, '0', ''), ',', ''))), '') = ''
                         AND r.Status IN (94, 95, 96)
                        THEN '已结束'
                    WHEN cur.NodeName IS NOT NULL THEN cur.NodeName
                    WHEN r.Status IS NULL THEN '完结'
                    ELSE ISNULL(st.Name, CONVERT(varchar(10), r.Status))
                END AS FlowStatusText,
                ISNULL(sub.Name, ISNULL(psub.Name, '')) AS SunServiceTypeName,
                ISNULL(r.ReportNum, 0) AS ReportNum,
                ISNULL(rt.Name, '') AS ReportTypeName,
                ISNULL(signers.Names, '') AS AccountantLeaderName,
                ISNULL(r.PreventMark, '') AS PreventMark,
                r.BeginTime,
                r.EndTime
            FROM Proj_ReportInfo r
            LEFT JOIN Proj_BaseInfo p ON p.ProjectID = r.ProjectID
            LEFT JOIN Sys_ProjectDictionary st ON st.ProjectDictionaryID = r.Status AND st.ProjectDictionary = 'Status'
            LEFT JOIN Sys_FileDictionary sub ON sub.FileDictionaryID = r.SunServiceTypeID
            LEFT JOIN Sys_FileDictionary psub ON psub.FileDictionaryID = p.SubServiceTypeID
            LEFT JOIN Sys_ProjectDictionary rt ON rt.ProjectDictionaryID = r.ReportType AND rt.ProjectDictionary = 'ReportType'
            OUTER APPLY (
                SELECT TOP 1 s.TransationGUID AS TransationGuid
                FROM Proj_SignReport s
                WHERE s.ReportID = r.ReportID
                ORDER BY s.CreateTime DESC, s.SignReportID DESC
            ) latestSign
            OUTER APPLY (
                SELECT TOP 1 n.NodeName, n.NextNode
                FROM Flow_DealTransation t
                JOIN Flow_Node n ON n.NodeID = t.NodeID
                WHERE t.TransationGUID = latestSign.TransationGuid
                  AND latestSign.TransationGuid IS NOT NULL
                  AND latestSign.TransationGuid <> ''
                  AND t.IsCurrentDeal = 1
                  AND t.CompleteTime IS NULL
                ORDER BY t.CreateTime DESC, t.TransationID DESC
            ) cur
            OUTER APPLY (
                SELECT STRING_AGG(u.Name, ',') AS Names
                FROM Sys_User u
                WHERE u.UserID IN (SELECT TRY_CAST(s.value AS int)
                                   FROM STRING_SPLIT(ISNULL(r.AccountantLeader, ''), ',') s)
            ) signers
            WHERE r.ProjectID = @projectId
            ORDER BY r.ReportID
            """;

        var p = command.CreateParameter();
        p.ParameterName = "@projectId";
        p.Value = projectId;
        command.Parameters.Add(p);

        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            rows.Add(new ProjectReportRow(
                reader.GetInt32(0),
                NullableString(reader, 1),
                NullableString(reader, 2),
                reader.GetInt32(3),
                NullableString(reader, 4),
                NullableString(reader, 5),
                reader.GetInt32(6),
                NullableString(reader, 7),
                NullableString(reader, 8),
                NullableString(reader, 9),
                reader.IsDBNull(10) ? null : reader.GetDateTime(10),
                reader.IsDBNull(11) ? null : reader.GetDateTime(11)));
        }
        return rows;
    }

    /// <summary>
    /// 添加报告（移植 ReportInfoService.Create + ReportNameService.RefreshForReport）：
    /// 建一条未启动状态的报告并生成报告名称，编辑其余字段去 /reports/{id}。
    /// 权限：003002002 CanCreate + 状态规则（90/92/93/94 且未启动或完成不限制、流程中要求处理人或特权）。
    /// </summary>
    public async Task<CreateReportResult> CreateAsync(
        int projectId, PermissionService permissions, int userId)
    {
        if (!permissions.CanCreate("003002002"))
            return new CreateReportResult(null, "没有添加报告的权限。");

        var project = await _db.ProjBaseInfos.AsNoTracking()
            .FirstOrDefaultAsync(p => p.ProjectId == projectId);
        if (project is null) return new CreateReportResult(null, "项目不存在。");

        // 状态规则（移植 ReportPermission.CanCrud；老数据未启动状态是 0）
        var statusAllows = project.Status is 0 or 90 or 92 or 93 or 94;
        if (!statusAllows) return new CreateReportResult(null, "当前项目状态不允许添加报告。");
        if (project.Status is not (0 or 90 or 94)
            && !permissions.IsProjectChangeUser
            && !await IsCurrentHandlerAsync(project.TransationGuid, userId))
            return new CreateReportResult(null, "项目在流程中/审核中，仅当前处理人或项目修改角色可添加报告。");

        var report = new ProjReportInfo
        {
            ProjectId = projectId,
            CreateTime = DateTime.Now,
            CreateUserId = userId,
            Status = 90, // NotStart
            TransationGuid = Guid.NewGuid().ToString().ToUpperInvariant()
        };
        _db.ProjReportInfos.Add(report);
        await _db.SaveChangesAsync();

        report.ReportName = await BuildReportNameAsync(report);
        await _db.SaveChangesAsync();

        return new CreateReportResult(report.ReportId, null);
    }

    // ---- 内部 ----

    /// <summary>报告名称 = 项目名称 + "-" + 服务子类名称（移植 ReportNameService）。</summary>
    private async Task<string> BuildReportNameAsync(ProjReportInfo report)
    {
        var project = await _db.ProjBaseInfos.AsNoTracking()
            .Where(p => p.ProjectId == report.ProjectId)
            .Select(p => new { p.Name, p.SubServiceTypeId })
            .FirstOrDefaultAsync();

        var subId = report.SunServiceTypeId ?? project?.SubServiceTypeId;
        var subName = subId.HasValue
            ? await _db.SysFileDictionaries.AsNoTracking()
                .Where(d => d.FileDictionaryId == subId.Value)
                .Select(d => d.Name)
                .FirstOrDefaultAsync()
            : null;

        var name = ((project?.Name ?? "").Trim() + "-" + (subName ?? "").Trim()).Trim('-');
        return name.Length <= 200 ? name : name[..200];
    }

    private async Task<bool> IsCurrentHandlerAsync(string? transationGuid, int userId)
    {
        if (string.IsNullOrWhiteSpace(transationGuid)) return false;
        var current = await _db.FlowDealTransations.AsNoTracking()
            .FirstOrDefaultAsync(t => t.TransationGuid == transationGuid && t.IsCurrentDeal);
        var dealUserIds = current?.ToDoUser ?? "";
        var userIdStr = userId.ToString();
        return dealUserIds.Length > 0
            && ("," + dealUserIds + ",").Contains("," + userIdStr + ",");
    }

    private static string NullableString(System.Data.Common.DbDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? string.Empty : reader.GetString(ordinal);
}
