using QQCPA.Data;
using System.Linq;
using System.Windows.Controls;

namespace QQCPA.Views.ProjectManagement;

public partial class ReportHistoryControl : UserControl
{
    private readonly SageLightDbContext _db = new();
    public ReportHistoryControl() => InitializeComponent();
    public ReportHistoryControl(int reportId) { InitializeComponent(); LoadData(reportId); }

    private void LoadData(int reportId) =>
        gridControl.ItemsSource = _db.ProjModifyReportLogs.Where(l => l.ReportId == reportId).OrderByDescending(l => l.AlterTime).ToList();
}
