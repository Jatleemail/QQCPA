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
    /// 基础 SQL（不含 IsEditor 列）：LEFT JOIN 翻译字典和关联表，匹配老系统 spGetContract_BaseInfoByCondition。
    /// 字面量内联（常量，非用户输入）；WHERE 由 BuildListSql(where, keywordWhere) 拼接。
    /// 字段以 c. 限定，避免 JOIN 列名歧义。无用户参数，便于测试直查。
    /// </summary>
    private const string BaseSql = @"
SELECT
    c.ContractID,
    ISNULL(c.Name, '') AS Name,
    ISNULL(dbo.F_GetContracttNumber(c.ContractID), '') AS ContractNumber,
    ISNULL(c.Name, '') + ' (' + ISNULL(dbo.F_GetContracttNumber(c.ContractID), '') + ')' AS NameWithNumber,
    ISNULL(dbo.F_SplitValueToName('Sys_Institution', c.InstitutionID, ','), '') AS InstitutionName,
    ISNULL(dbo.F_SplitValueToName('Cust_Organization', c.Customers, ','), '') AS CustName,
    ISNULL(dbo.F_SplitValueToName('Cust_Organization', c.ServiceOrganization, ','), '') AS ServiceName,
    ISNULL(ch.Name, '') AS ChannelName,
    ISNULL(dbo.F_SplitValueToName('Sys_User', c.SalesUserID, ','), '') AS SalesName,
    ISNULL(d.Name, '') AS StatusName,
    c.Status,
    c.BeginDate,
    c.EndDate,
    c.CreateUserID,
    ISNULL(c.EditorID, '') AS EditorId,
    ISNULL(c.ReaderID, '') AS ReaderId,
    ISNULL(c.IsReturn, 0) AS IsReturn
FROM Contract_BaseInfo c
LEFT JOIN Sys_Dictionary d ON d.TableName = 'Contract_BaseInfo' AND d.Type = 'Status' AND d.DictionaryID = c.Status
LEFT JOIN Cust_Channel ch ON ch.ChannelID = c.ChannelID";

    /// <summary>
    /// IsEditor 列片段：需当前用户 ID（@p0）/字符串（@p1）参数。所有 FromSqlRaw 查询均附加，
    /// 因 ContractListRow.IsEditor 为必需列。
    /// </summary>
    private const string IsEditorColumnSql = @",
    CAST(CASE WHEN c.CreateUserID = @p0 OR c.EditorID LIKE '%' + @p1 + '%' THEN 1 ELSE 0 END AS int) AS IsEditor";

    /// <summary>
    /// 合同表字段别名前缀映射（FROM Contract_BaseInfo c），消除 JOIN Sys_Dictionary 列名歧义。
    /// </summary>
    private static readonly Dictionary<string, string> FieldQualifiers = new()
    {
        ["ChannelID"] = "c.ChannelID",
        ["Customers"] = "c.Customers",
        ["InstitutionID"] = "c.InstitutionID",
        ["BeginDate"] = "c.BeginDate",
        ["EndDate"] = "c.EndDate"
    };

    /// <summary>
    /// 拼接基础 SQL（含 IsEditor 列）+ WHERE。where 来自 CombinationFilter（已转义），
    /// keywordWhere 来自 ContractFilter.BuildKeywordWhere（已转义）。两者均可空。
    /// SQL 含 @p0/@p1 参数占位，调用方需传入 currentUserId / currentUserIdStr。
    /// 公开供测试。
    /// </summary>
    public static string BuildListSql(string where, string keywordWhere)
    {
        var hasWhere = !string.IsNullOrEmpty(where) || !string.IsNullOrEmpty(keywordWhere);
        var qualified = where ?? string.Empty;
        foreach (var kv in FieldQualifiers)
            qualified = QualifyField(qualified, kv.Key, kv.Value);
        var combined = qualified + (keywordWhere ?? string.Empty);
        var sql = BaseSql.Replace("AS IsReturn\nFROM", "AS IsReturn" + IsEditorColumnSql + "\nFROM");
        return hasWhere ? sql + " WHERE 1=1" + combined : sql;
    }

    private static string QualifyField(string text, string field, string qualified)
    {
        text = text.Replace($"cast({field} as nvarchar)", $"cast({qualified} as nvarchar)");
        text = text.Replace($" AND {field} like ", $" AND {qualified} like ");
        text = text.Replace($"isnull({field},", $"isnull({qualified},");
        return text;
    }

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

        var filter = BuildFilterFromUi();
        var where = CombinationFilter.BuildWhere(filter.BuildFilters());
        var keywordWhere = filter.BuildKeywordWhere();
        _currentWhere = where;
        _currentKeywordWhere = keywordWhere;

        var currentUserId = Session.CurrentUser?.UserId ?? 0;
        var sql = BuildListSql(where, keywordWhere);
        var parameters = new List<object> { currentUserId, currentUserId.ToString() };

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
        UpdateRecordCount();
    }

    /// <summary>
    /// 从 UI 控件收集筛选条件为 ContractFilter。
    /// </summary>
    private ContractFilter BuildFilterFromUi()
    {
        var filter = new ContractFilter
        {
            Keyword = TxtKeyword?.Text?.Trim(),
            ChannelId = CmbChannelFilter?.EditValue as int?,
            InstitutionId = CmbInstitutionFilter?.EditValue as string
        };
        // 客户下拉 EditValue 为 int (CustId)
        if (CmbCustomerFilter?.EditValue is int custId)
            filter.CustomerId = custId;
        if (DatBeginFrom?.EditValue is DateTime bf && DatBeginTo?.EditValue is DateTime bt)
        {
            filter.BeginDateFrom = bf;
            filter.BeginDateTo = bt;
        }
        if (DatEndFrom?.EditValue is DateTime ef && DatEndTo?.EditValue is DateTime et)
        {
            filter.EndDateFrom = ef;
            filter.EndDateTo = et;
        }
        return filter;
    }

    /// <summary>当前 WHERE 片段（不含 keyword），供 UpdateRecordCount 复用。</summary>
    private string _currentWhere;
    private string _currentKeywordWhere;

    /// <summary>
    /// 返回给定条件下的总记录数。静态：不依赖 UI 实例，供后端直测。
    /// 需当前用户 ID 参数（IsEditor 列依赖）。
    /// </summary>
    public static int CountRows(string where, string keywordWhere, int currentUserId)
    {
        using var db = new SageLightDbContext();
        var sql = BuildListSql(where, keywordWhere);
        return db.ContractListRows
            .FromSqlRaw(sql, currentUserId, currentUserId.ToString())
            .Count();
    }

    private void UpdateRecordCount()
    {
        var currentUserId = Session.CurrentUser?.UserId ?? 0;
        var count = CountRows(_currentWhere, _currentKeywordWhere, currentUserId);
        if (TxtRecordCount != null)
            TxtRecordCount.Text = $"共 {count} 条";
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
