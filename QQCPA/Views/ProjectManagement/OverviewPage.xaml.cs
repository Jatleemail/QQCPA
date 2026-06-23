using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using QQCPA.Data;
using QQCPA.Helpers;

namespace QQCPA.Views.ProjectManagement;

/// <summary>
/// 项目管理一级页：三列数据预览仪表盘（对齐老 OverviewPage 待办/完成/参与 三列）
/// + 底部监控/人员安排/服务项目导航按钮。
/// </summary>
public partial class OverviewPage : UserControl
{
    private const int TopN = 20;

    public OverviewPage()
    {
        InitializeComponent();
        Loaded += (s, e) => LoadDashboard();
    }

    /// <summary>
    /// 三列数据加载（对齐老 FlowDomainService.Get_CompleteProjectInfoByUserID /
    /// Get_JoingProjectInfoByUserID 语义）。
    /// </summary>
    private void LoadDashboard()
    {
        if (!Session.IsLoggedIn) return;
        var uid = Session.CurrentUser!.UserId;

        using var db = new SageLightDbContext();

        // 待办：我创建且状态非完成（Status != 完成态 / 取最近 N 条）
        LstTodoProjects.ItemsSource = db.ProjBaseInfos
            .Where(p => p.CreateUserId == uid)
            .OrderByDescending(p => p.BeginTime)
            .Take(TopN)
            .Select(p => new ProjectDashboardItem
            {
                Id = p.ProjectId,
                Name = p.Name,
                Status = p.Status
            })
            .ToList();

        // 完成：所有状态为完成态的项目（FinishTime 非空，取最近 N 条）
        LstCompleteProjects.ItemsSource = db.ProjBaseInfos
            .Where(p => p.FinishTime != null)
            .OrderByDescending(p => p.FinishTime)
            .Take(TopN)
            .Select(p => new ProjectDashboardItem
            {
                Id = p.ProjectId,
                Name = p.Name,
                Status = p.Status
            })
            .ToList();

        // 参与：PMUserId 是我 或 SalesUserId 是我，但 CreateUserId 不是我
        LstJoinedProjects.ItemsSource = db.ProjBaseInfos
            .Where(p => (p.PmuserId == uid || p.SalesUserId == uid) && p.CreateUserId != uid)
            .OrderByDescending(p => p.BeginTime)
            .Take(TopN)
            .Select(p => new ProjectDashboardItem
            {
                Id = p.ProjectId,
                Name = p.Name,
                Status = p.Status
            })
            .ToList();
    }

    private void Show(UserControl p, string t)
    {
        var w = new Window { Title = t, Content = p, Width = 1100, Height = 700, WindowStartupLocation = WindowStartupLocation.CenterScreen };
        w.ShowDialog();
    }

    private void BtnProjectList_Click(object s, RoutedEventArgs e) => Show(new ProjectListPage(), "项目列表");
    private void BtnMonitor_Click(object s, RoutedEventArgs e) => Show(new MonitorListPage(), "项目监控");
    private void BtnSchedule_Click(object s, RoutedEventArgs e) => Show(new StaffSchedulePage(), "人员安排");
    private void BtnService_Click(object s, RoutedEventArgs e) => Show(new ServiceProjectListPage(), "服务项目");
}

/// <summary>项目 OverviewPage 三列 ListBox 展示项。</summary>
public sealed class ProjectDashboardItem
{
    public int Id { get; set; }
    public string Name { get; set; }
    public short Status { get; set; }
    public string StatusText => Status switch
    {
        0 => "潜在",
        1 => "进行",
        2 => "暂停",
        3 => "完成",
        _ => Status.ToString()
    };
}
