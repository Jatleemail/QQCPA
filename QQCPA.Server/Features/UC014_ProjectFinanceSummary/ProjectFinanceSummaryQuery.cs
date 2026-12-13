using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using QQCPA.Server.Data;
using QQCPA.Server.Services;
using QQCPA.Server.Services.Auth;

namespace QQCPA.Server.Features.UC014_ProjectFinanceSummary;

public sealed record ProjectFinanceSummaryRequest(
    string? Keyword,
    byte? InstitutionId,
    int? ServiceTypeId,
    IReadOnlyList<string> Annuals,
    int? Status,
    int? SalesUserId,
    int? PmUserId,
    int? ChannelId,
    DateTime? BeginFrom,
    DateTime? BeginTo,
    int? HasCollection,
    int? Performance,
    int Skip,
    int Take);

public sealed record ProjectFinanceSummaryRow(
    int ProjectId,
    string Name,
    string ProjectNumber,
    string Annual,
    byte InstitutionId,
    int ServiceTypeId,
    short Status,
    int? SalesUserId,
    int? PmUserId,
    int? ChannelId,
    DateTime? BeginTime,
    decimal AccountReceiveable,
    decimal HasAmount,
    decimal RecivedBalanceAmount,
    decimal Payable,
    decimal HasPayable,
    decimal PayableBalanceAmount,
    bool IsPerformance)
{
    public decimal NotHasAmount => AccountReceiveable - HasAmount;
    public decimal NotPayable => Payable - HasPayable;
}

public sealed record ProjectFinanceSummaryTotals(
    decimal AccountReceiveable,
    decimal HasAmount,
    decimal RecivedBalanceAmount,
    decimal Payable,
    decimal HasPayable,
    decimal PayableBalanceAmount);

public sealed record ProjectFinanceSummaryLookups(
    IReadOnlyList<LookupItem> Institutions,
    IReadOnlyList<LookupItem> ServiceTypes,
    IReadOnlyList<string> Annuals,
    IReadOnlyList<LookupItem> Statuses,
    IReadOnlyList<LookupItem> Users,
    IReadOnlyList<LookupItem> Channels);

/// <summary>
/// UC-014 项目财务总表：服务端筛选 + 分页 + 合计。
/// 口径对齐老系统 spGetProFinanceListByCondition：已收/已付只统计
/// RealCollectionID/RealPayableID 非空（或 BalanceAmount&gt;0）的行，
/// 收款结算/付款结算汇总 BalanceAmount。
/// </summary>
public sealed class ProjectFinanceSummaryQuery
{
    private const string FromJoins = """
        FROM Proj_BaseInfo p
        LEFT JOIN (
            SELECT ProjectID, SUM(Amount) AS Amount
            FROM Contract_Receiveable GROUP BY ProjectID
        ) rec ON rec.ProjectID = p.ProjectID
        LEFT JOIN (
            SELECT ProjectID, SUM(Amount) AS Amount, SUM(BalanceAmount) AS BalanceAmount
            FROM Fina_HasReceived
            WHERE RealCollectionID IS NOT NULL OR BalanceAmount > 0
            GROUP BY ProjectID
        ) hr ON hr.ProjectID = p.ProjectID
        LEFT JOIN (
            SELECT ProjectID, SUM(Amount) AS Amount
            FROM Contract_Payable GROUP BY ProjectID
        ) pay ON pay.ProjectID = p.ProjectID
        LEFT JOIN (
            SELECT ProjectID, SUM(Amount) AS Amount, SUM(BalanceAmount) AS BalanceAmount
            FROM Fina_HasPayable
            WHERE RealPayableID IS NOT NULL
            GROUP BY ProjectID
        ) hp ON hp.ProjectID = p.ProjectID
        """;

    private const string WhereClause = """
        WHERE 1 = 1
          AND (@kw IS NULL
               OR CHARINDEX(@kw, ISNULL(p.ProjectNumber, '')) > 0
               OR CHARINDEX(@kw, ISNULL(p.Name, '')) > 0)
          AND (@institution IS NULL OR p.InstitutionID = @institution)
          AND (@serviceType IS NULL OR p.ServiceTypeID = @serviceType)
          AND (@annuals IS NULL OR p.Annual IN (SELECT LTRIM(RTRIM(value)) FROM STRING_SPLIT(@annuals, ',')))
          AND (@status IS NULL
               OR (@status = 90 AND p.Status IN (0, 90))
               OR p.Status = @status)
          AND (@sales IS NULL OR p.SalesUserID = @sales)
          AND (@pm IS NULL OR p.PMUserID = @pm)
          AND (@channel IS NULL OR p.ChannelID = @channel)
          AND (@from IS NULL OR p.BeginTime >= @from)
          AND (@to IS NULL OR p.BeginTime <= @to)
          AND (@hasCollection IS NULL
               OR (@hasCollection = 1 AND ISNULL(hr.Amount, 0) > 0)
               OR (@hasCollection = 2 AND ISNULL(hr.Amount, 0) = 0))
          AND (@performance IS NULL
               OR (@performance = 1 AND ISNULL(p.IsPerformance, 0) = 1)
               OR (@performance = 2 AND ISNULL(p.IsPerformance, 0) = 0))
        """;

    private const string SelectColumns = """
        SELECT p.ProjectID, ISNULL(p.Name, '') AS Name, ISNULL(p.ProjectNumber, '') AS ProjectNumber,
               ISNULL(p.Annual, '') AS Annual, p.InstitutionID, p.ServiceTypeID, p.Status,
               p.SalesUserID, p.PMUserID, p.ChannelID, p.BeginTime,
               ISNULL(rec.Amount, 0) AS AccountReceiveable,
               ISNULL(hr.Amount, 0) AS HasAmount,
               ISNULL(hr.BalanceAmount, 0) AS RecivedBalanceAmount,
               ISNULL(pay.Amount, 0) AS Payable,
               ISNULL(hp.Amount, 0) AS HasPayable,
               ISNULL(hp.BalanceAmount, 0) AS PayableBalanceAmount,
               CAST(ISNULL(p.IsPerformance, 0) AS bit) AS IsPerformance
        """;

    private readonly SageLightDbContext _db;

    public ProjectFinanceSummaryQuery(SageLightDbContext db) => _db = db;

    public async Task<PagedResult<ProjectFinanceSummaryRow>> ExecuteAsync(
        ProjectFinanceSummaryRequest request, PermissionService permissions)
    {
        EnsureLookPermission(permissions);

        var take = Math.Clamp(request.Take, 1, 100);
        var skip = Math.Max(request.Skip, 0);

        await using var connection = new SqlConnection(_db.Database.GetConnectionString());
        await connection.OpenAsync();

        var total = await CountAsync(connection, request);
        var rows = new List<ProjectFinanceSummaryRow>();

        await using var command = connection.CreateCommand();
        command.CommandText = $"{SelectColumns} {FromJoins} {WhereClause} " +
                              "ORDER BY p.ProjectID DESC OFFSET @skip ROWS FETCH NEXT @take ROWS ONLY";
        AddFilterParameters(command, request);
        AddParameter(command, "@skip", skip);
        AddParameter(command, "@take", take);

        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            rows.Add(ReadRow(reader));

        return new PagedResult<ProjectFinanceSummaryRow>(rows, total);
    }

    /// <summary>导出当前筛选结果的全部行（不分页，最多 50000 行）。</summary>
    public async Task<IReadOnlyList<ProjectFinanceSummaryRow>> ExportAsync(
        ProjectFinanceSummaryRequest request, PermissionService permissions)
    {
        EnsureLookPermission(permissions);

        await using var connection = new SqlConnection(_db.Database.GetConnectionString());
        await connection.OpenAsync();

        var rows = new List<ProjectFinanceSummaryRow>();

        await using var command = connection.CreateCommand();
        command.CommandText = $"{SelectColumns} {FromJoins} {WhereClause} " +
                              "ORDER BY p.ProjectID DESC";
        AddFilterParameters(command, request);

        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync() && rows.Count < 50000)
            rows.Add(ReadRow(reader));

        return rows;
    }

    public async Task<ProjectFinanceSummaryTotals> SumAsync(
        ProjectFinanceSummaryRequest request, PermissionService permissions)
    {
        EnsureLookPermission(permissions);

        await using var connection = new SqlConnection(_db.Database.GetConnectionString());
        await connection.OpenAsync();

        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            SELECT ISNULL(SUM(ISNULL(rec.Amount, 0)), 0),
                   ISNULL(SUM(ISNULL(hr.Amount, 0)), 0),
                   ISNULL(SUM(ISNULL(hr.BalanceAmount, 0)), 0),
                   ISNULL(SUM(ISNULL(pay.Amount, 0)), 0),
                   ISNULL(SUM(ISNULL(hp.Amount, 0)), 0),
                   ISNULL(SUM(ISNULL(hp.BalanceAmount, 0)), 0)
            {FromJoins} {WhereClause}
            """;
        AddFilterParameters(command, request);

        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync())
            return new ProjectFinanceSummaryTotals(0, 0, 0, 0, 0, 0);

        return new ProjectFinanceSummaryTotals(
            reader.GetDecimal(0),
            reader.GetDecimal(1),
            reader.GetDecimal(2),
            reader.GetDecimal(3),
            reader.GetDecimal(4),
            reader.GetDecimal(5));
    }

    public async Task<ProjectFinanceSummaryLookups> GetLookupsAsync()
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

        var annuals = await _db.ProjBaseInfos.AsNoTracking()
            .Where(p => p.Annual != null && p.Annual != "")
            .Select(p => p.Annual)
            .Distinct()
            .OrderByDescending(a => a)
            .ToListAsync();

        var statuses = await _db.SysProjectDictionaries.AsNoTracking()
            .Where(d => d.ProjectDictionary == "Status")
            .OrderBy(d => d.Sort)
            .Select(d => new LookupItem(d.ProjectDictionaryId, d.Name))
            .ToListAsync();

        var users = await _db.SysUsers.AsNoTracking()
            .Where(u => u.Name != null && u.Name != "")
            .OrderBy(u => u.Name)
            .Select(u => new LookupItem(u.UserId, u.Name))
            .ToListAsync();

        var channels = await _db.CustChannels.AsNoTracking()
            .OrderBy(c => c.Name)
            .Select(c => new LookupItem(c.ChannelId, c.Name))
            .ToListAsync();

        return new ProjectFinanceSummaryLookups(institutions, serviceTypes, annuals, statuses, users, channels);
    }

    private static void EnsureLookPermission(PermissionService permissions)
    {
        if (!permissions.CanLook("004001001") && !permissions.CanLook("004001"))
            throw new UnauthorizedAccessException("没有项目财务总表的查看权限。");
    }

    private static async Task<int> CountAsync(SqlConnection connection, ProjectFinanceSummaryRequest request)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = $"SELECT COUNT(*) {FromJoins} {WhereClause}";
        AddFilterParameters(command, request);
        return Convert.ToInt32(await command.ExecuteScalarAsync());
    }

    private static void AddFilterParameters(SqlCommand command, ProjectFinanceSummaryRequest request)
    {
        AddParameter(command, "@kw", string.IsNullOrWhiteSpace(request.Keyword) ? DBNull.Value : request.Keyword.Trim());
        AddParameter(command, "@institution", request.InstitutionId.HasValue ? request.InstitutionId.Value : DBNull.Value);
        AddParameter(command, "@serviceType", request.ServiceTypeId.HasValue ? request.ServiceTypeId.Value : DBNull.Value);
        var annuals = request.Annuals is { Count: > 0 }
            ? string.Join(",", request.Annuals.Where(a => !string.IsNullOrWhiteSpace(a)))
            : null;
        AddParameter(command, "@annuals", string.IsNullOrWhiteSpace(annuals) ? DBNull.Value : annuals);
        AddParameter(command, "@status", request.Status.HasValue ? request.Status.Value : DBNull.Value);
        AddParameter(command, "@sales", request.SalesUserId.HasValue ? request.SalesUserId.Value : DBNull.Value);
        AddParameter(command, "@pm", request.PmUserId.HasValue ? request.PmUserId.Value : DBNull.Value);
        AddParameter(command, "@channel", request.ChannelId.HasValue ? request.ChannelId.Value : DBNull.Value);
        AddParameter(command, "@from", request.BeginFrom.HasValue ? request.BeginFrom.Value : DBNull.Value);
        AddParameter(command, "@to", request.BeginTo.HasValue ? request.BeginTo.Value : DBNull.Value);
        AddParameter(command, "@hasCollection", request.HasCollection.HasValue ? request.HasCollection.Value : DBNull.Value);
        AddParameter(command, "@performance", request.Performance.HasValue ? request.Performance.Value : DBNull.Value);
    }

    private static void AddParameter(SqlCommand command, string name, object value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value;
        command.Parameters.Add(parameter);
    }

    private static ProjectFinanceSummaryRow ReadRow(SqlDataReader reader)
        => new(
            reader.GetInt32(0),
            NullableString(reader, 1),
            NullableString(reader, 2),
            NullableString(reader, 3),
            reader.GetByte(4),
            reader.GetInt32(5),
            reader.GetInt16(6),
            reader.IsDBNull(7) ? null : reader.GetInt32(7),
            reader.IsDBNull(8) ? null : reader.GetInt32(8),
            reader.IsDBNull(9) ? null : reader.GetInt32(9),
            reader.IsDBNull(10) ? null : reader.GetDateTime(10),
            reader.GetDecimal(11),
            reader.GetDecimal(12),
            reader.GetDecimal(13),
            reader.GetDecimal(14),
            reader.GetDecimal(15),
            reader.GetDecimal(16),
            reader.GetBoolean(17));

    private static string NullableString(SqlDataReader reader, int ordinal)
        => reader.IsDBNull(ordinal) ? string.Empty : reader.GetString(ordinal);
}
