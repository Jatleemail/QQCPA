using DevExpress.Data.Linq;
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

namespace QQCPA.Views.CustomerManagement;

public partial class ContractListPage : UserControl
{
    private EntityServerModeSource _serverSource;
    private SageLightDbContext _queryDbContext;
    private bool _initialized;

    /// <summary>
    /// 基础 SQL：LEFT JOIN 翻译字典和关联表，匹配老系统 spGetContract_BaseInfoByCondition。
    /// </summary>
    private const string BaseSql = @"
SELECT
    c.ContractID,
    ISNULL(c.Name, '') AS Name,
    ISNULL(c.ContractNumber, '') AS ContractNumber,
    ISNULL(c.InstitutionName, '') AS InstitutionName,
    ISNULL(c.Customers, '') AS CustName,
    ISNULL(c.ServiceOrganization, '') AS ServiceName,
    ISNULL(ch.Name, '') AS ChannelName,
    ISNULL(c.SalesName, '') AS SalesName,
    ISNULL(d.Name, '') AS StatusName,
    c.Status,
    c.BeginDate,
    c.EndDate,
    c.CreateUserID,
    ISNULL(c.EditorID, '') AS EditorId,
    ISNULL(c.ReaderID, '') AS ReaderId,
    CAST(CASE WHEN c.CreateUserID = {2} OR c.EditorID LIKE '%' + {3} + '%' THEN 1 ELSE 0 END AS int) AS IsEditor
FROM Contract_BaseInfo c
LEFT JOIN Sys_Dictionary d ON d.TableName = {0} AND d.Type = {1} AND d.DictionaryID = c.Status
LEFT JOIN Cust_Channel ch ON ch.ChannelID = c.ChannelID";

    public ContractListPage()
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

        var sql = BaseSql;
        var parameters = new List<object>
        {
            "Contract_BaseInfo", "Status",
            currentUserId, currentUserIdStr
        };

        var queryable = _queryDbContext.ContractListRows
            .FromSqlRaw(sql, parameters.ToArray());

        _serverSource = new EntityServerModeSource
        {
            ElementType = typeof(ContractListRow),
            KeyExpression = nameof(ContractListRow.ContractId),
            DefaultSorting = nameof(ContractListRow.ContractNumber),
            QueryableSource = queryable
        };

        gridControl.ItemsSource = _serverSource;
    }

    private void ReloadData()
    {
        InitializeServerMode();
    }

    private void DisposeServerMode()
    {
        _serverSource?.Dispose();
        _queryDbContext?.Dispose();
        _serverSource = null;
        _queryDbContext = null;
    }

    #endregion

    #region 筛选面板初始化

    private void InitializeFilters()
    {
        using var db = new SageLightDbContext();

        // 销售渠道
        var channels = db.CustChannels.OrderBy(c => c.Name).ToList();
        channels.Insert(0, new CustChannel { ChannelId = 0, Name = "全部" });
        CmbChannelFilter.ItemsSource = channels;
        CmbChannelFilter.DisplayMember = "Name";
        CmbChannelFilter.SelectedIndex = 0;

        // 客户
        var customers = db.CustOrganizations.OrderBy(c => c.Name)
            .Select(c => new { c.CustId, c.Name }).ToList();
        customers.Insert(0, new { CustId = 0, Name = "全部" });
        CmbCustomerFilter.ItemsSource = customers;
        CmbCustomerFilter.DisplayMember = "Name";
        CmbCustomerFilter.SelectedIndex = 0;

        // 机构 (InstitutionId 是 byte 类型)
        var institutions = db.SysInstitutions.OrderBy(i => i.Name)
            .Select(i => new { Id = i.InstitutionId.ToString(), i.Name }).ToList();
        institutions.Insert(0, new { Id = "-1", Name = "全部" });
        CmbInstitutionFilter.ItemsSource = institutions;
        CmbInstitutionFilter.DisplayMember = "Name";
        CmbInstitutionFilter.SelectedIndex = 0;
    }

    #endregion

    #region 筛选事件

    private void TxtKeyword_EditValueChanged(object sender, DevExpress.Xpf.Editors.EditValueChangedEventArgs e)
    {
        ReloadData();
    }

    private void CmbChannelFilter_Changed(object sender, RoutedEventArgs e)
    {
        ReloadData();
    }

    private void CmbCustomerFilter_Changed(object sender, RoutedEventArgs e)
    {
        ReloadData();
    }

    private void CmbInstitutionFilter_Changed(object sender, RoutedEventArgs e)
    {
        ReloadData();
    }

    private void BtnSearch_Click(object sender, RoutedEventArgs e)
    {
        ReloadData();
    }

    #endregion

    #region 工具栏事件

    private void BtnAdd_Click(object sender, DevExpress.Xpf.Bars.ItemClickEventArgs e)
    {
        if (!Session.CanCreate(Session.CurrentModuleId))
        {
            MessageBox.Show("您没有新增合同的权限", "提示",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var window = new ContractWindow(moduleCode: Session.CurrentModuleId);
        if (window.ShowDialog() == true)
            ReloadData();
    }

    private void BtnEdit_Click(object sender, DevExpress.Xpf.Bars.ItemClickEventArgs e)
    {
        if (!Session.CanModify(Session.CurrentModuleId))
        {
            MessageBox.Show("您没有修改合同的权限", "提示",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (gridControl.GetFocusedRow() is not ContractListRow row)
            return;

        using var db = new SageLightDbContext();
        var entity = db.ContractBaseInfos.Find(row.ContractId);
        if (entity == null) return;

        var window = new ContractWindow(entity, Session.CurrentModuleId);
        if (window.ShowDialog() == true)
            ReloadData();
    }

    private void BtnDelete_Click(object sender, DevExpress.Xpf.Bars.ItemClickEventArgs e)
    {
        if (!Session.CanDelete(Session.CurrentModuleId))
        {
            MessageBox.Show("您没有删除合同的权限", "提示",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (gridControl.GetFocusedRow() is not ContractListRow row)
            return;

        var result = MessageBox.Show($"确定要删除合同「{row.Name}」吗？",
            "确认删除", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (result != MessageBoxResult.Yes) return;

        using var db = new SageLightDbContext();
        var entity = db.ContractBaseInfos.Find(row.ContractId);
        if (entity != null)
        {
            db.ContractBaseInfos.Remove(entity);
            db.SaveChanges();
            ReloadData();
        }
    }

    private void BtnRefresh_Click(object sender, DevExpress.Xpf.Bars.ItemClickEventArgs e)
    {
        ReloadData();
    }

    private void BtnExport_Click(object sender, DevExpress.Xpf.Bars.ItemClickEventArgs e)
    {
        var dialog = new System.Windows.Forms.SaveFileDialog
        {
            Filter = "Excel Files (*.xlsx)|*.xlsx",
            FileName = $"合同列表_{DateTime.Now:yyyyMMdd}.xlsx"
        };

        if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
        {
            gridView.ExportToXlsx(dialog.FileName);
            MessageBox.Show("导出成功", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    #endregion

    #region Grid 事件

    private void ContractNumber_Click(object sender, MouseButtonEventArgs e)
    {
        if (!Session.CanModify(Session.CurrentModuleId))
        {
            MessageBox.Show("您没有修改合同的权限", "提示",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (gridControl.GetFocusedRow() is not ContractListRow row)
            return;

        using var db = new SageLightDbContext();
        var entity = db.ContractBaseInfos.Find(row.ContractId);
        if (entity == null) return;

        var window = new ContractWindow(entity, Session.CurrentModuleId);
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
        if (gridControl.GetFocusedRow() is not ContractListRow row)
            return;

        var menu = new ContextMenu();
        bool isAdmin = Session.CurrentUser?.LoginName == "admin";
        int currentUserId = Session.CurrentUser?.UserId ?? 0;

        bool canManage = isAdmin || row.IsEditor == 1;

        if (canManage)
        {
            var shareItem = new MenuItem { Header = "共享设置" };
            shareItem.Click += (s, args) => ShareContract(row);
            menu.Items.Add(shareItem);
        }

        if (canManage)
        {
            var modifyItem = new MenuItem { Header = "修改" };
            modifyItem.Click += (s, args) =>
            {
                using var db = new SageLightDbContext();
                var entity = db.ContractBaseInfos.Find(row.ContractId);
                if (entity != null)
                {
                    var window = new ContractWindow(entity, Session.CurrentModuleId);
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
                var result = MessageBox.Show($"确定要删除合同「{row.Name}」吗？",
                    "确认删除", MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (result != MessageBoxResult.Yes) return;

                using var db = new SageLightDbContext();
                var entity = db.ContractBaseInfos.Find(row.ContractId);
                if (entity != null)
                {
                    db.ContractBaseInfos.Remove(entity);
                    db.SaveChanges();
                    ReloadData();
                }
            };
            menu.Items.Add(deleteItem);
        }

        if (menu.Items.Count > 0)
        {
            menu.IsOpen = true;
        }
    }

    private void ShareContract(ContractListRow row)
    {
        MessageBox.Show($"共享设置功能：合同「{row.Name}」(ID={row.ContractId})", "共享设置",
            MessageBoxButton.OK, MessageBoxImage.Information);
    }

    #endregion
}
