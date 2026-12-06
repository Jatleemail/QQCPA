using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using QQCPA.Server.Data;

namespace QQCPA.Server.Features.UC012_ProjectDetail;

/// <summary>项目详情页头部 + 基本信息只读展示（移植 WPF ProjectWindow Row1 摘要栏 + 基本信息 Tab 的展示口径）。</summary>
public sealed record ProjectDetailView(
    int ProjectId,
    string Name,
    string ProjectNumber,
    short Status,
    string Annual,
    string ServiceTypeName,
    string SubServiceTypeName,
    string InstitutionName,
    string DepartmentName,
    string ReferenceName,
    string PmUserName,
    string SalesUserName,
    string AssistantUserNames,
    string CustomerNames,
    string ServiceTargetNames,
    string WorkMethodName,
    string ContractNumber,
    DateTime? CreateTime,
    DateTime? BeginTime,
    DateTime? CompleteTime,
    DateTime? FinishTime,
    string TransationGuid,
    int CreateUserId,
    int ServiceTypeId,
    int ContractId);

public sealed class ProjectDetailQuery
{
    private readonly SageLightDbContext _db;

    public ProjectDetailQuery(SageLightDbContext db) => _db = db;

    public async Task<ProjectDetailView?> LoadAsync(int projectId)
    {
        await using var connection = new SqlConnection(_db.Database.GetConnectionString());
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT
                p.ProjectID,
                ISNULL(p.Name, '') AS Name,
                ISNULL(p.ProjectNumber, '') AS ProjectNumber,
                p.Status,
                ISNULL(p.Annual, '') AS Annual,
                ISNULL(st.Name, '') AS ServiceTypeName,
                ISNULL(sub.Name, '') AS SubServiceTypeName,
                ISNULL(inst.Name, '') AS InstitutionName,
                ISNULL(org.Name, '') AS DepartmentName,
                ISNULL(refn.Name, '') AS ReferenceName,
                ISNULL(pm.Name, '') AS PmUserName,
                ISNULL(sales.Name, '') AS SalesUserName,
                ISNULL(assist.Names, '') AS AssistantUserNames,
                ISNULL(cust.Names, '') AS CustomerNames,
                ISNULL(targets.Names, '') AS ServiceTargetNames,
                ISNULL(wm.Name, '') AS WorkMethodName,
                ISNULL(c.ContractNumber, '') AS ContractNumber,
                p.CreateTime,
                p.BeginTime,
                p.CompleteTime,
                p.FinishTime,
                ISNULL(p.TransationGUID, '') AS TransationGuid,
                ISNULL(p.CreateUserID, 0) AS CreateUserId,
                ISNULL(p.ServiceTypeID, 0) AS ServiceTypeId,
                ISNULL(p.ContractID, 0) AS ContractId
            FROM Proj_BaseInfo p
            LEFT JOIN Sys_FileDictionary st ON st.FileDictionaryID = p.ServiceTypeID
            LEFT JOIN Sys_FileDictionary sub ON sub.FileDictionaryID = p.SubServiceTypeID
            LEFT JOIN Sys_Institution inst ON inst.InstitutionID = p.InstitutionID
            LEFT JOIN Sys_Organization org ON org.Name = p.OrganizationID
            LEFT JOIN Sys_ReferenceNumber refn ON refn.ReferenceID = p.ReferenceID
            LEFT JOIN Sys_User pm ON pm.UserID = p.PMUserID
            LEFT JOIN Sys_User sales ON sales.UserID = p.SalesUserID
            LEFT JOIN Sys_ProjectDictionary wm ON wm.ProjectDictionaryID = p.WorkMethod AND wm.ProjectDictionary = 'WorkMethod'
            LEFT JOIN Contract_BaseInfo c ON c.ContractID = p.ContractID
            OUTER APPLY (
                SELECT STRING_AGG(u.Name, ',') AS Names
                FROM Sys_User u
                WHERE u.UserID IN (SELECT TRY_CAST(s.value AS int)
                                   FROM STRING_SPLIT(ISNULL(p.AssistantUserIDs, ''), ',') s)
            ) assist
            OUTER APPLY (
                SELECT STRING_AGG(c.Name, ',') AS Names
                FROM Cust_Organization c
                WHERE c.CustID IN (SELECT TRY_CAST(s.value AS int)
                                   FROM STRING_SPLIT(ISNULL(p.CustomerIDs, ''), ',') s)
            ) cust
            OUTER APPLY (
                SELECT STRING_AGG(c.Name, ',') AS Names
                FROM Cust_Organization c
                WHERE c.CustID IN (SELECT TRY_CAST(s.value AS int)
                                   FROM STRING_SPLIT(ISNULL(p.ServiceTargetIDs, ''), ',') s)
            ) targets
            WHERE p.ProjectID = @projectId
            """;

        var p = command.CreateParameter();
        p.ParameterName = "@projectId";
        p.Value = projectId;
        command.Parameters.Add(p);

        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync()) return null;

        return new ProjectDetailView(
            reader.GetInt32(0),
            NullableString(reader, 1),
            NullableString(reader, 2),
            reader.GetInt16(3),
            NullableString(reader, 4),
            NullableString(reader, 5),
            NullableString(reader, 6),
            NullableString(reader, 7),
            NullableString(reader, 8),
            NullableString(reader, 9),
            NullableString(reader, 10),
            NullableString(reader, 11),
            NullableString(reader, 12),
            NullableString(reader, 13),
            NullableString(reader, 14),
            NullableString(reader, 15),
            NullableString(reader, 16),
            GetNullableDateTime(reader, 17),
            GetNullableDateTime(reader, 18),
            GetNullableDateTime(reader, 19),
            GetNullableDateTime(reader, 20),
            NullableString(reader, 21),
            reader.GetInt32(22),
            reader.GetInt32(23),
            reader.GetInt32(24));
    }

    private static string NullableString(System.Data.Common.DbDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? string.Empty : reader.GetString(ordinal);

    private static DateTime? GetNullableDateTime(System.Data.Common.DbDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? null : reader.GetDateTime(ordinal);
}
