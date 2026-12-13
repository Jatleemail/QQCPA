using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using QQCPA.Server.Data;
using QQCPA.Server.Services;
using QQCPA.Server.Services.Auth;

namespace QQCPA.Server.Features.UC017_Invoice;

public sealed record InvoiceListRequest(
    string? Keyword,
    int? ContractId,
    byte? InstitutionId,
    int? CustomerId,
    short? Status,
    int? InvoicingUserId,
    DateTime? DateFrom,
    DateTime? DateTo,
    int Skip,
    int Take);

public sealed record InvoiceListRow(
    int InvoiceId,
    string Title,
    decimal? Amount,
    string ContractName,
    string InstitutionName,
    string CustomerName,
    string InvoicingUserName,
    short Status,
    string StatusName,
    string InvoiceNumber,
    string InvoiceCode,
    DateTime? InvoiceDate);

public sealed record InvoiceLookups(
    IReadOnlyList<LookupItem> Contracts,
    IReadOnlyList<LookupItem> Institutions,
    IReadOnlyList<LookupItem> Customers,
    IReadOnlyList<LookupItem> Statuses,
    IReadOnlyList<LookupItem> Users);

/// <summary>UC-017 发票列表：服务端分页 + 客户端筛选（修正 WPF 筛选不生效）。</summary>
public sealed class InvoiceListQuery
{
    private const string FromJoins = """
        FROM Fina_Invoice i
        LEFT JOIN Sys_Dictionary ds ON ds.TableName = 'Fina_InvoiceState' AND ds.Type = 'Fina_Invoice'
             AND ds.DictionaryID = i.Status
        LEFT JOIN Sys_Institution si ON si.InstitutionID = i.InstitutionID
        LEFT JOIN Cust_Organization co ON co.CustID = i.CustomerID
        LEFT JOIN Contract_BaseInfo cb ON cb.ContractID = i.ContractID
        LEFT JOIN Sys_User su ON su.UserID = i.InvoicingUser
        """;

    private const string WhereClause = """
        WHERE 1 = 1
          AND (@kw IS NULL
               OR CHARINDEX(@kw, ISNULL(i.Title, '')) > 0
               OR CHARINDEX(@kw, ISNULL(i.InvoiceNumber, '')) > 0
               OR CHARINDEX(@kw, ISNULL(i.InvoiceCode, '')) > 0)
          AND (@contract IS NULL OR i.ContractID = @contract)
          AND (@institution IS NULL OR i.InstitutionID = @institution)
          AND (@customer IS NULL OR i.CustomerID = @customer)
          AND (@status IS NULL OR i.Status = @status)
          AND (@invoicingUser IS NULL OR i.InvoicingUser = @invoicingUser)
          AND (@from IS NULL OR i.InvoiceDate >= @from)
          AND (@to IS NULL OR i.InvoiceDate < @to)
        """;

    private const string SelectColumns = """
        SELECT i.InvoiceID, ISNULL(i.Title, '') AS Title, i.Amount,
               ISNULL(cb.Name, '') AS ContractName, ISNULL(si.Name, '') AS InstitutionName,
               ISNULL(co.Name, '') AS CustomerName, ISNULL(su.Name, '') AS InvoicingUserName,
               i.Status, ISNULL(ds.Name, '') AS StatusName,
               ISNULL(i.InvoiceNumber, '') AS InvoiceNumber,
               ISNULL(i.InvoiceCode, '') AS InvoiceCode, i.InvoiceDate
        """;

    private readonly SageLightDbContext _db;

    public InvoiceListQuery(SageLightDbContext db) => _db = db;

    public async Task<PagedResult<InvoiceListRow>> ExecuteAsync(
        InvoiceListRequest request, PermissionService permissions)
    {
        if (!permissions.CanLook("004003"))
            throw new UnauthorizedAccessException("没有发票管理模块的查看权限。");

        var take = Math.Clamp(request.Take, 1, 100);
        var skip = Math.Max(request.Skip, 0);

        await using var connection = new SqlConnection(_db.Database.GetConnectionString());
        await connection.OpenAsync();

        await using var countCommand = connection.CreateCommand();
        countCommand.CommandText = $"SELECT COUNT(*) {FromJoins} {WhereClause}";
        AddFilterParameters(countCommand, request);
        var total = Convert.ToInt32(await countCommand.ExecuteScalarAsync());

        var rows = new List<InvoiceListRow>();
        await using var command = connection.CreateCommand();
        command.CommandText = $"{SelectColumns} {FromJoins} {WhereClause} " +
                              "ORDER BY i.CreateTime DESC, i.InvoiceID DESC " +
                              "OFFSET @skip ROWS FETCH NEXT @take ROWS ONLY";
        AddFilterParameters(command, request);
        AddParameter(command, "@skip", skip);
        AddParameter(command, "@take", take);

        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            rows.Add(new InvoiceListRow(
                reader.GetInt32(0),
                NullableString(reader, 1),
                reader.IsDBNull(2) ? null : reader.GetDecimal(2),
                NullableString(reader, 3),
                NullableString(reader, 4),
                NullableString(reader, 5),
                NullableString(reader, 6),
                reader.GetInt16(7),
                NullableString(reader, 8),
                NullableString(reader, 9),
                NullableString(reader, 10),
                reader.IsDBNull(11) ? null : reader.GetDateTime(11)));
        }

        return new PagedResult<InvoiceListRow>(rows, total);
    }

    public async Task<InvoiceLookups> GetLookupsAsync()
    {
        var contracts = await _db.ContractBaseInfos.AsNoTracking()
            .Where(c => c.Name != null)
            .OrderBy(c => c.Name)
            .Select(c => new LookupItem(c.ContractId, c.Name)).ToListAsync();
        var institutions = await _db.SysInstitutions.AsNoTracking()
            .OrderBy(i => i.Sort).ThenBy(i => i.Name)
            .Select(i => new LookupItem(i.InstitutionId, i.Name)).ToListAsync();
        var customers = await _db.CustOrganizations.AsNoTracking()
            .Where(c => c.Name != null)
            .OrderBy(c => c.Name)
            .Select(c => new LookupItem(c.CustId, c.Name)).ToListAsync();
        var statuses = InvoiceStatusService.Load(_db)
            .Select(d => new LookupItem(d.DictionaryId, d.Name)).ToList();
        var users = await _db.SysUsers.AsNoTracking()
            .Where(u => u.Name != null && u.Name != "")
            .OrderBy(u => u.Name)
            .Select(u => new LookupItem(u.UserId, u.Name)).ToListAsync();

        return new InvoiceLookups(contracts, institutions, customers, statuses, users);
    }

    private static void AddFilterParameters(SqlCommand command, InvoiceListRequest request)
    {
        AddParameter(command, "@kw", string.IsNullOrWhiteSpace(request.Keyword) ? DBNull.Value : request.Keyword.Trim());
        AddParameter(command, "@contract", request.ContractId.HasValue ? request.ContractId.Value : DBNull.Value);
        AddParameter(command, "@institution", request.InstitutionId.HasValue ? request.InstitutionId.Value : DBNull.Value);
        AddParameter(command, "@customer", request.CustomerId.HasValue ? request.CustomerId.Value : DBNull.Value);
        AddParameter(command, "@status", request.Status.HasValue ? request.Status.Value : DBNull.Value);
        AddParameter(command, "@invoicingUser", request.InvoicingUserId.HasValue ? request.InvoicingUserId.Value : DBNull.Value);
        AddParameter(command, "@from", request.DateFrom.HasValue ? request.DateFrom.Value.Date : DBNull.Value);
        AddParameter(command, "@to", request.DateTo.HasValue ? request.DateTo.Value.Date.AddDays(1) : DBNull.Value);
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
}
