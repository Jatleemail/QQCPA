using DevExpress.Xpf.Bars;
using QQCPA.Data;
using System;
using System.Linq;
using System.Windows.Controls;

namespace QQCPA.Views.ProjectManagement;

public partial class StaffSchedulePage : UserControl
{
    private readonly SageLightDbContext _db = new();

    public StaffSchedulePage()
    {
        InitializeComponent();
        LoadWeekView();
    }

    private void LoadWeekView()
    {
        var members = _db.ProjGroupMembers
            .Where(m => m.UserId != null)
            .Select(m => new { m.ProjectId, m.UserId })
            .ToList();

        var projectIds = members.Select(m => m.ProjectId).Distinct().ToList();
        var userIds = members.Select(m => m.UserId).Distinct().ToList();

        var projects = _db.ProjBaseInfos
            .Where(p => projectIds.Contains(p.ProjectId))
            .ToList();

        var users = _db.SysUsers
            .Where(u => userIds.Contains(u.UserId))
            .ToList();

        var schedule = members.Select(m => new
        {
            人员 = users.FirstOrDefault(u => u.UserId == m.UserId)?.Name ?? "未知",
            项目 = projects.FirstOrDefault(p => p.ProjectId == m.ProjectId)?.Name ?? "未知",
            项目编号 = projects.FirstOrDefault(p => p.ProjectId == m.ProjectId)?.ProjectNumber,
            开始时间 = projects.FirstOrDefault(p => p.ProjectId == m.ProjectId)?.BeginTime,
            完成时间 = projects.FirstOrDefault(p => p.ProjectId == m.ProjectId)?.CompleteTime,
            结束时间 = projects.FirstOrDefault(p => p.ProjectId == m.ProjectId)?.FinishTime,
            状态 = projects.FirstOrDefault(p => p.ProjectId == m.ProjectId)?.Status
        }).OrderBy(s => s.人员).ThenBy(s => s.开始时间).ToList();

        gridControl.ItemsSource = schedule;
    }

    private void LoadMonthView()
    {
        var members = _db.ProjGroupMembers
            .Where(m => m.UserId != null)
            .Select(m => new { m.ProjectId, m.UserId })
            .ToList();

        var projectIds = members.Select(m => m.ProjectId).Distinct().ToList();
        var userIds = members.Select(m => m.UserId).Distinct().ToList();

        var projects = _db.ProjBaseInfos
            .Where(p => projectIds.Contains(p.ProjectId))
            .ToList();

        var users = _db.SysUsers
            .Where(u => userIds.Contains(u.UserId))
            .ToList();

        var schedule = members.GroupBy(m => m.UserId).Select(g => new
        {
            人员 = users.FirstOrDefault(u => u.UserId == g.Key)?.Name ?? "未知",
            项目数 = g.Count(),
            项目列表 = string.Join(", ", projects.Where(p => g.Select(x => x.ProjectId).Contains(p.ProjectId)).Take(5).Select(p => p.Name)),
        }).OrderBy(s => s.人员).ToList();

        gridControl.ItemsSource = schedule;
    }

    private void BtnWeek_Click(object s, ItemClickEventArgs e) => LoadWeekView();
    private void BtnMonth_Click(object s, ItemClickEventArgs e) => LoadMonthView();
    private void BtnRefresh_Click(object s, ItemClickEventArgs e) => LoadWeekView();
}
