using QQCPA.Data;
using QQCPA.Helpers;
using System.Linq;
using System.Windows.Controls;

namespace QQCPA.Views.PersonalManagement;

public partial class MyFinanceSummaryPage : UserControl
{
    private readonly SageLightDbContext _db = new();

    public MyFinanceSummaryPage()
    {
        InitializeComponent();
        LoadData();
    }

    private void LoadData()
    {
        var userId = Session.CurrentUser?.UserId;

        var projects = _db.ProjBaseInfos
            .Where(p => p.SalesUserId == userId || p.PmuserId == userId)
            .Select(p => new
            {
                p.ProjectId,
                p.Name,
                p.ProjectNumber,
                Status = p.Status == 1 ? "进行中" : p.Status == 2 ? "已完成" : "其他",
                p.BeginTime,
                p.FinishTime,
                p.Description
            })
            .ToList();

        gridControl.ItemsSource = projects;

        TxtProjectCount.Text = $"项目总数: {projects.Count}";
        TxtActiveCount.Text = $"进行中: {projects.Count(p => p.Status == "进行中")}";
    }
}
