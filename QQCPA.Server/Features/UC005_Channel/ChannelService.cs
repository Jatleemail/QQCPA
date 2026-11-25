using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using QQCPA.Server.Data;
using QQCPA.Server.Data.Entities;
using QQCPA.Server.Services;
using QQCPA.Server.Services.Auth;

namespace QQCPA.Server.Features.UC005_Channel;

public sealed record ChannelListRow(
    int ChannelId,
    string Name,
    string SalesName,
    string StatusName,
    string OrganizationTypeName,
    string SourceName,
    string Des);

public sealed record ChannelListRequest(
    string? Keyword,
    IReadOnlyList<int>? OrganizationTypes,
    IReadOnlyList<int>? Sources,
    int? SalesUserId,
    int Skip,
    int Take);

public sealed class ChannelEditModel
{
    public int ChannelId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Sales { get; set; }
    public int? Status { get; set; }
    public int? OrganizationType { get; set; }
    public int? Source { get; set; }
    public DateTime? FoundTime { get; set; }
    public string? Des { get; set; }
}

public sealed record ChannelLookups(
    IReadOnlyList<LookupItem> Statuses,
    IReadOnlyList<LookupItem> OrganizationTypes,
    IReadOnlyList<LookupItem> Sources,
    IReadOnlyList<LookupItem> Users);

public enum SaveChannelStatus
{
    Ok,
    NameRequired,
    NameTooLong,
    DuplicateName,
    Forbidden,
    ChannelNotFound,
}

public sealed record SaveChannelResult(SaveChannelStatus Status, int ChannelId = 0);

public enum DeleteChannelStatus
{
    Ok,
    Forbidden,
    NotFound,
    Referenced,
}

/// <summary>
/// UC-005 渠道维护：列表（名称/组织形式/来源/业务人员筛选）、新建、编辑、删除。
/// 删除前检查客户、项目、合同三处引用。
/// </summary>
public sealed class ChannelService
{
    private const string FromWhere = """
        FROM Cust_Channel ch
        LEFT JOIN Sys_Dictionary d1 ON d1.TableName = 'Cust_Channel' AND d1.Type = 'Status' AND d1.DictionaryID = ch.Status
        LEFT JOIN Sys_Dictionary d2 ON d2.TableName = 'Cust_Channel' AND d2.Type = 'OrganizationalType' AND d2.DictionaryID = ch.OrganizationType
        LEFT JOIN Sys_Dictionary d3 ON d3.TableName = 'Cust_Channel' AND d3.Type = 'CustomerSource' AND d3.DictionaryID = ch.Source
        OUTER APPLY (
            SELECT STRING_AGG(u.Name, ',') AS Names
            FROM Sys_User u
            WHERE u.UserID IN (SELECT TRY_CAST(s.value AS int) FROM STRING_SPLIT(ISNULL(ch.Sales, ''), ',') s)
        ) sales
        WHERE 1 = 1
          AND (@kw IS NULL OR ch.Name LIKE '%' + @kw + '%')
          AND (@orgTypes IS NULL OR ch.OrganizationType IN (SELECT TRY_CAST(s.value AS smallint) FROM STRING_SPLIT(@orgTypes, ',') s))
          AND (@sources IS NULL OR ch.Source IN (SELECT TRY_CAST(s.value AS smallint) FROM STRING_SPLIT(@sources, ',') s))
          AND (@salesUserId IS NULL OR ',' + ISNULL(ch.Sales, '') + ',' LIKE '%,' + CAST(@salesUserId AS varchar(20)) + ',%')
        """;

    private const string SelectColumns = """
        SELECT ch.ChannelID, ch.Name,
               ISNULL(sales.Names, '') AS SalesName,
               ISNULL(d1.Name, '') AS StatusName,
               ISNULL(d2.Name, '') AS OrganizationTypeName,
               ISNULL(d3.Name, '') AS SourceName,
               ISNULL(ch.Des, '') AS Des
        """;

    private readonly SageLightDbContext _db;
    private readonly AuditLogService _audit;

    public ChannelService(SageLightDbContext db, AuditLogService audit)
    {
        _db = db;
        _audit = audit;
    }

    public async Task<PagedResult<ChannelListRow>> GetListAsync(
        ChannelListRequest request, PermissionService permissions)
    {
        if (!permissions.CanLook("002004"))
            throw new UnauthorizedAccessException("没有销售渠道模块的查看权限。");

        var take = Math.Clamp(request.Take, 1, 100);
        var skip = Math.Max(request.Skip, 0);

        await using var connection = new SqlConnection(_db.Database.GetConnectionString());
        await connection.OpenAsync();

        var total = await CountAsync(connection, request);
        var rows = new List<ChannelListRow>();

        await using var command = connection.CreateCommand();
        command.CommandText = $"{SelectColumns} {FromWhere} ORDER BY ch.Name, ch.ChannelID " +
                              "OFFSET @skip ROWS FETCH NEXT @take ROWS ONLY";
        AddFilterParameters(command, request);
        AddParameter(command, "@skip", skip);
        AddParameter(command, "@take", take);

        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            rows.Add(new ChannelListRow(
                reader.GetInt32(0),
                reader.GetString(1),
                NullableString(reader, 2),
                NullableString(reader, 3),
                NullableString(reader, 4),
                NullableString(reader, 5),
                NullableString(reader, 6)));
        }

        return new PagedResult<ChannelListRow>(rows, total);
    }

    public async Task<ChannelLookups> GetLookupsAsync()
    {
        var dictionaries = await _db.SysDictionaries.AsNoTracking()
            .Where(d => d.TableName == "Cust_Channel"
                        && (d.Type == "Status" || d.Type == "OrganizationalType" || d.Type == "CustomerSource"))
            .OrderBy(d => d.Sort).ThenBy(d => d.Name)
            .ToListAsync();

        IReadOnlyList<LookupItem> For(string type) => dictionaries
            .Where(d => d.Type == type)
            .Select(d => new LookupItem(d.DictionaryId, d.Name))
            .ToList();

        var users = await _db.SysUsers.AsNoTracking()
            .Where(u => u.Status != 29)
            .OrderBy(u => u.Name)
            .Select(u => new LookupItem(u.UserId, u.Name))
            .ToListAsync();

        return new ChannelLookups(
            For("Status"), For("OrganizationalType"), For("CustomerSource"), users);
    }

    public async Task<ChannelEditModel?> LoadAsync(int channelId)
    {
        var entity = await _db.CustChannels.AsNoTracking()
            .FirstOrDefaultAsync(c => c.ChannelId == channelId);
        if (entity is null) return null;

        return new ChannelEditModel
        {
            ChannelId = entity.ChannelId,
            Name = entity.Name ?? string.Empty,
            Sales = entity.Sales,
            Status = entity.Status,
            OrganizationType = entity.OrganizationType,
            Source = entity.Source,
            FoundTime = entity.FoundTime,
            Des = entity.Des,
        };
    }

    public async Task<SaveChannelResult> SaveAsync(
        ChannelEditModel model, PermissionService permissions, int userId)
    {
        var isNew = model.ChannelId == 0;
        var allowed = isNew ? permissions.CanCreate("002004") : permissions.CanModify("002004");
        if (!allowed) return new SaveChannelResult(SaveChannelStatus.Forbidden);

        var name = (model.Name ?? string.Empty).Trim();
        if (name.Length == 0) return new SaveChannelResult(SaveChannelStatus.NameRequired);
        if (name.Length > 50) return new SaveChannelResult(SaveChannelStatus.NameTooLong);

        var duplicate = await _db.CustChannels.AsNoTracking()
            .AnyAsync(c => c.Name == name && c.ChannelId != model.ChannelId);
        if (duplicate) return new SaveChannelResult(SaveChannelStatus.DuplicateName);

        CustChannel entity;
        if (isNew)
        {
            entity = new CustChannel
            {
                Name = name,
                CreateTime = DateTime.Now,
                CreateUserId = userId,
            };
            _db.CustChannels.Add(entity);
        }
        else
        {
            var existing = await _db.CustChannels.FirstOrDefaultAsync(c => c.ChannelId == model.ChannelId);
            if (existing is null) return new SaveChannelResult(SaveChannelStatus.ChannelNotFound);
            entity = existing;
            entity.Name = name;
        }

        entity.Sales = model.Sales;
        entity.Status = (short?)model.Status;
        entity.OrganizationType = (short?)model.OrganizationType;
        entity.Source = (short?)model.Source;
        entity.FoundTime = model.FoundTime;
        entity.Des = model.Des;

        await _db.SaveChangesAsync();
        _db.ChangeTracker.Clear();
        await _audit.WriteAsync(userId, "销售渠道", isNew ? "新建" : "修改", $"渠道 {name}");

        return new SaveChannelResult(SaveChannelStatus.Ok, entity.ChannelId);
    }

    public async Task<DeleteChannelStatus> DeleteAsync(
        int channelId, PermissionService permissions, int userId)
    {
        if (!permissions.CanDelete("002004"))
            return DeleteChannelStatus.Forbidden;

        var entity = await _db.CustChannels.FirstOrDefaultAsync(c => c.ChannelId == channelId);
        if (entity is null) return DeleteChannelStatus.NotFound;

        var ownsTransaction = _db.Database.CurrentTransaction is null;
        await using var transaction = ownsTransaction
            ? await _db.Database.BeginTransactionAsync()
            : null;

        try
        {
            var referenced = await IsReferencedAsync(channelId);
            if (referenced)
            {
                if (ownsTransaction) await transaction!.RollbackAsync();
                return DeleteChannelStatus.Referenced;
            }

            _db.CustChannels.Remove(entity);
            await _db.SaveChangesAsync();

            if (ownsTransaction)
                await transaction!.CommitAsync();

            await _audit.WriteAsync(userId, "销售渠道", "删除", $"渠道 {entity.Name}");
            return DeleteChannelStatus.Ok;
        }
        catch
        {
            if (ownsTransaction) await transaction!.RollbackAsync();
            throw;
        }
    }

    private async Task<bool> IsReferencedAsync(int channelId)
    {
        var result = await _db.Database.SqlQuery<int>($"""
            SELECT CASE WHEN
                EXISTS (SELECT 1 FROM Cust_Organization WHERE Channel = {channelId})
                OR EXISTS (SELECT 1 FROM Proj_BaseInfo WHERE ChannelID = {channelId})
                OR EXISTS (SELECT 1 FROM Contract_BaseInfo WHERE ChannelID = {channelId})
            THEN 1 ELSE 0 END AS Value
            """).SingleAsync();

        return result == 1;
    }

    private static async Task<int> CountAsync(SqlConnection connection, ChannelListRequest request)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = $"SELECT COUNT(*) {FromWhere}";
        AddFilterParameters(command, request);
        return Convert.ToInt32(await command.ExecuteScalarAsync());
    }

    private static void AddFilterParameters(SqlCommand command, ChannelListRequest request)
    {
        AddParameter(command, "@kw", string.IsNullOrWhiteSpace(request.Keyword) ? DBNull.Value : request.Keyword.Trim());
        AddParameter(command, "@orgTypes", request.OrganizationTypes is { Count: > 0 }
            ? string.Join(",", request.OrganizationTypes)
            : DBNull.Value);
        AddParameter(command, "@sources", request.Sources is { Count: > 0 }
            ? string.Join(",", request.Sources)
            : DBNull.Value);
        AddParameter(command, "@salesUserId", request.SalesUserId.HasValue ? request.SalesUserId.Value : DBNull.Value);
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
