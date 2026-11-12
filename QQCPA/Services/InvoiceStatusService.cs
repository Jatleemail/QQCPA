using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Models;
using System.Collections.Generic;
using System.Linq;

namespace QQCPA.Services;

/// <summary>
/// 发票状态字典。
///
/// 数据在 Sys_Dictionary 里是 TableName='Fina_InvoiceState' + Type='Fina_Invoice'
/// （对齐老系统 DictionaryModel.InvoiceState）。发票编辑窗口、列表筛选与列表 SQL 必须共用这里，
/// 避免再出现 TableName='Fina_Invoice' + Type='Status' 的空结果。
/// </summary>
public static class InvoiceStatusService
{
    public const string TableName = "Fina_InvoiceState";
    public const string Type = "Fina_Invoice";

    /// <summary>发票申请：新建发票的初始状态，也是“启动流程”按钮的可见条件。</summary>
    public const short Apply = 249;

    /// <summary>发票审核：流程进行中的第二个状态，待办列表需要包含它。</summary>
    public const short Examination = 250;

    /// <summary>开具完成 / 终止 / 作废：终态，不再计入待办。</summary>
    public const short Completed = 251;
    public const short Terminated = 252;
    public const short Abolished = 263;

    /// <summary>已冲销：冲销流程终态，原发票不再计入应收 / 待办。</summary>
    public const short Reversed = 276;

    public static List<SysDictionary> Load(SageLightDbContext db)
        => db.SysDictionaries.AsNoTracking()
            .Where(d => d.TableName == TableName && d.Type == Type)
            .OrderBy(d => d.Sort)
            .ThenBy(d => d.DictionaryId)
            .ToList();
}
