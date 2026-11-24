using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using System.Data.Common;
using QQCPA.Server.Data;
using QQCPA.Server.Services.Auth;

namespace QQCPA.Server.Features.UC002_CustomerList;

public sealed record CustomerListRow(
    int CustId,
    string Name,
    string CustomerTypeName,
    string ChannelName,
    string SalesName,
    string ConnectionPersonNames,
    string OrganizationTypeName,
    string TradeName,
    string StatusName,
    DateTime? CreateTime);

public sealed record CustomerListRequest(
    string? Keyword,
    short? CustomerType,
    int? Channel,
    int Skip,
    int Take,
    string? Sort = "Name",
    bool Descending = false);

public sealed record PagedResult<T>(IReadOnlyList<T> Items, int TotalCount);

public sealed record LookupItem(int Value, string Text);

/// <summary>
/// UC-002 客户列表（002001）：服务端分页 + 名称/服务类型/销售渠道筛选。
/// 列表口径移植自 WPF CustomerListPage 的 CustomerListSqlBase（字典按 DictionaryID 关联，
/// 联系人/业务人员用 STRING_AGG 集合化）。
/// </summary>
public sealed class CustomerListQuery
{
    private const string FromWhere = """
        FROM Cust_Organization c
        LEFT JOIN Sys_Dictionary d1 ON d1.Type = 'CustomerType' AND d1.DictionaryID = c.CustomerType
        LEFT JOIN Cust_Channel ch ON ch.ChannelID = c.Channel
        LEFT JOIN Sys_Dictionary d2 ON d2.Type = 'OrganizationalType' AND d2.DictionaryID = c.OrganizationType
        LEFT JOIN Sys_Dictionary d3 ON d3.Type = 'Industry' AND d3.DictionaryID = c.Trade
        LEFT JOIN Sys_Dictionary d4 ON d4.Type = 'Status' AND d4.DictionaryID = c.Status
        LEFT JOIN (
            SELECT CustID, STRING_AGG(Name, ', ') AS ContactNames
            FROM Cust_ConnectionPerson
            GROUP BY CustID
        ) cp ON cp.CustID = c.CustID
        OUTER APPLY (
            SELECT STRING_AGG(u.Name, ',') AS Names
            FROM Sys_User u
            WHERE u.UserID IN (SELECT TRY_CAST(s.value AS int) FROM STRING_SPLIT(ISNULL(c.Sales, ''), ',') s)
        ) sales
        WHERE 1 = 1
          AND (@kw IS NULL OR c.Name LIKE '%' + @kw + '%')
          AND (@customerType IS NULL OR c.CustomerType = @customerType)
          AND (@channel IS NULL OR c.Channel = @channel)
        """;

    private const string SelectColumns = """
        SELECT c.CustID, c.Name,
               ISNULL(d1.Name, '') AS CustomerTypeName,
               ISNULL(ch.Name, '') AS ChannelName,
               ISNULL(sales.Names, '') AS SalesName,
               ISNULL(cp.ContactNames, '') AS ConnectionPersonNames,
               ISNULL(d2.Name, '') AS OrganizationTypeName,
               ISNULL(d3.Name, '') AS TradeName,
               ISNULL(d4.Name, '') AS StatusName,
               c.CreateTime
        """;

    private readonly SageLightDbContext _db;

    public CustomerListQuery(SageLightDbContext db) => _db = db;

    public async Task<PagedResult<CustomerListRow>> ExecuteAsync(
        CustomerListRequest request,
        PermissionService permissions)
    {
        if (!permissions.CanLook("002001"))
            throw new UnauthorizedAccessException("没有客户信息模块的查看权限。");

        var take = Math.Clamp(request.Take, 1, 100);
        var skip = Math.Max(request.Skip, 0);

        await using var connection = new SqlConnection(_db.Database.GetConnectionString());
        if (connection.State != System.Data.ConnectionState.Open)
            await connection.OpenAsync();

        var total = await CountAsync(connection, request);
        var rows = new List<CustomerListRow>();

        await using var command = connection.CreateCommand();
        command.CommandText = $"{SelectColumns} {FromWhere} {OrderBy(request.Sort, request.Descending)} " +
                              "OFFSET @skip ROWS FETCH NEXT @take ROWS ONLY";
        AddFilterParameters(command, request);
        AddParameter(command, "@skip", skip);
        AddParameter(command, "@take", take);

        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            rows.Add(new CustomerListRow(
                reader.GetInt32(0),
                reader.GetString(1),
                NullableString(reader, 2),
                NullableString(reader, 3),
                NullableString(reader, 4),
                NullableString(reader, 5),
                NullableString(reader, 6),
                NullableString(reader, 7),
                NullableString(reader, 8),
                reader.IsDBNull(9) ? null : reader.GetDateTime(9)));
        }

        return new PagedResult<CustomerListRow>(rows, total);
    }

    public async Task<IReadOnlyList<LookupItem>> GetCustomerTypesAsync()
    {
        await using var connection = new SqlConnection(_db.Database.GetConnectionString());
        if (connection.State != System.Data.ConnectionState.Open)
            await connection.OpenAsync();

        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT DictionaryID, Name
            FROM Sys_Dictionary
            WHERE Type = 'CustomerType'
            ORDER BY Sort, Name
            """;

        var items = new List<LookupItem>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            items.Add(new LookupItem(reader.GetInt16(0), reader.GetString(1)));
        return items;
    }

    public async Task<IReadOnlyList<LookupItem>> GetChannelsAsync()
    {
        await using var connection = new SqlConnection(_db.Database.GetConnectionString());
        if (connection.State != System.Data.ConnectionState.Open)
            await connection.OpenAsync();

        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT ChannelID, Name FROM Cust_Channel ORDER BY Name";

        var items = new List<LookupItem>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            items.Add(new LookupItem(reader.GetInt32(0), reader.GetString(1)));
        return items;
    }

    private static async Task<int> CountAsync(DbConnection connection, CustomerListRequest request)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = $"SELECT COUNT(*) {FromWhere}";
        AddFilterParameters(command, request);
        return Convert.ToInt32(await command.ExecuteScalarAsync());
    }

    private static void AddFilterParameters(DbCommand command, CustomerListRequest request)
    {
        AddParameter(command, "@kw", string.IsNullOrWhiteSpace(request.Keyword) ? DBNull.Value : request.Keyword.Trim());
        AddParameter(command, "@customerType", request.CustomerType.HasValue ? request.CustomerType.Value : DBNull.Value);
        AddParameter(command, "@channel", request.Channel.HasValue ? request.Channel.Value : DBNull.Value);
    }

    private static void AddParameter(DbCommand command, string name, object value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value;
        command.Parameters.Add(parameter);
    }

    private static string OrderBy(string? sort, bool descending)
    {
        var column = sort switch
        {
            "CreateTime" => "c.CreateTime",
            "CustomerTypeName" => "d1.Name",
            "ChannelName" => "ch.Name",
            "StatusName" => "d4.Name",
            _ => "c.Name",
        };

        return $"ORDER BY {column} {(descending ? "DESC" : "ASC")}, c.CustID";
    }

    private static string NullableString(DbDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? string.Empty : reader.GetString(ordinal);
}
