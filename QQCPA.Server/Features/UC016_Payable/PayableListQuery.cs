using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using QQCPA.Server.Data;
using QQCPA.Server.Services;
using QQCPA.Server.Services.Auth;

namespace QQCPA.Server.Features.UC016_Payable;

public sealed record PayableListRequest(
    string? Keyword,
    string? SerialNumber,
    byte? InstitutionId,
    int? AccountId,
    DateTime? DateFrom,
    DateTime? DateTo,
    string? ProjectKeyword,
    int Skip,
    int Take);

public sealed record PayableMasterRow(
    int RealPayableId,
    string Title,
    decimal? Amount,
    string WayName,
    DateTime? PayableTime,
    string InstitutionName,
    string AccountInfo,
    string SerialNumber,
    string PayableTarget);

public sealed record PayableDetailRow(
    int HasPayableId,
    int RealPayableId,
    string Number,
    string Title,
    decimal? Amount,
    string ContractName,
    string ProjectName,
    string PayTypeName,
    string Description,
    string RealPayableTitle,
    decimal? RealPayableAmount,
    DateTime? PayableTime,
    string WayName,
    string InstitutionName,
    string AccountInfo,
    string SerialNumber,
    string PayableTarget);

public sealed record PayableLookups(
    IReadOnlyList<LookupItem> Institutions,
    IReadOnlyList<LookupItem> Accounts,
    IReadOnlyList<LookupItem> PayWays,
    IReadOnlyList<LookupItem> PayTypes);

/// <summary>UC-016 付款管理列表：实付主单 + 已付明细，服务端分页。</summary>
public sealed class PayableListQuery
{
    private const string MasterFrom = """
        FROM Fina_RealPayable rp
        LEFT JOIN Sys_Dictionary dw ON dw.TableName = 'Fina_RealPayable' AND dw.Type = 'RealPayableWay'
             AND dw.DictionaryID = rp.RealPayableWay
        LEFT JOIN Sys_Institution si ON si.InstitutionID = rp.InstitutionID
        LEFT JOIN BankAccount ba ON ba.AccountID = rp.AccountID
        """;

    private const string MasterWhere = """
        WHERE 1 = 1
          AND (@kw IS NULL OR CHARINDEX(@kw, ISNULL(rp.Title, '')) > 0)
          AND (@serial IS NULL OR CHARINDEX(@serial, ISNULL(rp.SerialNumber, '')) > 0)
          AND (@institution IS NULL OR rp.InstitutionID = @institution)
          AND (@account IS NULL OR rp.AccountID = @account)
          AND (@from IS NULL OR rp.PayableTime >= @from)
          AND (@to IS NULL OR rp.PayableTime < @to)
        """;

    private const string MasterSelect = """
        SELECT rp.RealPayableID, ISNULL(rp.Title, '') AS Title, rp.Amount,
               ISNULL(dw.Name, '') AS WayName, rp.PayableTime,
               ISNULL(si.Name, '') AS InstitutionName,
               ISNULL(ba.AccountName + ' (' + ba.AccountNumber + ')', '') AS AccountInfo,
               ISNULL(rp.SerialNumber, '') AS SerialNumber,
               ISNULL(rp.PayableTarget, '') AS PayableTarget
        """;

    private const string DetailFrom = """
        FROM Fina_HasPayable h
        JOIN Fina_RealPayable rp ON rp.RealPayableID = h.RealPayableID
        LEFT JOIN Contract_BaseInfo c ON c.ContractID = h.ContractID
        LEFT JOIN Proj_BaseInfo p ON p.ProjectID = h.ProjectID
        LEFT JOIN Sys_Dictionary ht ON ht.TableName = 'Fina_HasPayableType' AND ht.Type = 'HasPayableType'
             AND ht.DictionaryID = h.HasPayableType
        LEFT JOIN Sys_Dictionary dw ON dw.TableName = 'Fina_RealPayable' AND dw.Type = 'RealPayableWay'
             AND dw.DictionaryID = rp.RealPayableWay
        LEFT JOIN Sys_Institution si ON si.InstitutionID = rp.InstitutionID
        LEFT JOIN BankAccount ba ON ba.AccountID = rp.AccountID
        """;

    private const string DetailWhere = """
        WHERE 1 = 1
          AND (@kw IS NULL OR CHARINDEX(@kw, ISNULL(rp.Title, '')) > 0)
          AND (@serial IS NULL OR CHARINDEX(@serial, ISNULL(rp.SerialNumber, '')) > 0)
          AND (@institution IS NULL OR rp.InstitutionID = @institution)
          AND (@account IS NULL OR rp.AccountID = @account)
          AND (@from IS NULL OR rp.PayableTime >= @from)
          AND (@to IS NULL OR rp.PayableTime < @to)
          AND (@projectKw IS NULL
               OR CHARINDEX(@projectKw, ISNULL(p.Name, '')) > 0
               OR CHARINDEX(@projectKw, ISNULL(p.ProjectNumber, '')) > 0)
        """;

    private const string DetailSelect = """
        SELECT h.HasPayableID, h.RealPayableID, ISNULL(h.HasPayableNumber, '') AS Number,
               ISNULL(h.Title, '') AS Title, h.Amount,
               ISNULL(c.Name, '') AS ContractName, ISNULL(p.Name, '') AS ProjectName,
               ISNULL(ht.Name, '') AS PayTypeName, ISNULL(h.Description, '') AS Description,
               ISNULL(rp.Title, '') AS RealPayableTitle, rp.Amount AS RealPayableAmount,
               rp.PayableTime, ISNULL(dw.Name, '') AS WayName,
               ISNULL(si.Name, '') AS InstitutionName,
               ISNULL(ba.AccountName + ' (' + ba.AccountNumber + ')', '') AS AccountInfo,
               ISNULL(rp.SerialNumber, '') AS SerialNumber,
               ISNULL(rp.PayableTarget, '') AS PayableTarget
        """;

    private readonly SageLightDbContext _db;

    public PayableListQuery(SageLightDbContext db) => _db = db;

    public async Task<PagedResult<PayableMasterRow>> ExecuteMasterAsync(
        PayableListRequest request, PermissionService permissions)
    {
        EnsureLookPermission(permissions);
        var take = Math.Clamp(request.Take, 1, 100);
        var skip = Math.Max(request.Skip, 0);

        await using var connection = await OpenAsync();
        var total = await CountAsync(connection, MasterFrom, MasterWhere, request);

        var rows = new List<PayableMasterRow>();
        await using var command = connection.CreateCommand();
        command.CommandText = $"{MasterSelect} {MasterFrom} {MasterWhere} " +
                              "ORDER BY rp.PayableTime DESC, rp.RealPayableID DESC " +
                              "OFFSET @skip ROWS FETCH NEXT @take ROWS ONLY";
        AddFilterParameters(command, request);
        AddParameter(command, "@skip", skip);
        AddParameter(command, "@take", take);

        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            rows.Add(new PayableMasterRow(
                reader.GetInt32(0), NullableString(reader, 1),
                reader.IsDBNull(2) ? null : reader.GetDecimal(2),
                NullableString(reader, 3),
                reader.IsDBNull(4) ? null : reader.GetDateTime(4),
                NullableString(reader, 5), NullableString(reader, 6),
                NullableString(reader, 7), NullableString(reader, 8)));
        }

        return new PagedResult<PayableMasterRow>(rows, total);
    }

    public async Task<PagedResult<PayableDetailRow>> ExecuteDetailsAsync(
        PayableListRequest request, PermissionService permissions)
    {
        EnsureLookPermission(permissions);
        var take = Math.Clamp(request.Take, 1, 100);
        var skip = Math.Max(request.Skip, 0);

        await using var connection = await OpenAsync();
        var total = await CountAsync(connection, DetailFrom, DetailWhere, request);

        var rows = new List<PayableDetailRow>();
        await using var command = connection.CreateCommand();
        command.CommandText = $"{DetailSelect} {DetailFrom} {DetailWhere} " +
                              "ORDER BY rp.PayableTime DESC, h.CreateTime, h.HasPayableID " +
                              "OFFSET @skip ROWS FETCH NEXT @take ROWS ONLY";
        AddFilterParameters(command, request);
        AddParameter(command, "@skip", skip);
        AddParameter(command, "@take", take);

        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            rows.Add(new PayableDetailRow(
                reader.GetInt32(0), reader.GetInt32(1),
                NullableString(reader, 2), NullableString(reader, 3),
                reader.IsDBNull(4) ? null : reader.GetDecimal(4),
                NullableString(reader, 5), NullableString(reader, 6), NullableString(reader, 7),
                NullableString(reader, 8), NullableString(reader, 9),
                reader.IsDBNull(10) ? null : reader.GetDecimal(10),
                reader.IsDBNull(11) ? null : reader.GetDateTime(11),
                NullableString(reader, 12), NullableString(reader, 13),
                NullableString(reader, 14), NullableString(reader, 15), NullableString(reader, 16)));
        }

        return new PagedResult<PayableDetailRow>(rows, total);
    }

    public async Task<decimal> SumMasterAsync(PayableListRequest request, PermissionService permissions)
    {
        EnsureLookPermission(permissions);
        await using var connection = await OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = $"SELECT ISNULL(SUM(ISNULL(rp.Amount, 0)), 0) {MasterFrom} {MasterWhere}";
        AddFilterParameters(command, request);
        return Convert.ToDecimal(await command.ExecuteScalarAsync());
    }

    public async Task<PayableLookups> GetLookupsAsync()
    {
        var institutions = await _db.SysInstitutions.AsNoTracking()
            .OrderBy(i => i.Sort).ThenBy(i => i.Name)
            .Select(i => new LookupItem(i.InstitutionId, i.Name)).ToListAsync();
        var accounts = await _db.BankAccounts.AsNoTracking()
            .OrderBy(a => a.AccountName)
            .Select(a => new LookupItem(a.AccountId, a.AccountName + " (" + a.AccountNumber + ")"))
            .ToListAsync();
        var payWays = await _db.SysDictionaries.AsNoTracking()
            .Where(d => d.TableName == "Fina_RealPayable" && d.Type == "RealPayableWay")
            .OrderBy(d => d.Sort)
            .Select(d => new LookupItem(d.DictionaryId, d.Name)).ToListAsync();
        var payTypes = await _db.SysDictionaries.AsNoTracking()
            .Where(d => d.TableName == "Fina_HasPayableType" && d.Type == "HasPayableType")
            .OrderBy(d => d.Sort)
            .Select(d => new LookupItem(d.DictionaryId, d.Name)).ToListAsync();

        return new PayableLookups(institutions, accounts, payWays, payTypes);
    }

    private async Task<SqlConnection> OpenAsync()
    {
        var connection = new SqlConnection(_db.Database.GetConnectionString());
        await connection.OpenAsync();
        return connection;
    }

    private static async Task<int> CountAsync(
        SqlConnection connection, string from, string where, PayableListRequest request)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = $"SELECT COUNT(*) {from} {where}";
        AddFilterParameters(command, request);
        return Convert.ToInt32(await command.ExecuteScalarAsync());
    }

    private static void AddFilterParameters(SqlCommand command, PayableListRequest request)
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
        if (!permissions.CanLook("004004"))
            throw new UnauthorizedAccessException("没有付款管理模块的查看权限。");
    }
}
