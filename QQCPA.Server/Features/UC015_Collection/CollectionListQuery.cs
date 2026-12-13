using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using QQCPA.Server.Data;
using QQCPA.Server.Services;
using QQCPA.Server.Services.Auth;

namespace QQCPA.Server.Features.UC015_Collection;

public sealed record CollectionListRequest(
    string? Keyword,
    string? SerialNumber,
    byte? InstitutionId,
    int? AccountId,
    DateTime? DateFrom,
    DateTime? DateTo,
    string? ProjectKeyword,
    int Skip,
    int Take);

public sealed record CollectionMasterRow(
    int RealCollectionId,
    string Title,
    decimal? Amount,
    DateTime? RealCollectionTime,
    string InstitutionName,
    string AccountInfo,
    string SerialNumber);

public sealed record CollectionDetailRow(
    int HasReceivedId,
    int RealCollectionId,
    string Number,
    string Title,
    decimal? Amount,
    string ContractName,
    string ProjectName,
    DateTime? BeginTime,
    DateTime? EndTime,
    string Description,
    string RealCollectionTitle,
    decimal? RealCollectionAmount,
    DateTime? RealCollectionTime,
    string InstitutionName,
    string AccountInfo,
    string SerialNumber);

public sealed record CollectionLookups(
    IReadOnlyList<LookupItem> Institutions,
    IReadOnlyList<LookupItem> Accounts);

/// <summary>
/// UC-015 收款管理列表：实收主单 + 已收明细两个页签，服务端分页。
/// 实收主单与明细的筛选共用主单条件；明细页签额外支持项目名称/编号关键字。
/// </summary>
public sealed class CollectionListQuery
{
    private const string MasterFrom = """
        FROM Fina_RealCollection rc
        LEFT JOIN Sys_Institution si ON si.InstitutionID = rc.InstitutionID
        LEFT JOIN BankAccount ba ON ba.AccountID = rc.AccountID
        """;

    private const string MasterWhere = """
        WHERE 1 = 1
          AND (@kw IS NULL OR CHARINDEX(@kw, ISNULL(rc.Title, '')) > 0)
          AND (@serial IS NULL OR CHARINDEX(@serial, ISNULL(rc.SerialNumber, '')) > 0)
          AND (@institution IS NULL OR rc.InstitutionID = @institution)
          AND (@account IS NULL OR rc.AccountID = @account)
          AND (@from IS NULL OR rc.RealCollectionTime >= @from)
          AND (@to IS NULL OR rc.RealCollectionTime < @to)
        """;

    private const string MasterSelect = """
        SELECT rc.RealCollectionID, ISNULL(rc.Title, '') AS Title, rc.Amount, rc.RealCollectionTime,
               ISNULL(si.Name, '') AS InstitutionName,
               ISNULL(ba.AccountName + ' (' + ba.AccountNumber + ')', '') AS AccountInfo,
               ISNULL(rc.SerialNumber, '') AS SerialNumber
        """;

    private const string DetailFrom = """
        FROM Fina_HasReceived h
        JOIN Fina_RealCollection rc ON rc.RealCollectionID = h.RealCollectionID
        LEFT JOIN Contract_BaseInfo c ON c.ContractID = h.ContractID
        LEFT JOIN Proj_BaseInfo p ON p.ProjectID = h.ProjectID
        LEFT JOIN Sys_Institution si ON si.InstitutionID = rc.InstitutionID
        LEFT JOIN BankAccount ba ON ba.AccountID = rc.AccountID
        """;

    private const string DetailWhere = """
        WHERE 1 = 1
          AND (@kw IS NULL OR CHARINDEX(@kw, ISNULL(rc.Title, '')) > 0)
          AND (@serial IS NULL OR CHARINDEX(@serial, ISNULL(rc.SerialNumber, '')) > 0)
          AND (@institution IS NULL OR rc.InstitutionID = @institution)
          AND (@account IS NULL OR rc.AccountID = @account)
          AND (@from IS NULL OR rc.RealCollectionTime >= @from)
          AND (@to IS NULL OR rc.RealCollectionTime < @to)
          AND (@projectKw IS NULL
               OR CHARINDEX(@projectKw, ISNULL(p.Name, '')) > 0
               OR CHARINDEX(@projectKw, ISNULL(p.ProjectNumber, '')) > 0)
        """;

    private const string DetailSelect = """
        SELECT h.HasReceivedID, h.RealCollectionID, ISNULL(h.HasReceivedNumber, '') AS Number,
               ISNULL(h.Title, '') AS Title, h.Amount,
               ISNULL(c.Name, '') AS ContractName, ISNULL(p.Name, '') AS ProjectName,
               h.BeginTime, h.EndTime, ISNULL(h.Description, '') AS Description,
               ISNULL(rc.Title, '') AS RealCollectionTitle, rc.Amount AS RealCollectionAmount,
               rc.RealCollectionTime, ISNULL(si.Name, '') AS InstitutionName,
               ISNULL(ba.AccountName + ' (' + ba.AccountNumber + ')', '') AS AccountInfo,
               ISNULL(rc.SerialNumber, '') AS SerialNumber
        """;

    private readonly SageLightDbContext _db;

    public CollectionListQuery(SageLightDbContext db) => _db = db;

    public async Task<PagedResult<CollectionMasterRow>> ExecuteMasterAsync(
        CollectionListRequest request, PermissionService permissions)
    {
        EnsureLookPermission(permissions);
        var take = Math.Clamp(request.Take, 1, 100);
        var skip = Math.Max(request.Skip, 0);

        await using var connection = await OpenAsync();
        var total = await CountAsync(connection, MasterFrom, MasterWhere, request);

        var rows = new List<CollectionMasterRow>();
        await using var command = connection.CreateCommand();
        command.CommandText = $"{MasterSelect} {MasterFrom} {MasterWhere} " +
                              "ORDER BY rc.RealCollectionTime DESC, rc.RealCollectionID DESC " +
                              "OFFSET @skip ROWS FETCH NEXT @take ROWS ONLY";
        AddFilterParameters(command, request);
        AddParameter(command, "@skip", skip);
        AddParameter(command, "@take", take);

        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            rows.Add(new CollectionMasterRow(
                reader.GetInt32(0),
                NullableString(reader, 1),
                reader.IsDBNull(2) ? null : reader.GetDecimal(2),
                reader.IsDBNull(3) ? null : reader.GetDateTime(3),
                NullableString(reader, 4),
                NullableString(reader, 5),
                NullableString(reader, 6)));
        }

        return new PagedResult<CollectionMasterRow>(rows, total);
    }

    public async Task<PagedResult<CollectionDetailRow>> ExecuteDetailsAsync(
        CollectionListRequest request, PermissionService permissions)
    {
        EnsureLookPermission(permissions);
        var take = Math.Clamp(request.Take, 1, 100);
        var skip = Math.Max(request.Skip, 0);

        await using var connection = await OpenAsync();
        var total = await CountAsync(connection, DetailFrom, DetailWhere, request);

        var rows = new List<CollectionDetailRow>();
        await using var command = connection.CreateCommand();
        command.CommandText = $"{DetailSelect} {DetailFrom} {DetailWhere} " +
                              "ORDER BY rc.RealCollectionTime DESC, h.CreateTime, h.HasReceivedID " +
                              "OFFSET @skip ROWS FETCH NEXT @take ROWS ONLY";
        AddFilterParameters(command, request);
        AddParameter(command, "@skip", skip);
        AddParameter(command, "@take", take);

        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            rows.Add(new CollectionDetailRow(
                reader.GetInt32(0),
                reader.GetInt32(1),
                NullableString(reader, 2),
                NullableString(reader, 3),
                reader.IsDBNull(4) ? null : reader.GetDecimal(4),
                NullableString(reader, 5),
                NullableString(reader, 6),
                reader.IsDBNull(7) ? null : reader.GetDateTime(7),
                reader.IsDBNull(8) ? null : reader.GetDateTime(8),
                NullableString(reader, 9),
                NullableString(reader, 10),
                reader.IsDBNull(11) ? null : reader.GetDecimal(11),
                reader.IsDBNull(12) ? null : reader.GetDateTime(12),
                NullableString(reader, 13),
                NullableString(reader, 14),
                NullableString(reader, 15)));
        }

        return new PagedResult<CollectionDetailRow>(rows, total);
    }

    public async Task<decimal> SumMasterAsync(CollectionListRequest request, PermissionService permissions)
    {
        EnsureLookPermission(permissions);
        await using var connection = await OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = $"SELECT ISNULL(SUM(ISNULL(rc.Amount, 0)), 0) {MasterFrom} {MasterWhere}";
        AddFilterParameters(command, request);
        return Convert.ToDecimal(await command.ExecuteScalarAsync());
    }

    public async Task<CollectionLookups> GetLookupsAsync()
    {
        var institutions = await _db.SysInstitutions.AsNoTracking()
            .OrderBy(i => i.Sort).ThenBy(i => i.Name)
            .Select(i => new LookupItem(i.InstitutionId, i.Name))
            .ToListAsync();

        var accounts = await _db.BankAccounts.AsNoTracking()
            .OrderBy(a => a.AccountName)
            .Select(a => new LookupItem(a.AccountId, a.AccountName + " (" + a.AccountNumber + ")"))
            .ToListAsync();

        return new CollectionLookups(institutions, accounts);
    }

    private async Task<SqlConnection> OpenAsync()
    {
        var connection = new SqlConnection(_db.Database.GetConnectionString());
        await connection.OpenAsync();
        return connection;
    }

    private static async Task<int> CountAsync(
        SqlConnection connection, string from, string where, CollectionListRequest request)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = $"SELECT COUNT(*) {from} {where}";
        AddFilterParameters(command, request);
        return Convert.ToInt32(await command.ExecuteScalarAsync());
    }

    private static void AddFilterParameters(SqlCommand command, CollectionListRequest request)
    {
        AddParameter(command, "@kw", string.IsNullOrWhiteSpace(request.Keyword) ? DBNull.Value : request.Keyword.Trim());
        AddParameter(command, "@serial", string.IsNullOrWhiteSpace(request.SerialNumber) ? DBNull.Value : request.SerialNumber.Trim());
        AddParameter(command, "@institution", request.InstitutionId.HasValue ? request.InstitutionId.Value : DBNull.Value);
        AddParameter(command, "@account", request.AccountId.HasValue ? request.AccountId.Value : DBNull.Value);
        AddParameter(command, "@from", request.DateFrom.HasValue ? request.DateFrom.Value.Date : DBNull.Value);
        AddParameter(command, "@to", request.DateTo.HasValue ? request.DateTo.Value.Date.AddDays(1) : DBNull.Value);
        AddParameter(command, "@projectKw", string.IsNullOrWhiteSpace(request.ProjectKeyword) ? DBNull.Value : request.ProjectKeyword.Trim());
    }

    private static void AddParameter(SqlCommand command, string name, object value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value;
        command.Parameters.Add(parameter);
    }

    private static string NullableString(SqlDataReader reader, int ordinal)
        => reader.IsDBNull(ordinal) ? string.Empty : reader.GetString(ordinal);

    private static void EnsureLookPermission(PermissionService permissions)
    {
        if (!permissions.CanLook("004002"))
            throw new UnauthorizedAccessException("没有收款管理模块的查看权限。");
    }
}
