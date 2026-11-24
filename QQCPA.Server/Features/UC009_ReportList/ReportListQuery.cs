using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using QQCPA.Server.Data;
using QQCPA.Server.Services;
using QQCPA.Server.Services.Auth;

namespace QQCPA.Server.Features.UC009_ReportList;

public sealed record ReportListRow(
    int ReportId,
    string StatusName,
    string ReportName,
    string ProjectName,
    string SunReportNumber,
    string SunServiceTypeName,
    int ReportNum,
    string ReportTypeName,
    string PreventMark,
    string AccountantLeaderName,
    string TakenTypeName,
    string ProjectNumber,
    string CustomerName);

public sealed record ReportListRequest(string? Keyword, int Skip, int Take);

/// <summary>
/// UC-009 报告列表（页面 003007）：关键字五字段匹配 + 服务端分页。
/// 状态列移植 WPF 口径：最新签字记录 → 修改流程(FlowID=15) open 节点；
/// 终端节点且报告已完成类 → 已结束；无流程 → 报告状态字典；状态为空 → 完结。
/// </summary>
public sealed class ReportListQuery
{
    private const string BaseSql = """
        SELECT
            r.ReportID AS ReportId,
            ISNULL(r.ReportName, '') AS ReportName,
            ISNULL(p.Name, '') AS ProjectName,
            ISNULL(r.SunReportNumber, '') AS SunReportNumber,
            ISNULL(sub.Name, ISNULL(psub.Name, '')) AS SunServiceTypeName,
            ISNULL(r.ReportNum, 0) AS ReportNum,
            ISNULL(rt.Name, '') AS ReportTypeName,
            ISNULL(r.PreventMark, '') AS PreventMark,
            ISNULL(signers.Names, '') AS AccountantLeaderName,
            ISNULL(tt.Name, '') AS TakenTypeName,
            ISNULL(p.ProjectNumber, '') AS ProjectNumber,
            ISNULL(cust.Names, '') AS CustomerName,
            CASE
                WHEN cur.NodeName IS NOT NULL
                     AND ISNULL(LTRIM(RTRIM(REPLACE(REPLACE(cur.NextNode, '0', ''), ',', ''))), '') = ''
                     AND r.Status IN (94, 95, 96)
                    THEN '已结束'
                WHEN cur.NodeName IS NOT NULL THEN cur.NodeName
                WHEN r.Status IS NULL THEN '完结'
                ELSE ISNULL(st.Name, CONVERT(varchar(10), r.Status))
            END AS StatusName
        FROM Proj_ReportInfo r
        LEFT JOIN Proj_BaseInfo p ON p.ProjectID = r.ProjectID
        LEFT JOIN Sys_ProjectDictionary st ON st.ProjectDictionaryID = r.Status AND st.ProjectDictionary = 'Status'
        LEFT JOIN Sys_FileDictionary sub ON sub.FileDictionaryID = r.SunServiceTypeID
        LEFT JOIN Sys_FileDictionary psub ON psub.FileDictionaryID = p.SubServiceTypeID
        LEFT JOIN Sys_ProjectDictionary rt ON rt.ProjectDictionaryID = r.ReportType AND rt.ProjectDictionary = 'ReportType'
        LEFT JOIN Sys_ProjectDictionary tt ON tt.ProjectDictionaryID = r.TakenType AND tt.ProjectDictionary = 'TakenType'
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
              AND t.FlowID = 15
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
        OUTER APPLY (
            SELECT STRING_AGG(c.Name, ',') AS Names
            FROM Cust_Organization c
            WHERE c.CustID IN (SELECT TRY_CAST(s.value AS int)
                               FROM STRING_SPLIT(ISNULL(p.CustomerIDs, ''), ',') s)
        ) cust
        """;

    private const string FromWhere = """
        FROM Proj_ReportInfo r
        LEFT JOIN Proj_BaseInfo p ON p.ProjectID = r.ProjectID
        """;

    private readonly SageLightDbContext _db;

    public ReportListQuery(SageLightDbContext db) => _db = db;

    public async Task<PagedResult<ReportListRow>> ExecuteAsync(
        ReportListRequest request, PermissionService permissions)
    {
        if (!permissions.CanLook("003007"))
            throw new UnauthorizedAccessException("没有项目报告模块的查看权限。");

        var take = Math.Clamp(request.Take, 1, 100);
        var skip = Math.Max(request.Skip, 0);
        var keyword = string.IsNullOrWhiteSpace(request.Keyword) ? null : "%" + request.Keyword.Trim() + "%";

        await using var connection = new SqlConnection(_db.Database.GetConnectionString());
        await connection.OpenAsync();

        int total;
        await using (var count = connection.CreateCommand())
        {
            count.CommandText = keyword is null
                ? $"SELECT COUNT(*) {FromWhere}"
                : $"""
                   SELECT COUNT(*) {FromWhere}
                   WHERE (ISNULL(r.ReportName,'') LIKE @kw OR ISNULL(p.Name,'') LIKE @kw
                          OR ISNULL(r.SunReportNumber,'') LIKE @kw OR ISNULL(r.PreventMark,'') LIKE @kw
                          OR ISNULL(p.ProjectNumber,'') LIKE @kw)
                   """;
            AddKeyword(count, keyword);
            total = Convert.ToInt32(await count.ExecuteScalarAsync());
        }

        var rows = new List<ReportListRow>();
        await using var command = connection.CreateCommand();
        command.CommandText = (keyword is null
                                  ? BaseSql
                                  : BaseSql + "\n" + """
                                    WHERE (ISNULL(r.ReportName,'') LIKE @kw OR ISNULL(p.Name,'') LIKE @kw
                                           OR ISNULL(r.SunReportNumber,'') LIKE @kw OR ISNULL(r.PreventMark,'') LIKE @kw
                                           OR ISNULL(p.ProjectNumber,'') LIKE @kw)
                                    """)
                              + " ORDER BY r.ReportID DESC OFFSET @skip ROWS FETCH NEXT @take ROWS ONLY";

        AddKeyword(command, keyword);
        AddParameter(command, "@skip", skip);
        AddParameter(command, "@take", take);

        System.Data.Common.DbDataReader reader;
        try
        {
            reader = await command.ExecuteReaderAsync();
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException(command.CommandText, ex);
        }

        await using (reader)
        {
            while (await reader.ReadAsync())
            {
                rows.Add(new ReportListRow(
                    reader.GetInt32(0),
                    NullableString(reader, 12),
                    NullableString(reader, 1),
                    NullableString(reader, 2),
                    NullableString(reader, 3),
                    NullableString(reader, 4),
                    reader.GetInt32(5),
                    NullableString(reader, 6),
                    NullableString(reader, 7),
                    NullableString(reader, 8),
                    NullableString(reader, 9),
                    NullableString(reader, 10),
                    NullableString(reader, 11)));
            }
        }

        return new PagedResult<ReportListRow>(rows, total);
    }

    private static void AddKeyword(SqlCommand command, string? keyword)
    {
        if (keyword is not null)
            AddParameter(command, "@kw", keyword);
    }

    private static void AddParameter(SqlCommand command, string name, object value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value;
        command.Parameters.Add(parameter);
    }

    private static string NullableString(System.Data.Common.DbDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? string.Empty : reader.GetString(ordinal);
}
