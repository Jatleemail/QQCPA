using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using QQCPA.Server.Data;
using QQCPA.Server.Services;
using QQCPA.Server.Services.Auth;

namespace QQCPA.Server.Features.UC006_ProjectList;

public sealed record ProjectListRow(
    int ProjectId,
    short Status,
    string StatusText,
    string ProjectNumber,
    string Name,
    string SalesUserName,
    string ServiceTypeName,
    string SubServiceTypeName,
    DateTime? BeginTime,
    string PmUserName,
    string AssistantUserName,
    int ReportChangeCount,
    string CurrentFlowNode,
    string TransationGuid)
{
    public string ProjectNumberText => string.IsNullOrWhiteSpace(ProjectNumber) ? "待编号" : ProjectNumber;
}

public sealed record ProjectListRequest(
    string? Keyword,
    int? InstitutionId,
    string? Annual,
    int? ServiceTypeId,
    int? SubServiceTypeId,
    int? Status,
    int? PmUserId,
    int? SalesUserId,
    DateTime? BeginFrom,
    DateTime? BeginTo,
    int Skip,
    int Take);

public sealed record ProjectLookups(
    IReadOnlyList<LookupItem> Institutions,
    IReadOnlyList<LookupItem> ServiceTypes,
    IReadOnlyList<LookupItem> Users,
    IReadOnlyList<string> Years);

/// <summary>
/// UC-006 项目列表（003002）：服务端分页 + 多条件筛选。
/// 状态按宽口径显示；0 为 WPF 重写期遗留值，与 90 同为「未启动」。
/// </summary>
public sealed class ProjectListQuery
{
    private const string FromJoins = """
        FROM Proj_BaseInfo p
        LEFT JOIN Sys_User us ON us.UserID = p.SalesUserID
        LEFT JOIN Sys_User pm ON pm.UserID = p.PMUserID
        LEFT JOIN Sys_FileDictionary st ON st.FileDictionaryID = p.ServiceTypeID
        LEFT JOIN Sys_FileDictionary sub ON sub.FileDictionaryID = p.SubServiceTypeID
        OUTER APPLY (
            SELECT STRING_AGG(u.Name, ',') AS Names
            FROM Sys_User u
            WHERE u.UserID IN (SELECT TRY_CAST(s.value AS int) FROM STRING_SPLIT(ISNULL(p.AssistantUserIDs, ''), ',') s)
        ) ast
        """;

    private const string WhereClause = """
        WHERE 1 = 1
          AND (@kw IS NULL OR p.ProjectNumber LIKE '%' + @kw + '%' OR p.Name LIKE '%' + @kw + '%')
          AND (@institution IS NULL OR p.InstitutionID = @institution)
          AND (@annual IS NULL OR p.Annual = @annual)
          AND (@serviceType IS NULL OR p.ServiceTypeID = @serviceType)
          AND (@subServiceType IS NULL OR p.SubServiceTypeID = @subServiceType)
          AND (@status IS NULL OR (@status = 90 AND p.Status IN (0, 90)) OR p.Status = @status)
          AND (@pm IS NULL OR p.PMUserID = @pm)
          AND (@sales IS NULL OR p.SalesUserID = @sales)
          AND (@from IS NULL OR p.BeginTime >= @from)
          AND (@to IS NULL OR p.BeginTime <= @to)
        """;

    private const string FromWhere = FromJoins + "\n" + WhereClause;

    private const string FlowApply = """
        OUTER APPLY (
            SELECT TOP (1) fn.NodeName
            FROM Flow_DealTransation ft
            JOIN Flow_Node fn ON fn.NodeID = ft.NodeID
            WHERE ft.TransationGUID = p.TransationGUID AND ft.IsCurrentDeal = 1
            ORDER BY ft.TransationID DESC
        ) flow
        """;

    private const string SelectColumns = """
        SELECT p.ProjectID, p.Status, p.ProjectNumber, ISNULL(p.Name, '') AS Name,
               ISNULL(us.Name, '') AS SalesUserName,
               ISNULL(st.Name, '') AS ServiceTypeName,
               ISNULL(sub.Name, '') AS SubServiceTypeName,
               p.BeginTime,
               ISNULL(pm.Name, '') AS PmUserName,
               ISNULL(ast.Names, '') AS AssistantUserName,
               (SELECT COUNT(*) FROM Proj_SignReport sr
                JOIN Proj_ReportInfo r ON r.ReportID = sr.ReportID
                WHERE r.ProjectID = p.ProjectID) AS ReportChangeCount,
               ISNULL(flow.NodeName, '') AS CurrentFlowNode,
               ISNULL(p.TransationGUID, '') AS TransationGuid
        """;

    private readonly SageLightDbContext _db;

    public ProjectListQuery(SageLightDbContext db) => _db = db;

    public async Task<PagedResult<ProjectListRow>> ExecuteAsync(
        ProjectListRequest request, PermissionService permissions)
    {
        if (!permissions.CanLook("003002"))
            throw new UnauthorizedAccessException("没有项目信息模块的查看权限。");

        var take = Math.Clamp(request.Take, 1, 100);
        var skip = Math.Max(request.Skip, 0);

        await using var connection = new SqlConnection(_db.Database.GetConnectionString());
        await connection.OpenAsync();

        var total = await CountAsync(connection, request);
        var rows = new List<ProjectListRow>();

        await using var command = connection.CreateCommand();
        command.CommandText = $"{SelectColumns} {FromJoins} {FlowApply} {WhereClause} ORDER BY p.BeginTime DESC, p.ProjectID DESC " +
                              "OFFSET @skip ROWS FETCH NEXT @take ROWS ONLY";
        AddFilterParameters(command, request);
        AddParameter(command, "@skip", skip);
        AddParameter(command, "@take", take);

        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            var status = reader.GetInt16(1);
            rows.Add(new ProjectListRow(
                reader.GetInt32(0),
                status,
                StatusText(status),
                NullableString(reader, 2),
                NullableString(reader, 3),
                NullableString(reader, 4),
                NullableString(reader, 5),
                NullableString(reader, 6),
                reader.IsDBNull(7) ? null : reader.GetDateTime(7),
                NullableString(reader, 8),
                NullableString(reader, 9),
                reader.GetInt32(10),
                NullableString(reader, 11),
                NullableString(reader, 12)));
        }

        return new PagedResult<ProjectListRow>(rows, total);
    }

    public async Task<ProjectLookups> GetLookupsAsync()
    {
        var institutions = await _db.SysInstitutions.AsNoTracking()
            .OrderBy(i => i.Sort).ThenBy(i => i.Name)
            .Select(i => new LookupItem(i.InstitutionId, i.Name))
            .ToListAsync();

        var serviceTypes = await _db.SysFileDictionaries.AsNoTracking()
            .Where(d => d.FileType == "ServiceSystem" && d.Level == 2)
            .OrderBy(d => d.Sort).ThenBy(d => d.Name)
            .Select(d => new LookupItem(d.FileDictionaryId, d.Name))
            .ToListAsync();

        var users = await _db.SysUsers.AsNoTracking()
            .Where(u => u.Status != 29)
            .OrderBy(u => u.Name)
            .Select(u => new LookupItem(u.UserId, u.Name))
            .ToListAsync();

        var years = await _db.ProjBaseInfos.AsNoTracking()
            .Where(p => p.Annual != null && p.Annual != "")
            .Select(p => p.Annual!)
            .Distinct()
            .OrderByDescending(y => y)
            .ToListAsync();

        return new ProjectLookups(institutions, serviceTypes, users, years);
    }

    public async Task<IReadOnlyList<LookupItem>> GetSubServiceTypesAsync(int? parentId)
    {
        if (parentId is null) return Array.Empty<LookupItem>();

        return await _db.SysFileDictionaries.AsNoTracking()
            .Where(d => d.ParentId == parentId)
            .OrderBy(d => d.Sort).ThenBy(d => d.Name)
            .Select(d => new LookupItem(d.FileDictionaryId, d.Name))
            .ToListAsync();
    }

    public static string StatusText(short status) => status switch
    {
        0 or 90 => "未启动",
        92 => "进行中",
        93 => "审核中",
        94 => "已完成",
        95 => "已终止",
        96 => "已完结",
        _ => status.ToString(),
    };

    private static async Task<int> CountAsync(SqlConnection connection, ProjectListRequest request)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = $"SELECT COUNT(*) {FromWhere}";
        AddFilterParameters(command, request);
        return Convert.ToInt32(await command.ExecuteScalarAsync());
    }

    private static void AddFilterParameters(SqlCommand command, ProjectListRequest request)
    {
        AddParameter(command, "@kw", string.IsNullOrWhiteSpace(request.Keyword) ? DBNull.Value : request.Keyword.Trim());
        AddParameter(command, "@institution", request.InstitutionId.HasValue ? request.InstitutionId.Value : DBNull.Value);
        AddParameter(command, "@annual", string.IsNullOrWhiteSpace(request.Annual) ? DBNull.Value : request.Annual.Trim());
        AddParameter(command, "@serviceType", request.ServiceTypeId.HasValue ? request.ServiceTypeId.Value : DBNull.Value);
        AddParameter(command, "@subServiceType", request.SubServiceTypeId.HasValue ? request.SubServiceTypeId.Value : DBNull.Value);
        AddParameter(command, "@status", request.Status.HasValue ? request.Status.Value : DBNull.Value);
        AddParameter(command, "@pm", request.PmUserId.HasValue ? request.PmUserId.Value : DBNull.Value);
        AddParameter(command, "@sales", request.SalesUserId.HasValue ? request.SalesUserId.Value : DBNull.Value);
        AddParameter(command, "@from", request.BeginFrom.HasValue ? request.BeginFrom.Value : DBNull.Value);
        AddParameter(command, "@to", request.BeginTo.HasValue ? request.BeginTo.Value : DBNull.Value);
    }

    private static void AddParameter(SqlCommand command, string name, object value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value;
        command.Parameters.Add(parameter);
    }

    private static string NullableString(SqlDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? string.Empty : reader.GetString(ordinal);
}
