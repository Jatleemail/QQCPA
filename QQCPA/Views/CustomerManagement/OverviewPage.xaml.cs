using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using QQCPA.Data;
using QQCPA.Models;

namespace QQCPA.Views.CustomerManagement;

/// <summary>
/// 客户管理一级菜单概览页：三列数据预览仪表盘（对齐老系统 OverviewPage）
/// + 底部联系人/服务单位导航按钮（新系统独有子模块）。
/// 列内展示最近 20 条客户/合同/渠道，点击行打开对应编辑窗，点击"更多"打开列表页。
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
        using var db = new SageLightDbContext();

        LstCustomers.ItemsSource = db.CustOrganizations
            .OrderByDescending(c => c.CreateTime)
            .Take(TopN)
            .Select(c => new DashboardItem
            {
                Id = c.CustId,
                Name = c.Name,
                CreateTime = c.CreateTime
            })
            .ToList();

        LstContracts.ItemsSource = db.ContractBaseInfos
            .OrderByDescending(c => c.CreateTime)
            .Take(TopN)
            .Select(c => new DashboardItem
            {
                Id = c.ContractId,
                Name = string.IsNullOrEmpty(c.Name) ? c.ContractNumber : c.Name,
                CreateTime = c.CreateTime
            })
            .ToList();

        LstChannels.ItemsSource = db.CustChannels
            .OrderByDescending(c => c.CreateTime)
            .Take(TopN)
            .Select(c => new DashboardItem
            {
                Id = c.ChannelId,
                Name = c.Name,
                CreateTime = c.CreateTime
            })
            .ToList();

        LstCustomers.MouseDoubleClick += LstCustomers_DoubleClick;
        LstContracts.MouseDoubleClick += LstContracts_DoubleClick;
        LstChannels.MouseDoubleClick += LstChannels_DoubleClick;
    }

    private void LstCustomers_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (LstCustomers.SelectedItem is not DashboardItem item) return;
        using var db = new SageLightDbContext();
        var entity = db.CustOrganizations.Find(item.Id);
        if (entity != null) new CustomerWindow(entity).ShowDialog();
    }

    private void LstContracts_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (LstContracts.SelectedItem is not DashboardItem item) return;
        using var db = new SageLightDbContext();
        var entity = db.ContractBaseInfos.Find(item.Id);
        if (entity != null) new ContractWindow(entity).ShowDialog();
    }

    private void LstChannels_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (LstChannels.SelectedItem is not DashboardItem item) return;
        using var db = new SageLightDbContext();
        var entity = db.CustChannels.Find(item.Id);
        if (entity != null) new SalesChannelWindow(entity).ShowDialog();
    }

    private void ShowPage(UserControl page, string title)
    {
        var w = new Window
        {
            Title = title,
            Content = page,
            Width = 1000,
            Height = 700,
            WindowStartupLocation = WindowStartupLocation.CenterScreen
        };
        w.ShowDialog();
    }

    private void BtnCustomer_Click(object s, RoutedEventArgs e) => ShowPage(new CustomerListPage(), "客户组织");
    private void BtnContract_Click(object s, RoutedEventArgs e) => ShowPage(new ContractListPage(), "合同管理");
    private void BtnChannel_Click(object s, RoutedEventArgs e) => ShowPage(new SalesChannelListPage(), "销售渠道");
    private void BtnContact_Click(object s, RoutedEventArgs e) => ShowPage(new ContactListPage(), "联系人管理");
    private void BtnServiceUnit_Click(object s, RoutedEventArgs e) => ShowPage(new ServiceUnitListPage(), "服务单位");
}

/// <summary>OverviewPage 三列 ListBox 的展示项（与具体实体解耦）。</summary>
public sealed class DashboardItem
{
    public int Id { get; set; }
    public string Name { get; set; }
    public DateTime? CreateTime { get; set; }
    public string CreateTimeText => CreateTime?.ToString("MM-dd") ?? "";
}
