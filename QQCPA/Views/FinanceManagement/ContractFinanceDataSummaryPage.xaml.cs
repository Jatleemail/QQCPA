using DevExpress.Data.Linq;
using DevExpress.Xpf.Core;
using DevExpress.Xpf.Grid;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using System;
using System.Collections.Generic;
using System.Dynamic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace QQCPA.Views.FinanceManagement;

public partial class ContractFinanceDataSummaryPage : UserControl
{
    private EntityServerModeSource _serverSource;
    private SageLightDbContext _queryDbContext;
    private bool _initialized;
    private List<dynamic> _allRows = new();

    /// <summary>
    /// 合同财务汇总基础SQL，匹配老系统 spGetFinanceListByCondition
    /// </summary>
    private const string BaseSql = @"
SELECT
    c.ContractID,
    ISNULL(c.Name, '') AS Name,
    ISNULL(c.ContractNumber, '') AS ContractNumber,
    ISNULL((SELECT SUM(cr.Amount) FROM Contract_Receiveable cr WHERE cr.ContractID = c.ContractID), 0) AS AccountReceiveable,
    ISNULL((SELECT SUM(hr.Amount) FROM Fina_HasReceived hr WHERE hr.ContractID = c.ContractID), 0) AS HasAmount,
    ISNULL((SELECT SUM(cr.Amount) FROM Contract_Receiveable cr WHERE cr.ContractID = c.ContractID), 0) -
    ISNULL((SELECT SUM(hr.Amount) FROM Fina_HasReceived hr WHERE hr.ContractID = c.ContractID), 0) AS NotHasAmount,
    0 AS RecivedBalanceAmount,
    ISNULL((SELECT SUM(cp.Amount) FROM Contract_Payable cp WHERE cp.ContractID = c.ContractID), 0) AS Payable,
    ISNULL((SELECT SUM(hp.Amount) FROM Fina_HasPayable hp WHERE hp.ContractID = c.ContractID), 0) AS HasPayable,
    ISNULL((SELECT SUM(cp.Amount) FROM Contract_Payable cp WHERE cp.ContractID = c.ContractID), 0) -
    ISNULL((SELECT SUM(hp.Amount) FROM Fina_HasPayable hp WHERE hp.ContractID = c.ContractID), 0) AS NotPayable,
    0 AS PayableBalanceAmount,
    ISNULL((SELECT SUM(cr.Amount) FROM Contract_Receiveable cr WHERE cr.ContractID = c.ContractID), 0) -
    ISNULL((SELECT SUM(cp.Amount) FROM Contract_Payable cp WHERE cp.ContractID = c.ContractID), 0) AS Profit,
    ISNULL((SELECT SUM(fi.Amount) FROM Fina_Invoice fi WHERE fi.ContractID = c.ContractID), 0) AS InvoiceAmount,
    c.IsSettlement,
    ISNULL(c.Customers, '') AS Customers,
    ISNULL(c.SalesName, '') AS SalesName,
    ISNULL(ch.Name, '') AS ChannelName,
    c.Annual,
    c.CreateUserID,
    ISNULL(c.EditorID, '') AS EditorId,
    ISNULL(c.ReaderID, '') AS ReaderId,
    CAST(CASE WHEN c.CreateUserID = {0} OR c.EditorID LIKE '%' + {1} + '%' THEN 1 ELSE 0 END AS int) AS IsEditor
FROM Contract_BaseInfo c
LEFT JOIN Cust_Channel ch ON ch.ChannelID = c.ChannelID";

    public ContractFinanceDataSummaryPage()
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

    public void LoadData()
    {
        _queryDbContext?.Dispose();
        _queryDbContext = new SageLightDbContext();

        var currentUserId = Session.CurrentUser?.UserId ?? 0;
        var currentUserIdStr = currentUserId.ToString();

        var sql = BuildFilteredSql();
        var parameters = new List<object> { currentUserId, currentUserIdStr };

        var queryable = _queryDbContext.ContractFinanceListRows
            .FromSqlRaw(sql, parameters.ToArray());

        _allRows = _queryDbContext.ContractFinanceListRows
            .FromSqlRaw(sql, parameters.ToArray())
            .Select(r => (dynamic)new
            {
                r.ContractId, r.Name, r.ContractNumber,
                r.AccountReceiveable, r.HasAmount, r.NotHasAmount,
                r.RecivedBalanceAmount, r.Payable, r.HasPayable, r.NotPayable,
                r.PayableBalanceAmount, r.Profit, r.InvoiceAmount,
                IsSettlementDisplay = r.IsSettlement == true ? "是" : "否",
                r.IsSettlement, r.Customers, r.SalesName, r.ChannelName,
                r.Annual, r.CreateUserId, r.EditorId, r.ReaderId, r.IsEditor,
                CollectionDetails = new List<object>(),
                PaymentDetails = new List<object>()
            })
            .ToList();

        gridControl.ItemsSource = _allRows;
        UpdateSummaryFooter();
    }

    private string BuildFilteredSql()
    {
        var sql = BaseSql;
        var conditions = new List<string>();

        // 关键字搜索
        var keyword = TxtKeyword?.Text?.Trim();
        if (!string.IsNullOrWhiteSpace(keyword))
            conditions.Add($"(c.Name LIKE '%{keyword.Replace("'", "''")}%' OR c.ContractNumber LIKE '%{keyword.Replace("'", "''")}%')");

        // 客户筛选 (CmbCustomer 使用 Tag 记录 ID)
        // 业务人员筛选
        // 渠道筛选
        // 这些筛选在内存中处理，因为 ComboBox 选择的是对象

        if (conditions.Count > 0)
            sql += " WHERE " + string.Join(" AND ", conditions);

        sql += " ORDER BY c.ContractNumber";
        return sql;
    }

    #endregion

    #region 筛选面板初始化

    private void InitializeFilters()
    {
        using var db = new SageLightDbContext();

        // 客户
        var customers = db.CustOrganizations.OrderBy(c => c.Name)
            .Select(c => new { c.CustId, c.Name }).ToList();
        customers.Insert(0, new { CustId = 0, Name = "全部" });
        CmbCustomer.ItemsSource = customers;
        CmbCustomer.DisplayMember = "Name";
        CmbCustomer.SelectedIndex = 0;

        // 业务人员
        var users = db.SysUsers.OrderBy(u => u.Name)
            .Select(u => new { u.UserId, u.Name }).ToList();
        users.Insert(0, new { UserId = 0, Name = "全部" });
        CmbSales.ItemsSource = users;
        CmbSales.DisplayMember = "Name";
        CmbSales.SelectedIndex = 0;

        // 渠道
        var channels = db.CustChannels.OrderBy(c => c.Name).ToList();
        channels.Insert(0, new CustChannel { ChannelId = 0, Name = "全部" });
        CmbChannel.ItemsSource = channels;
        CmbChannel.DisplayMember = "Name";
        CmbChannel.SelectedIndex = 0;

        // 是否结算
        CmbSettlement.ItemsSource = new[] { "全部", "是", "否" };
        CmbSettlement.SelectedIndex = 0;

        // 汇款选项
        CmbPayment.ItemsSource = new[] { "全部", "有汇款", "无汇款", "已完成" };
        CmbPayment.SelectedIndex = 0;

        // 年度筛选
        var annuals = db.ContractBaseInfos
            .Where(c => c.Annual != null)
            .Select(c => c.Annual)
            .Distinct()
            .OrderByDescending(a => a)
            .ToList();
        annuals.Insert(0, "全部");
        CmbAnnual.ItemsSource = annuals;
        CmbAnnual.SelectedIndex = 0;
    }

    #endregion

    #region 筛选事件

    private void TxtKeyword_EditValueChanged(object sender, DevExpress.Xpf.Editors.EditValueChangedEventArgs e)
        => ApplyMemoryFilter();

    private void Filter_Changed(object sender, RoutedEventArgs e)
        => ApplyMemoryFilter();

    private void BtnSearch_Click(object sender, RoutedEventArgs e)
        => LoadData();

    private void ApplyMemoryFilter()
    {
        if (_allRows == null || _allRows.Count == 0) return;

        var filtered = _allRows.AsEnumerable();
        var keyword = TxtKeyword?.Text?.Trim();

        if (!string.IsNullOrWhiteSpace(keyword))
            filtered = filtered.Where(r =>
                (r.Name?.Contains(keyword) == true) ||
                (r.ContractNumber?.Contains(keyword) == true));

        // 客户筛选
        if (CmbCustomer.SelectedItem is { } cust && cust.GetType().GetProperty("CustId")?.GetValue(cust) is int custId && custId > 0)
            filtered = filtered.Where(r => r.Customers?.Contains(CmbCustomer.Text) == true);

        // 渠道筛选
        if (CmbChannel.SelectedItem is CustChannel ch && ch.ChannelId > 0)
            filtered = filtered.Where(r => r.ChannelName == ch.Name);

        // 是否结算
        if (CmbSettlement.SelectedIndex == 1)
            filtered = filtered.Where(r => r.IsSettlement == true);
        else if (CmbSettlement.SelectedIndex == 2)
            filtered = filtered.Where(r => r.IsSettlement != true);

        // 汇款选项
        if (CmbPayment.SelectedIndex == 1)
            filtered = filtered.Where(r => (decimal)(r.HasAmount ?? 0m) > 0);
        else if (CmbPayment.SelectedIndex == 2)
            filtered = filtered.Where(r => (decimal)(r.HasAmount ?? 0m) == 0);
        else if (CmbPayment.SelectedIndex == 3)
            filtered = filtered.Where(r => (decimal)(r.NotHasAmount ?? 0m) == 0);

        // 年度筛选
        if (CmbAnnual.SelectedIndex > 0 && CmbAnnual.SelectedItem is string annual && annual != "全部")
            filtered = filtered.Where(r => r.Annual == annual);

        gridControl.ItemsSource = filtered.ToList();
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
        TxtSumInvoice.Text = list.Sum(r => (decimal)(r.InvoiceAmount ?? 0m)).ToString("N2");
    }

    #endregion

    #region Grid 事件

    private void GridView_FocusedRowChanged(object sender, FocusedRowChangedEventArgs e)
    {
        var count = gridControl.VisibleRowCount;
        // 不在此处更新文本，汇总在底部
    }

    private void ContractNumber_Click(object sender, MouseButtonEventArgs e)
    {
        var row = gridControl.GetFocusedRow() as dynamic;
        if (row == null) return;

        using var db = new SageLightDbContext();
        var contract = db.ContractBaseInfos.Find((int)row.ContractId);
        if (contract != null)
        {
            var window = new CustomerManagement.ContractWindow(contract, Session.CurrentModuleId);
            window.ShowDialog();
            LoadData();
        }
    }

    private void BtnSettlement_Click(object sender, RoutedEventArgs e)
    {
        var row = gridControl.GetFocusedRow() as dynamic;
        if (row == null) return;

        using var db = new SageLightDbContext();
        var contract = db.ContractBaseInfos.Find((int)row.ContractId);
        if (contract != null)
        {
            contract.IsSettlement = !(contract.IsSettlement ?? false);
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
            FileName = $"合同财务汇总_{DateTime.Now:yyyyMMdd}.xlsx"
        };

        if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
        {
            gridView.ExportToXlsx(dialog.FileName);
            MessageBox.Show("导出成功", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    #endregion
}
