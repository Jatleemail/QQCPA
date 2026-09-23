using DevExpress.Data.Linq;
using DevExpress.Xpf.Bars;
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

public partial class InvoiceListPage : UserControl
{
    private EntityServerModeSource _serverSource;
    private SageLightDbContext _queryDbContext;
    private bool _initialized;

    /// <summary>
    /// 发票列表基础SQL，匹配老系统 spGetFina_InvoiceListByCondition
    /// </summary>
    private const string BaseSql = @"
SELECT
    i.InvoiceID,
    ISNULL(i.Title, '') AS Title,
    ISNULL(i.InvoiceCode, '') AS InvoiceCode,
    ISNULL(i.InvoiceNumber, '') AS InvoiceNumber,
    i.Amount,
    i.Type,
    ISNULL(dt.Name, '') AS TypeName,
    i.Status,
    ISNULL(ds.Name, '') AS StatusName,
    ISNULL(si.Name, '') AS InstitutionName,
    ISNULL(co.Name, '') AS CustomerName,
    ISNULL(cb.Name, '') AS ContractName,
    ISNULL(su.Name, '') AS InvoicingUserName,
    ISNULL(i.CompanyName, '') AS CompanyName,
    i.InvoiceDate,
    i.CreateTime,
    i.CreateUserID,
    ISNULL(i.EditorID, '') AS EditorId,
    ISNULL(i.ReaderID, '') AS ReaderId,
    CAST(CASE WHEN i.CreateUserID = {0} OR i.EditorID LIKE '%' + {1} + '%' THEN 1 ELSE 0 END AS int) AS IsEditor
FROM Fina_Invoice i
LEFT JOIN Sys_Dictionary dt ON dt.TableName = 'Fina_Invoice' AND dt.Type = 'InvoiceType' AND dt.DictionaryID = i.Type
LEFT JOIN Sys_Dictionary ds ON ds.TableName = 'Fina_Invoice' AND ds.Type = 'Status' AND ds.DictionaryID = i.Status
LEFT JOIN Sys_Institution si ON si.InstitutionID = i.InstitutionID
LEFT JOIN Cust_Organization co ON co.CustID = i.CustomerID
LEFT JOIN Contract_BaseInfo cb ON cb.ContractID = i.ContractID
LEFT JOIN Sys_User su ON su.UserID = i.InvoicingUser";

    public InvoiceListPage()
    {
        InitializeComponent();
        Loaded += (s, e) =>
        {
            if (!_initialized)
            {
                _initialized = true;
                InitializeFilters();
                InitializeServerMode();
            }
        };
        Unloaded += (s, e) => DisposeServerMode();
    }

    #region EntityServerModeSource

    private void InitializeServerMode()
    {
        _serverSource?.Dispose();
        _queryDbContext?.Dispose();

        _queryDbContext = new SageLightDbContext();

        var currentUserId = Session.CurrentUser?.UserId ?? 0;
        var currentUserIdStr = currentUserId.ToString();

        var queryable = _queryDbContext.InvoiceListRows
            .FromSqlRaw(BaseSql, currentUserId, currentUserIdStr);

        _serverSource = new EntityServerModeSource
        {
            ElementType = typeof(InvoiceListRow),
            KeyExpression = nameof(InvoiceListRow.InvoiceId),
            DefaultSorting = nameof(InvoiceListRow.CreateTime) + " DESC",
            QueryableSource = queryable
        };

        gridControl.ItemsSource = _serverSource;
    }

    private void ReloadData() => InitializeServerMode();

    private void DisposeServerMode()
    {
        _serverSource?.Dispose();
        _queryDbContext?.Dispose();
        _serverSource = null;
        _queryDbContext = null;
    }

    #endregion

    #region 筛选面板

    private void InitializeFilters()
    {
        using var db = new SageLightDbContext();

        // 合同
        var contracts = db.ContractBaseInfos.OrderByDescending(c => c.SignDate)
            .Select(c => new { c.ContractId, c.Name }).ToList();
        contracts.Insert(0, new { ContractId = 0, Name = "全部" });
        CmbContract.ItemsSource = contracts;
        CmbContract.DisplayMember = "Name";
        CmbContract.SelectedIndex = 0;

        // 收款机构
        var institutions = db.SysInstitutions.OrderBy(i => i.Name)
            .Select(i => new { Id = i.InstitutionId, i.Name }).ToList();
        institutions.Insert(0, new { Id = (byte)0, Name = "全部" });
        CmbInstitution.ItemsSource = institutions;
        CmbInstitution.DisplayMember = "Name";
        CmbInstitution.SelectedIndex = 0;

        // 付款单位
        var customers = db.CustOrganizations.OrderBy(c => c.Name)
            .Select(c => new { c.CustId, c.Name }).ToList();
        customers.Insert(0, new { CustId = 0, Name = "全部" });
        CmbCustomer.ItemsSource = customers;
        CmbCustomer.DisplayMember = "Name";
        CmbCustomer.SelectedIndex = 0;

        // 状态
        var statuses = db.SysDictionaries
            .Where(d => d.TableName == "Fina_Invoice" && d.Type == "Status")
            .OrderBy(d => d.Sort).ToList();
        statuses.Insert(0, new SysDictionary { DictionaryId = -1, Name = "全部" });
        CmbStatus.ItemsSource = statuses;
        CmbStatus.DisplayMember = "Name";
        CmbStatus.SelectedIndex = 0;

        // 申请人员
        var users = db.SysUsers.OrderBy(u => u.Name)
            .Select(u => new { u.UserId, u.Name }).ToList();
        users.Insert(0, new { UserId = 0, Name = "全部" });
        CmbInvoicingUser.ItemsSource = users;
        CmbInvoicingUser.DisplayMember = "Name";
        CmbInvoicingUser.SelectedIndex = 0;
    }

    #endregion

    #region 筛选事件

    private void TxtKeyword_EditValueChanged(object sender, DevExpress.Xpf.Editors.EditValueChangedEventArgs e)
        => ReloadData();

    private void Filter_Changed(object sender, RoutedEventArgs e)
        => ReloadData();

    private void BtnSearch_Click(object sender, RoutedEventArgs e)
        => ReloadData();

    #endregion

    #region 工具栏事件

    private void BtnAdd_Click(object sender, ItemClickEventArgs e)
    {
        if (!Session.CanCreate(Session.CurrentModuleId))
        {
            MessageBox.Show("您没有新增发票的权限", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var window = new InvoiceWindow(moduleCode: Session.CurrentModuleId);
        if (window.ShowDialog() == true)
            ReloadData();
    }

    private void BtnEdit_Click(object sender, ItemClickEventArgs e)
    {
        if (!Session.CanModify(Session.CurrentModuleId))
        {
            MessageBox.Show("您没有修改发票的权限", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (gridControl.GetFocusedRow() is not InvoiceListRow row)
            return;

        using var db = new SageLightDbContext();
        var entity = db.FinaInvoices.Find(row.InvoiceId);
        if (entity == null) return;

        var window = new InvoiceWindow(entity, Session.CurrentModuleId);
        if (window.ShowDialog() == true)
            ReloadData();
    }

    private void BtnDelete_Click(object sender, ItemClickEventArgs e)
    {
        if (!Session.CanDelete(Session.CurrentModuleId))
        {
            MessageBox.Show("您没有删除发票的权限", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (gridControl.GetFocusedRow() is not InvoiceListRow row)
            return;

        var result = MessageBox.Show($"确定要删除发票「{row.Title}」吗？",
            "确认删除", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (result != MessageBoxResult.Yes) return;

        using var db = new SageLightDbContext();
        var entity = db.FinaInvoices.Find(row.InvoiceId);
        if (entity != null)
        {
            db.FinaInvoices.Remove(entity);
            db.SaveChanges();
            ReloadData();
        }
    }

    private void BtnRefresh_Click(object sender, ItemClickEventArgs e) => ReloadData();

    private void BtnExport_Click(object sender, ItemClickEventArgs e)
    {
        var dialog = new System.Windows.Forms.SaveFileDialog
        {
            Filter = "Excel Files (*.xlsx)|*.xlsx",
            FileName = $"发票列表_{DateTime.Now:yyyyMMdd}.xlsx"
        };

        if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
        {
            gridView.ExportToXlsx(dialog.FileName);
            MessageBox.Show("导出成功", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    #endregion

    #region Grid 事件

    private void InvoiceName_Click(object sender, MouseButtonEventArgs e)
    {
        if (!Session.CanModify(Session.CurrentModuleId))
        {
            MessageBox.Show("您没有修改发票的权限", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (gridControl.GetFocusedRow() is not InvoiceListRow row)
            return;

        using var db = new SageLightDbContext();
        var entity = db.FinaInvoices.Find(row.InvoiceId);
        if (entity == null) return;

        var window = new InvoiceWindow(entity, Session.CurrentModuleId);
        if (window.ShowDialog() == true)
            ReloadData();
    }

    private void GridView_FocusedRowChanged(object sender, FocusedRowChangedEventArgs e)
    {
        var count = gridControl.VisibleRowCount;
        TxtRecordCount.Text = $"共 {count} 条记录";
    }

    private void MenuIcon_Click(object sender, MouseButtonEventArgs e)
    {
        if (gridControl.GetFocusedRow() is not InvoiceListRow row)
            return;

        var menu = new ContextMenu();
        bool isAdmin = Session.CurrentUser?.LoginName == "admin";
        int currentUserId = Session.CurrentUser?.UserId ?? 0;

        bool canManage = isAdmin || row.IsEditor == 1;

        if (canManage)
        {
            var shareItem = new MenuItem { Header = "共享设置" };
            shareItem.Click += (s, args) =>
                MessageBox.Show($"共享设置：发票「{row.Title}」", "共享设置",
                    MessageBoxButton.OK, MessageBoxImage.Information);
            menu.Items.Add(shareItem);
        }

        if (canManage)
        {
            var modifyItem = new MenuItem { Header = "修改" };
            modifyItem.Click += (s, args) =>
            {
                using var db = new SageLightDbContext();
                var entity = db.FinaInvoices.Find(row.InvoiceId);
                if (entity != null)
                {
                    var window = new InvoiceWindow(entity, Session.CurrentModuleId);
                    if (window.ShowDialog() == true) ReloadData();
                }
            };
            menu.Items.Add(modifyItem);
        }

        if (canManage)
        {
            var deleteItem = new MenuItem { Header = "删除" };
            deleteItem.Click += (s, args) =>
            {
                var result = MessageBox.Show($"确定要删除发票「{row.Title}」吗？",
                    "确认删除", MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (result != MessageBoxResult.Yes) return;

                using var db = new SageLightDbContext();
                var entity = db.FinaInvoices.Find(row.InvoiceId);
                if (entity != null)
                {
                    db.FinaInvoices.Remove(entity);
                    db.SaveChanges();
                    ReloadData();
                }
            };
            menu.Items.Add(deleteItem);
        }

        if (menu.Items.Count > 0)
            menu.IsOpen = true;
    }

    #endregion

    #region 搜索面板显隐

    /// <summary>搜索面板展开宽度：维持老系统 310px 查询面板的量级。</summary>
    private const double SearchPanelDefaultWidth = 310;

    /// <summary>切换搜索面板（面板 + Splitter + 列宽一起切，拖过的宽度记在面板上）。</summary>
    private void ToggleSearchPanel()
    {
        var visible = SearchPanelToggle.Toggle(SearchPanel, SearchSplitter, SearchColumn, SearchPanelDefaultWidth);
        btnSearchPanel.Content = visible ? "收起面板" : "搜索面板";
    }

    private void BtnSearchPanel_ItemClick(object sender, DevExpress.Xpf.Bars.ItemClickEventArgs e) => ToggleSearchPanel();

    #endregion
}
