using DevExpress.Xpf.Bars;
using QQCPA.Data;
using QQCPA.Models;
using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace QQCPA.Views.ProjectManagement;

public partial class MonitorListPage : UserControl
{
    private readonly SageLightDbContext _db = new();
    public MonitorListPage() { InitializeComponent(); LoadData(); }

    private void LoadData()
    {
        gridControl.ItemsSource = _db.ProjBaseInfos
            .OrderByDescending(p => p.CreateTime)
            .Select(p => new
            {
                p.ProjectId,
                p.Name,
                p.ProjectNumber,
                p.Annual,
                p.Status,
                项目状态 = _db.SysProjectDictionaries
                    .Where(d => d.ProjectDictionaryId == p.Status)
                    .Select(d => d.Name)
                    .FirstOrDefault() ?? p.Status.ToString(),
                p.BeginTime,
                p.CompleteTime,
                p.FinishTime,
                p.IsPerformance,
                任务数 = _db.ProjTaskRecords.Count(t => t.ProjectId == p.ProjectId),
                已完成任务 = _db.ProjTaskRecords.Count(t => t.ProjectId == p.ProjectId && t.State == 2),
                报告数 = _db.ProjReportInfos.Count(r => r.ProjectId == p.ProjectId),
                p.CreateTime
            })
            .ToList();
    }

    private void BtnRefresh_Click(object s, ItemClickEventArgs e) => LoadData();

    private void BtnDetail_Click(object s, ItemClickEventArgs e)
    {
        var sel = gridControl.GetFocusedRow();
        if (sel == null) return;
        var projectId = (int)sel.GetType().GetProperty("ProjectId").GetValue(sel);
        var detailPage = new ProjectDetailPage(projectId);
        var window = new Window
        {
            Title = "项目详情",
            Content = detailPage,
            Width = 1100,
            Height = 750,
            WindowStartupLocation = WindowStartupLocation.CenterScreen
        };
        window.ShowDialog();
        LoadData();
    }
}
