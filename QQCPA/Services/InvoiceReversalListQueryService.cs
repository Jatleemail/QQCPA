using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Models;
using System;
using System.Collections.Generic;
using System.Linq;

namespace QQCPA.Services;

/// <summary>
/// 发票冲销列表查询。
/// 照抄 <see cref="InvoiceListQueryService"/> 的 raw-SQL 投影模式：状态名必须来自
/// Fina_InvoiceState 字典（TableName='Fina_InvoiceState' + Type='Fina_Invoice'），
/// 原发票/合同/付款单位/申请人通过 LEFT JOIN 带出，供 EntityServerModeSource 分页。
/// </summary>
public static class InvoiceReversalListQueryService
{
    public static readonly string BaseSql = @"
SELECT
    r.ReversalID,
    ISNULL(r.Title, '') AS Title,
    ISNULL(i.Title, '') AS OriginalInvoiceTitle,
    r.Amount,
    r.ContractID,
    ISNULL(cb.Name, '') AS ContractName,
    ISNULL(co.Name, '') AS CustomerName,
    r.Status,
    ISNULL(ds.Name, '') AS StatusName,
    ISNULL(r.RedInvoiceNumber, '') AS RedInvoiceNumber,
    ISNULL(r.Reason, '') AS Reason,
    r.CreateUserID,
    ISNULL(su.Name, '') AS CreateUserName,
    r.CreateTime
FROM Fina_InvoiceReversal r
LEFT JOIN Fina_Invoice i ON i.InvoiceID = r.OriginalInvoiceID
LEFT JOIN Sys_Dictionary ds ON ds.TableName = '" + InvoiceStatusService.TableName + @"' AND ds.Type = '" + InvoiceStatusService.Type + @"' AND ds.DictionaryID = r.Status
LEFT JOIN Sys_User su ON su.UserID = r.CreateUserID
LEFT JOIN Contract_BaseInfo cb ON cb.ContractID = r.ContractID
LEFT JOIN Cust_Organization co ON co.CustID = i.CustomerID";

    /// <summary>
    /// 按筛选条件构造查询（页面与直测共用）。
    /// 关键字对事由/原因/红字发票号做包含匹配，用 CHARINDEX 避免 % _ 被当通配符。
    /// </summary>
    public static IQueryable<InvoiceReversalListRow> Query(
        SageLightDbContext db,
        string? keyword = null,
        int? contractId = null,
        short? status = null,
        int? createUserId = null,
        DateTime? dateFrom = null,
        DateTime? dateTo = null)
    {
        var args = new List<object>();
        var conditions = new List<string>();

        void AddCondition(string condition, object value)
        {
            // 把条件里的 {0} 换成当前参数序号的字面量（如 {1}），供 FromSqlRaw 占位符替换。
            conditions.Add(condition.Replace("{0}", "{" + args.Count + "}"));
            args.Add(value);
        }

        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var text = keyword.Trim();
            AddCondition(
                "(CHARINDEX({0}, ISNULL(r.Title, '')) > 0"
                + " OR CHARINDEX({0}, ISNULL(r.Reason, '')) > 0"
                + " OR CHARINDEX({0}, ISNULL(r.RedInvoiceNumber, '')) > 0)",
                text);
        }
        if (contractId is > 0)
            AddCondition("r.ContractID = {0}", contractId.Value);
        if (status is > 0)
            AddCondition("r.Status = {0}", status.Value);
        if (createUserId is > 0)
            AddCondition("r.CreateUserID = {0}", createUserId.Value);
        if (dateFrom != null)
            AddCondition("r.CreateTime >= {0}", dateFrom.Value.Date);
        if (dateTo != null)
            AddCondition("r.CreateTime < {0}", dateTo.Value.Date.AddDays(1));

        var sql = conditions.Count == 0
            ? BaseSql
            : BaseSql + Environment.NewLine + "WHERE " + string.Join(" AND ", conditions);

        return db.InvoiceReversalListRows.FromSqlRaw(sql, args.ToArray());
    }
}
