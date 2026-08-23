using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace QQCPA.Views.FinanceManagement;

/// <summary>
/// 财务管理一级页：发票待办 / 最近收款 / 最近付款 三列数据预览仪表盘
/// （对齐老系统 Finance OverviewPage：GetInvoiceByToDuUserID + GetFina_RealCollectionByCondition + GetFina_RealPayableByCondition）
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

        // 发票待办：当前处理人是我的流转中的发票（Status 92~95，等价 spGetFlowBaseInfoByToDoUserID）
        // 注意：本库兼容级别为 100，不支持 OPENJSON，因此用 SQL JOIN 代替 C# 列表 Contains。
        var uidStr = uid.ToString();
        var currentDeals = db.FlowDealTransations
            .Where(t => t.IsCurrentDeal == true && t.ToDoUser != null && t.ToDoUser.Contains(uidStr))
            .Select(t => t.TransationGuid)
            .Distinct();

        LstInvoiceTodo.ItemsSource = db.FinaInvoices
            .Join(currentDeals, i => i.TransationGuid, g => g, (i, g) => i)
            .Where(i => i.Status >= 92 && i.Status < 96)
            .OrderByDescending(i => i.CreateTime)
            .Take(TopN)
            .Select(i => new FinanceOverviewItem
            {
                Id = i.InvoiceId,
                Title = i.Title,
                Amount = i.Amount ?? 0,
                Status = i.Status
            })
            .ToList();

        // 最近收款：录入人或共享读者可见（等价 spGetFina_RealCollectionByCondition 非超级用户分支）
        LstRealCollections.ItemsSource = db.FinaRealCollections
            .Where(c => c.CreateUserId == uid || (c.ReaderId != null && c.ReaderId.Contains(uidStr)))
            .OrderByDescending(c => c.CreateTime)
            .Take(TopN)
            .Select(c => new FinanceOverviewItem
            {
                Id = c.RealCollectionId,
                Title = c.Title,
                Amount = c.Amount ?? 0
            })
            .ToList();

        // 最近付款：录入人或共享读者可见（等价 spGetFina_RealPayableByCondition 非超级用户分支）
        LstRealPayables.ItemsSource = db.FinaRealPayables
            .Where(c => c.CreateUserId == uid || (c.ReaderId != null && c.ReaderId.Contains(uidStr)))
            .OrderByDescending(c => c.CreateTime)
            .Take(TopN)
            .Select(c => new FinanceOverviewItem
            {
                Id = c.RealPayableId,
                Title = c.Title,
                Amount = c.Amount ?? 0
            })
            .ToList();
    }

    private void LstInvoiceTodo_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (LstInvoiceTodo.SelectedItem is not FinanceOverviewItem item) return;
        Show(new InvoiceListPage(), "发票管理");
    }

    private void LstRealCollections_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (LstRealCollections.SelectedItem is not FinanceOverviewItem item) return;
        using var db = new SageLightDbContext();
        var entity = db.FinaRealCollections.Find(item.Id);
        if (entity != null) new RealCollectionInfoWindow(entity)
        {
            WindowStartupLocation = WindowStartupLocation.CenterScreen
        }.ShowDialog();
    }

    private void LstRealPayables_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (LstRealPayables.SelectedItem is not FinanceOverviewItem item) return;
        using var db = new SageLightDbContext();
        var entity = db.FinaRealPayables.Find(item.Id);
        if (entity != null) new RealPayableWindow(entity)
        {
            WindowStartupLocation = WindowStartupLocation.CenterScreen
        }.ShowDialog();
    }

    private void Show(UserControl p, string t)
    {
        new Window
        {
            Title = t, Content = p,
            Width = 1200, Height = 750,
            WindowStartupLocation = WindowStartupLocation.CenterScreen
        }.ShowDialog();
    }

    private void BtnInvoice_Click(object s, RoutedEventArgs e) => Show(new InvoiceListPage(), "发票管理");
    private void BtnContractSummary_Click(object s, RoutedEventArgs e) => Show(new FinanceSummaryPage(), "财务汇总");
    private void BtnProjSummary_Click(object s, RoutedEventArgs e) => Show(new ProFinanceDataSummaryPage(), "项目财务汇总");
    private void BtnRealCollection_Click(object s, RoutedEventArgs e) => Show(new RealCollectionListPage(), "实收管理");
    private void BtnHasReceived_Click(object s, RoutedEventArgs e) => Show(new HasReceivedPage(), "已收记录");
    private void BtnRealPayable_Click(object s, RoutedEventArgs e) => Show(new PayableListPage(), "实付管理");
    private void BtnHasPayable_Click(object s, RoutedEventArgs e) => Show(new HasPayablePage(), "已付记录");
}

/// <summary>Finance OverviewPage 三列 ListBox 的展示项。</summary>
public sealed class FinanceOverviewItem
{
    public int Id { get; set; }
    public string Title { get; set; } = "";
    public decimal Amount { get; set; }
    public short Status { get; set; }
    public string AmountText => Amount.ToString("N2");
    public string StatusText => Status switch
    {
        92 => "待申请",
        93 => "待审核",
        94 => "待开票",
        95 => "待完成",
        _ => Status.ToString()
    };
}

