using Microsoft.EntityFrameworkCore;

namespace QQCPA.Models;

[Keyless]
public class ProjReportListRow
{
    public int ReportId { get; set; }
    public string ReportName { get; set; }
    public string ProjectName { get; set; }
    public string SunReportNumber { get; set; }
    public string SunServiceTypeName { get; set; }
    public int ReportNum { get; set; }
    public string ReportTypeName { get; set; }
    public string PreventMark { get; set; }
    public string AccountantLeaderName { get; set; }
    public string TakenTypeName { get; set; }
    public string ProjectNumber { get; set; }
    public string CustomerName { get; set; }
    /// <summary>
    /// 报告流程状态名：最新签署记录的修改流程（FlowID=15）有 open 当前行 → 节点名
    /// （终端节点且报告 Status 为完成类 94/95/96 →「已结束」）；否则回退 Sys_ProjectDictionary
    /// Status 映射，历史数据 Status 为 NULL →「完结」。删除管控等业务判断仍用真实 Status。
    /// </summary>
    public string StatusName { get; set; }
}
