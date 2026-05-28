using DevExpress.Xpf.Core;
using QQCPA.Data;
using System.Linq;

namespace QQCPA.Views.ProjectManagement;

public partial class ReportHistoryWindow : DXWindow
{
    private readonly SageLightDbContext _db = new();

    public ReportHistoryWindow(int reportId)
    {
        InitializeComponent();

        var report = _db.ProjReportInfos.FirstOrDefault(r => r.ReportId == reportId);
        if (report != null)
        {
            TxtReportInfo.Text = $"报告: {report.SunReportNumber} | 项目ID: {report.ProjectId} | 创建时间: {report.CreateTime:yyyy-MM-dd}";
        }

        gridControl.ItemsSource = _db.ProjModifyReportLogs
            .Where(l => l.ReportId == reportId)
            .OrderByDescending(l => l.AlterTime)
            .Select(l => new
            {
                l.ReportLogId,
                l.ReportId,
                修改用户 = l.AlterUserId,
                修改时间 = l.AlterTime,
                修改原因 = l.Reason,
                文件路径 = l.Xdlj,
                返回信息 = l.ReturnInfo,
                文档路径 = l.DocPath,
                创建时间 = l.CreateTime,
                创建用户 = l.CreateUserId
            })
            .ToList();
    }
}
