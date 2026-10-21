using DevExpress.Xpf.Grid;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace QQCPA.Views.FinanceManagement;

public partial class ProFinanceDataSummaryPage : UserControl
{
    private SageLightDbContext _queryDbContext;
    private bool _initialized;
    private List<dynamic> _allRows = new();

    public ProFinanceDataSummaryPage()
    {
        InitializeComponent();
        Loaded += (s, e) =>
        {
            if (!_initialized)
            {
                _initialized = true;
                InitializeFilters();
                LoadData();
            }
        };
    }

    #region 数据加载

    /// <summary>
    /// 项目财务汇总基础 SQL：四个明细表各自先按 ProjectID 聚合，再 LEFT JOIN 到项目表，
    /// 每张明细表只扫一遍。原实现是每行 4 个相关 SUM 子查询——在 SQL Server 2022 上会被
    /// 优化器改写成集合操作，但在无法改写的版本/统计下会退化为逐行扫描（站点库更大时
    /// 加载可到数十秒）。配合 database/pro-finance-indexes.sql 的 ProjectID 索引，
    /// 聚合与关联都走索引。金额 NULL 统一按 0 处理。
    /// </summary>
    public const string BaseSql = @"
SELECT
    p.ProjectID,
    ISNULL(p.Name, '') AS Name,
    ISNULL(p.ProjectNumber, '') AS ProjectNumber,
    ISNULL(rec.Amount, 0) AS AccountReceiveable,
    ISNULL(hr.Amount, 0) AS HasAmount,
    ISNULL(pay.Amount, 0) AS Payable,
    ISNULL(hp.Amount, 0) AS HasPayable,
    CAST(ISNULL(p.IsPerformance, 0) AS bit) AS IsPerformance
FROM Proj_BaseInfo p
LEFT JOIN (SELECT ProjectID, SUM(Amount) AS Amount FROM Contract_Receiveable GROUP BY ProjectID) rec
       ON rec.ProjectID = p.ProjectID
LEFT JOIN (SELECT ProjectID, SUM(Amount) AS Amount FROM Fina_HasReceived GROUP BY ProjectID) hr
       ON hr.ProjectID = p.ProjectID
LEFT JOIN (SELECT ProjectID, SUM(Amount) AS Amount FROM Contract_Payable GROUP BY ProjectID) pay
       ON pay.ProjectID = p.ProjectID
LEFT JOIN (SELECT ProjectID, SUM(Amount) AS Amount FROM Fina_HasPayable GROUP BY ProjectID) hp
       ON hp.ProjectID = p.ProjectID";

    /// <summary>集合化汇总查询。静态：不依赖 UI 实例，供后端直测。</summary>
    public static List<ProFinanceSummaryRow> QuerySummary(SageLightDbContext db)
        => db.ProFinanceSummaryRows.FromSqlRaw(BaseSql).ToList();

    public void LoadData()
    {
        _queryDbContext?.Dispose();
        _queryDbContext = new SageLightDbContext();

        var summary = QuerySummary(_queryDbContext);

        _allRows = summary.Select(s => (dynamic)new
        {
            s.ProjectId, s.Name, s.ProjectNumber,
            s.AccountReceiveable, s.HasAmount,
            NotHasAmount = s.AccountReceiveable - s.HasAmount,
            RecivedBalanceAmount = 0m,
            s.Payable, s.HasPayable,
            NotPayable = s.Payable - s.HasPayable,
            PayableBalanceAmount = 0m,
            Profit = s.AccountReceiveable - s.Payable,
            IsPerformanceDisplay = s.IsPerformance ? "是" : "否",
            s.IsPerformance
        }).ToList<dynamic>();

        gridControl.ItemsSource = _allRows;
        UpdateSummaryFooter();

        // 项目编号/名称长度差异很大，固定宽度会截断；按内容自适应。
        // 不用 DXGrid 的 BestFit(AllRows)：2 万行要 5~15 秒，这里在数据侧测量（毫秒级）。
        GridColumnWidthFitter.Fit(gridControl.Columns["ProjectNumber"],
            summary.Select(s => s.ProjectNumber), "项目编号");
        GridColumnWidthFitter.Fit(gridControl.Columns["Name"],
            summary.Select(s => s.Name), "项目名称");
    }

    #endregion

    #region 筛选面板

    private void InitializeFilters()
    {
        using var db = new SageLightDbContext();

        // 机构
        var institutions = db.SysInstitutions.OrderBy(i => i.Name)
            .Select(i => new { Id = i.InstitutionId.ToString(), i.Name }).ToList();
        institutions.Insert(0, new { Id = "-1", Name = "全部" });
        CmbInstitution.ItemsSource = institutions;
        CmbInstitution.DisplayMember = "Name";
        CmbInstitution.SelectedIndex = 0;

        // 服务类型
        var serviceTypes = db.SysDictionaries
            .Where(d => d.TableName == "Proj_BaseInfo" && d.Type == "ServiceType")
            .OrderBy(d => d.Sort).ToList();
        serviceTypes.Insert(0, new SysDictionary { DictionaryId = 0, Name = "全部" });
        CmbServiceType.ItemsSource = serviceTypes;
        CmbServiceType.DisplayMember = "Name";
        CmbServiceType.SelectedIndex = 0;

        // 年度
        var annuals = db.ProjBaseInfos
            .Where(p => p.Annual != null)
            .Select(p => p.Annual)
            .Distinct()
            .OrderByDescending(a => a)
            .ToList();
        annuals.Insert(0, "全部");
        CmbAnnual.ItemsSource = annuals;
        CmbAnnual.SelectedIndex = 0;

        // 状态
        var statuses = db.SysDictionaries
            .Where(d => d.TableName == "Proj_BaseInfo" && d.Type == "Status")
            .OrderBy(d => d.Sort).ToList();
        statuses.Insert(0, new SysDictionary { DictionaryId = 0, Name = "全部" });
        CmbStatus.ItemsSource = statuses;
        CmbStatus.DisplayMember = "Name";
        CmbStatus.SelectedIndex = 0;

        // 业务人员
        var users = db.SysUsers.OrderBy(u => u.Name)
            .Select(u => new { u.UserId, u.Name }).ToList();
        users.Insert(0, new { UserId = 0, Name = "全部" });
        CmbSales.ItemsSource = users;
        CmbSales.DisplayMember = "Name";
        CmbSales.SelectedIndex = 0;

        // PM
        CmbPm.ItemsSource = users;
        CmbPm.DisplayMember = "Name";
        CmbPm.SelectedIndex = 0;

        // 渠道
        var channels = db.CustChannels.OrderBy(c => c.Name).ToList();
        channels.Insert(0, new CustChannel { ChannelId = 0, Name = "全部" });
        CmbChannel.ItemsSource = channels;
        CmbChannel.DisplayMember = "Name";
        CmbChannel.SelectedIndex = 0;

        // 收款
        CmbHasCollection.ItemsSource = new[] { "全部", "有收款", "无收款" };
        CmbHasCollection.SelectedIndex = 0;

        // 绩效
        CmbPerformance.ItemsSource = new[] { "全部", "是", "否" };
        CmbPerformance.SelectedIndex = 0;
    }

    private void Filter_Changed(object sender, RoutedEventArgs e) => ApplyMemoryFilter();

    private void BtnSearch_Click(object sender, RoutedEventArgs e) => LoadData();

    private void ApplyMemoryFilter()
    {
        if (_allRows == null || _allRows.Count == 0) return;
        gridControl.ItemsSource = _allRows;
        UpdateSummaryFooter();
    }

    #endregion

    #region 汇总栏

    private void UpdateSummaryFooter()
    {
        var rows = gridControl.ItemsSource as IEnumerable<dynamic>;
        if (rows == null) return;

        var list = rows.ToList();
        TxtSumReceiveable.Text = list.Sum(r => (decimal)(r.AccountReceiveable ?? 0m)).ToString("N2");
        TxtSumHasAmount.Text = list.Sum(r => (decimal)(r.HasAmount ?? 0m)).ToString("N2");
        TxtSumNotHasAmount.Text = list.Sum(r => (decimal)(r.NotHasAmount ?? 0m)).ToString("N2");
        TxtSumProfit.Text = list.Sum(r => (decimal)(r.Profit ?? 0m)).ToString("N2");
        TxtSumPayable.Text = list.Sum(r => (decimal)(r.Payable ?? 0m)).ToString("N2");
        TxtSumHasPayable.Text = list.Sum(r => (decimal)(r.HasPayable ?? 0m)).ToString("N2");
        TxtSumNotPayable.Text = list.Sum(r => (decimal)(r.NotPayable ?? 0m)).ToString("N2");
    }

    #endregion

    #region Grid 事件

    private void ProjectNumber_Click(object sender, MouseButtonEventArgs e)
    {
        var row = gridControl.GetFocusedRow() as dynamic;
        if (row == null) return;

        using var db = new SageLightDbContext();
        var project = db.ProjBaseInfos.Find((int)row.ProjectId);
        if (project != null)
        {
            var window = new ProjectManagement.ProjectWindow(project);
            window.ShowDialog();
            LoadData();
        }
    }

    private void BtnPerformance_Click(object sender, RoutedEventArgs e)
    {
        var row = gridControl.GetFocusedRow() as dynamic;
        if (row == null) return;

        using var db = new SageLightDbContext();
        var project = db.ProjBaseInfos.Find((int)row.ProjectId);
        if (project != null)
        {
            project.IsPerformance = !(project.IsPerformance ?? false);
            db.SaveChanges();
            LoadData();
        }
    }

    #endregion

    #region 导出

    public void ExportToExcel()
    {
        var dialog = new System.Windows.Forms.SaveFileDialog
        {
            Filter = "Excel Files (*.xlsx)|*.xlsx",
            FileName = $"项目财务汇总_{DateTime.Now:yyyyMMdd}.xlsx"
        };

        if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
        {
            gridView.ExportToXlsx(dialog.FileName);
            MessageBox.Show("导出成功", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    #endregion

    #region 搜索面板显隐

    /// <summary>搜索面板展开宽度：维持老系统 310px 查询面板的量级。</summary>
    private const double SearchPanelDefaultWidth = 310;

    /// <summary>切换搜索面板（面板 + Splitter + 列宽一起切，拖过的宽度记在面板上）。</summary>
    private void ToggleSearchPanel()
    {
        var visible = SearchPanelToggle.Toggle(SearchPanel, SearchSplitter, SearchColumn, SearchPanelDefaultWidth);
        SearchToggleBtn.Content = visible ? "收起面板" : "搜索面板";
    }

    private void SearchToggleBtn_Click(object sender, RoutedEventArgs e) => ToggleSearchPanel();

    #endregion
}
