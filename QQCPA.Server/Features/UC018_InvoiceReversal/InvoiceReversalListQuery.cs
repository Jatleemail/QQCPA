using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using QQCPA.Server.Data;
using QQCPA.Server.Features.UC017_Invoice;
using QQCPA.Server.Services;
using QQCPA.Server.Services.Auth;

namespace QQCPA.Server.Features.UC018_InvoiceReversal;

public sealed record InvoiceReversalListRequest(
    string? Keyword,
    int? ContractId,
    short? Status,
    int? CreateUserId,
    DateTime? DateFrom,
    DateTime? DateTo,
    int Skip,
    int Take);

public sealed record InvoiceReversalListRow(
    int ReversalId,
    string Title,
    string OriginalInvoiceTitle,
    decimal Amount,
    string ContractName,
    string CustomerName,
    short Status,
    string StatusName,
    string RedInvoiceNumber,
    string CreateUserName,
    DateTime? CreateTime);

public sealed record InvoiceReversalLookups(
    IReadOnlyList<LookupItem> Contracts,
    IReadOnlyList<LookupItem> Statuses,
    IReadOnlyList<LookupItem> Users);

/// <summary>UC-018 发票冲销列表：服务端分页 + 关键字/合同/状态/申请人/日期筛选。</summary>
public sealed class InvoiceReversalListQuery
{
    private const string FromJoins = """
        FROM Fina_InvoiceReversal r
        LEFT JOIN Fina_Invoice i ON i.InvoiceID = r.OriginalInvoiceID
        LEFT JOIN Sys_Dictionary ds ON ds.TableName = 'Fina_InvoiceState' AND ds.Type = 'Fina_Invoice'
             AND ds.DictionaryID = r.Status
        LEFT JOIN Sys_User su ON su.UserID = r.CreateUserID
        LEFT JOIN Contract_BaseInfo cb ON cb.ContractID = r.ContractID
        LEFT JOIN Cust_Organization co ON co.CustID = i.CustomerID
        """;

    private const string WhereClause = """
        WHERE 1 = 1
          AND (@kw IS NULL
               OR CHARINDEX(@kw, ISNULL(r.Title, '')) > 0
               OR CHARINDEX(@kw, ISNULL(r.Reason, '')) > 0
               OR CHARINDEX(@kw, ISNULL(r.RedInvoiceNumber, '')) > 0)
          AND (@contract IS NULL OR r.ContractID = @contract)
          AND (@status IS NULL OR r.Status = @status)
          AND (@createUser IS NULL OR r.CreateUserID = @createUser)
          AND (@from IS NULL OR r.CreateTime >= @from)
          AND (@to IS NULL OR r.CreateTime < @to)
        """;

    private const string SelectColumns = """
        SELECT r.ReversalID, ISNULL(r.Title, '') AS Title,
               ISNULL(i.Title, '') AS OriginalInvoiceTitle, r.Amount,
               ISNULL(cb.Name, '') AS ContractName, ISNULL(co.Name, '') AS CustomerName,
               r.Status, ISNULL(ds.Name, '') AS StatusName,
               ISNULL(r.RedInvoiceNumber, '') AS RedInvoiceNumber,
               ISNULL(su.Name, '') AS CreateUserName, r.CreateTime
        """;

    private readonly SageLightDbContext _db;

    public InvoiceReversalListQuery(SageLightDbContext db) => _db = db;

    public async Task<PagedResult<InvoiceReversalListRow>> ExecuteAsync(
        InvoiceReversalListRequest request, PermissionService permissions)
    {
        if (!permissions.CanLook("004005"))
            throw new UnauthorizedAccessException("没有发票冲销模块的查看权限。");

        var take = Math.Clamp(request.Take, 1, 100);
        var skip = Math.Max(request.Skip, 0);

        await using var connection = new SqlConnection(_db.Database.GetConnectionString());
        await connection.OpenAsync();

        await using var countCommand = connection.CreateCommand();
        countCommand.CommandText = $"SELECT COUNT(*) {FromJoins} {WhereClause}";
        AddFilterParameters(countCommand, request);
        var total = Convert.ToInt32(await countCommand.ExecuteScalarAsync());

        var rows = new List<InvoiceReversalListRow>();
        await using var command = connection.CreateCommand();
        command.CommandText = $"{SelectColumns} {FromJoins} {WhereClause} " +
                              "ORDER BY r.ReversalID DESC OFFSET @skip ROWS FETCH NEXT @take ROWS ONLY";
        AddFilterParameters(command, request);
        AddParameter(command, "@skip", skip);
        AddParameter(command, "@take", take);

        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            rows.Add(new InvoiceReversalListRow(
                reader.GetInt32(0),
                NullableString(reader, 1),
                NullableString(reader, 2),
                reader.GetDecimal(3),
                NullableString(reader, 4),
                NullableString(reader, 5),
                reader.GetInt16(6),
                NullableString(reader, 7),
                NullableString(reader, 8),
                NullableString(reader, 9),
                reader.IsDBNull(10) ? null : reader.GetDateTime(10)));
        }

        return new PagedResult<InvoiceReversalListRow>(rows, total);
    }

    public async Task<InvoiceReversalLookups> GetLookupsAsync()
    {
        var contracts = await _db.ContractBaseInfos.AsNoTracking()
            .Where(c => c.Name != null)
            .OrderBy(c => c.Name)
            .Select(c => new LookupItem(c.ContractId, c.Name)).ToListAsync();
        var statuses = InvoiceStatusService.Load(_db)
            .Select(d => new LookupItem(d.DictionaryId, d.Name)).ToList();
        var users = await _db.SysUsers.AsNoTracking()
            .Where(u => u.Name != null && u.Name != "")
            .OrderBy(u => u.Name)
            .Select(u => new LookupItem(u.UserId, u.Name)).ToListAsync();

        return new InvoiceReversalLookups(contracts, statuses, users);
    }

    private static void AddFilterParameters(SqlCommand command, InvoiceReversalListRequest request)
    {
        AddParameter(command, "@kw", string.IsNullOrWhiteSpace(request.Keyword) ? DBNull.Value : request.Keyword.Trim());
        AddParameter(command, "@contract", request.ContractId.HasValue ? request.ContractId.Value : DBNull.Value);
        AddParameter(command, "@status", request.Status.HasValue ? request.Status.Value : DBNull.Value);
        AddParameter(command, "@createUser", request.CreateUserId.HasValue ? request.CreateUserId.Value : DBNull.Value);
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
