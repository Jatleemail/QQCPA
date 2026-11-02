using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Models;
using System.Collections.Generic;
using System.Linq;

namespace QQCPA.Services;

/// <summary>
/// 财务总览「发票待办」：当前处理人是我、且发票仍处于进行中状态。
///
/// 老系统 SP spGetFlowBaseInfoByToDoUserID 用的是项目状态区间 92~95，
/// 与发票实际状态（249 申请 / 250 审核 / 251 完成 / 252 终止 / 263 作废）不匹配，
/// 导致待办列表恒空。这里按发票状态字典修正。
/// </summary>
public static class InvoiceTodoService
{
    public static List<FinaInvoice> Load(SageLightDbContext db, int userId, int topN = 20)
    {
        var userIdText = userId.ToString();

        var currentDealGuids = db.FlowDealTransations.AsNoTracking()
            .Where(t => t.IsCurrentDeal
                        && t.ToDoUser != null
                        && t.ToDoUser.Contains(userIdText))
            .Select(t => t.TransationGuid)
            .Distinct();

        return db.FinaInvoices.AsNoTracking()
            .Join(currentDealGuids, i => i.TransationGuid, g => g, (i, g) => i)
            .Where(i => i.Status == InvoiceStatusService.Apply
                        || i.Status == InvoiceStatusService.Examination)
            .OrderByDescending(i => i.CreateTime)
            .ThenByDescending(i => i.InvoiceId)
            .Take(topN)
            .ToList();
    }
}
