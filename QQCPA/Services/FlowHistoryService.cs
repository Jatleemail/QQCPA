using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Models;
using System.Collections.Generic;
using System.Linq;

namespace QQCPA.Services;

/// <summary>
/// 流程处理记录（Flow_DealTransation）的只读查询。
///
/// **必须 AsNoTracking**：ProjectWindow 的 DbContext 贯穿窗口整个生命周期，
/// 打开窗口时进度条已经把这些行查进跟踪器；之后 FlowWindow 用自己的 DbContext
/// 推进流程（改 IsCurrentDeal / CompleteTime、插新行），窗口再查时 EF 的身份解析
/// 会原样返回内存里的旧行，于是刚办完的节点仍显示蓝色「进行中」。
/// 列表/明细/按钮权限四处都走这里，避免各写一份查询时漏掉某一处。
/// </summary>
public static class FlowHistoryService
{
    /// <summary>按流程 GUID 取全部处理记录：时间升序 + 自增主键定序。
    /// smalldatetime 只精确到分钟，同一分钟内的多条记录必须靠 TransationId 排，否则次序随机。</summary>
    public static List<FlowDealTransation> Load(SageLightDbContext db, string? transationGuid)
        => string.IsNullOrWhiteSpace(transationGuid)
            ? new List<FlowDealTransation>()
            : db.FlowDealTransations.AsNoTracking()
                .Include(t => t.Node)
                .Where(t => t.TransationGuid == transationGuid)
                .OrderBy(t => t.CreateTime)
                .ThenBy(t => t.TransationId)
                .ToList();

    /// <summary>当前待处理行（IsCurrentDeal），没有则 null。
    /// 带 Node 导航（SetFlowProject 要判断当前节点名是否含“分配”）。</summary>
    public static FlowDealTransation? LoadCurrent(SageLightDbContext db, string? transationGuid)
        => string.IsNullOrWhiteSpace(transationGuid)
            ? null
            : db.FlowDealTransations.AsNoTracking()
                .Include(t => t.Node)
                .FirstOrDefault(t => t.TransationGuid == transationGuid && t.IsCurrentDeal);
}
