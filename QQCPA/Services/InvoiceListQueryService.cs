using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Models;
using System.Linq;

namespace QQCPA.Services;

/// <summary>
/// 发票列表查询（匹配老系统 spGetFina_InvoiceListByCondition）。
/// 抽成服务便于后端直测 SQL 投影，尤其是状态名必须来自 Fina_InvoiceState 字典。
/// </summary>
public static class InvoiceListQueryService
{
    public static readonly string BaseSql = @"
SELECT
    i.InvoiceID,
    ISNULL(i.Title, '') AS Title,
    ISNULL(i.InvoiceCode, '') AS InvoiceCode,
    ISNULL(i.InvoiceNumber, '') AS InvoiceNumber,
    i.Amount,
    i.Type,
    ISNULL(dt.Name, '') AS TypeName,
    i.Status,
    ISNULL(ds.Name, '') AS StatusName,
    ISNULL(si.Name, '') AS InstitutionName,
    ISNULL(co.Name, '') AS CustomerName,
    ISNULL(cb.Name, '') AS ContractName,
    ISNULL(su.Name, '') AS InvoicingUserName,
    ISNULL(i.CompanyName, '') AS CompanyName,
    i.InvoiceDate,
    i.CreateTime,
    i.CreateUserID,
    ISNULL(i.EditorID, '') AS EditorId,
    ISNULL(i.ReaderID, '') AS ReaderId,
    CAST(CASE WHEN i.CreateUserID = {0} OR i.EditorID LIKE '%' + {1} + '%' THEN 1 ELSE 0 END AS int) AS IsEditor
FROM Fina_Invoice i
LEFT JOIN Sys_Dictionary dt ON dt.TableName = 'Fina_Invoice' AND dt.Type = 'InvoiceType' AND dt.DictionaryID = i.Type
LEFT JOIN Sys_Dictionary ds ON ds.TableName = '" + InvoiceStatusService.TableName + @"' AND ds.Type = '" + InvoiceStatusService.Type + @"' AND ds.DictionaryID = i.Status
LEFT JOIN Sys_Institution si ON si.InstitutionID = i.InstitutionID
LEFT JOIN Cust_Organization co ON co.CustID = i.CustomerID
LEFT JOIN Contract_BaseInfo cb ON cb.ContractID = i.ContractID
LEFT JOIN Sys_User su ON su.UserID = i.InvoicingUser";

    public static IQueryable<InvoiceListRow> Query(SageLightDbContext db, int currentUserId)
        => db.InvoiceListRows.FromSqlRaw(BaseSql, currentUserId, currentUserId.ToString());
}
