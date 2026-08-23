using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace QQCPA.Views.PersonalManagement;

/// <summary>
/// 个人管理一级页：我的待办项目 / 已完成项目 两列数据预览仪表盘
/// （对齐老系统 Personal OverviewPage 的 ServerInfoControl 待办/完成项目列）
/// + 底部导航按钮。
/// </summary>
public partial class OverviewPage : UserControl
{
    private const int TopN = 20;

    public OverviewPage()
    {
        InitializeComponent();
        Loaded += (s, e) => LoadDashboard();
    }

    private void LoadDashboard()
    {
        if (!Session.IsLoggedIn) return;
        var uid = Session.CurrentUser!.UserId;

        using var db = new SageLightDbContext();

        // 待办：我创建/负责/参与且未完成的项目
        LstTodoProjects.ItemsSource = db.ProjBaseInfos
            .Where(p => p.Status != 3)
            .Where(p => p.CreateUserId == uid || p.SalesUserId == uid || p.PmuserId == uid)
            .OrderByDescending(p => p.CreateTime)
            .Take(TopN)
            .Select(p => new PersonalProjectItem
            {
                Id = p.ProjectId,
                Name = p.Name ?? p.ProjectNumber ?? "",
                Status = p.Status
            })
            .ToList();

        // 完成：我相关且已完成（FinishTime 非空）的项目
        LstCompleteProjects.ItemsSource = db.ProjBaseInfos
            .Where(p => p.FinishTime != null)
            .Where(p => p.CreateUserId == uid || p.SalesUserId == uid || p.PmuserId == uid)
            .OrderByDescending(p => p.FinishTime)
            .Take(TopN)
            .Select(p => new PersonalProjectItem
            {
                Id = p.ProjectId,
                Name = p.Name ?? p.ProjectNumber ?? "",
                Status = p.Status
            })
            .ToList();
    }

    private void LstTodoProjects_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (LstTodoProjects.SelectedItem is not PersonalProjectItem item) return;
        OpenProject(item.Id);
    }

    private void OpenProject(int projectId)
    {
        using var db = new SageLightDbContext();
        var entity = db.ProjBaseInfos.Find(projectId);
        if (entity == null) return;
        new Views.ProjectManagement.ProjectWindow(entity)
        {
            WindowStartupLocation = WindowStartupLocation.CenterScreen
        }.ShowDialog();
    }

    private void Show(UserControl p, string t)
    {
        new Window
        {
            Title = t, Content = p,
            Width = 1100, Height = 720,
            WindowStartupLocation = WindowStartupLocation.CenterScreen
        }.ShowDialog();
    }

    private void BtnProfile_Click(object s, RoutedEventArgs e) => Show(new ProfilePage(), "个人资料");
    private void BtnMessage_Click(object s, RoutedEventArgs e) => Show(new MessagePage(), "消息中心");
    private void BtnProject_Click(object s, RoutedEventArgs e) => Show(new MyProjectListPage(), "我的项目");
    private void BtnReport_Click(object s, RoutedEventArgs e) => Show(new MyReportListPage(), "我的报告");
    private void BtnSchedule_Click(object s, RoutedEventArgs e) => Show(new MySchedulePage(), "我的日程");
    private void BtnFile_Click(object s, RoutedEventArgs e) => Show(new MyFilePage(), "我的文件");
    private void BtnFinance_Click(object s, RoutedEventArgs e) => Show(new MyFinanceSummaryPage(), "我的财务");
}

/// <summary>Personal OverviewPage 列表展示项。</summary>
public sealed class PersonalProjectItem
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public short Status { get; set; }
    public string StatusText => Status switch
    {
        0 => "未启动",
        1 => "进行中",
        2 => "已完成",
        3 => "已终止",
        _ => Status.ToString()
    };
}
