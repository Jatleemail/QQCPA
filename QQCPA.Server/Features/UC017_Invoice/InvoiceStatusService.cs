using Microsoft.EntityFrameworkCore;
using QQCPA.Server.Data;
using QQCPA.Server.Data.Entities;

namespace QQCPA.Server.Features.UC017_Invoice;

/// <summary>
/// 发票状态字典：Sys_Dictionary TableName='Fina_InvoiceState' + Type='Fina_Invoice'。
/// 冲销完成写 276；流程节点写 249/250/251/263。
/// </summary>
public static class InvoiceStatusService
{
    public const string TableName = "Fina_InvoiceState";
    public const string Type = "Fina_Invoice";

    public const short Apply = 249;
    public const short Examination = 250;
    public const short Completed = 251;
    public const short Terminated = 252;
    public const short Abolished = 263;
    public const short Reversed = 276;

    public static List<SysDictionary> Load(SageLightDbContext db)
        => db.SysDictionaries.AsNoTracking()
            .Where(d => d.TableName == TableName && d.Type == Type)
            .OrderBy(d => d.Sort)
            .ThenBy(d => d.DictionaryId)
            .ToList();

    public static string Name(short status)
        => status switch
        {
            Apply => "发票申请",
            Examination => "发票审核",
            Completed => "开具完成",
            Terminated => "终止",
            Abolished => "发票作废",
            Reversed => "已冲销",
            _ => status.ToString(),
        };
}
