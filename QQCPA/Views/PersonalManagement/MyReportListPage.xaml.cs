using DevExpress.Xpf.Bars;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using System;
using System.Linq;
using System.Windows.Controls;

namespace QQCPA.Views.PersonalManagement;

public partial class MyReportListPage : UserControl
{
    private readonly SageLightDbContext _db = new();

    public MyReportListPage()
    {
        InitializeComponent();
        LoadData();
    }

    private void LoadData()
    {
        var userId = Session.CurrentUser?.UserId ?? 0;
        gridControl.ItemsSource = _db.PersDailyReports
            .Where(r => r.UserId == userId)
            .OrderByDescending(r => r.ReportDate)
            .ToList();
    }

    private void BtnAdd_ItemClick(object sender, ItemClickEventArgs e)
    {
        var content = Microsoft.VisualBasic.Interaction.InputBox(
            "输入日报内容:", "撰写日报", "");
        if (!string.IsNullOrWhiteSpace(content))
        {
            _db.PersDailyReports.Add(new PersDailyReport
            {
                UserId = Session.CurrentUser?.UserId ?? 0,
                ReportContent = content,
                ReportDate = DateOnly.FromDateTime(DateTime.Now),
                ReportType = "日报",
                CreateDateTime = DateTime.Now
            });
            _db.SaveChanges();
            LoadData();
        }
    }

    private void BtnRefresh_ItemClick(object sender, ItemClickEventArgs e) => LoadData();
}
