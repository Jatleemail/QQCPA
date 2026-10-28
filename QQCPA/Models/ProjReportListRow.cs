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
}
