using DevExpress.Data.Linq;
using DevExpress.Xpf.Grid;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace QQCPA.Views.CustomerManagement;

public partial class SalesChannelListPage : UserControl
{
    private EntityServerModeSource _serverSource;
    private SageLightDbContext _queryDbContext;
    private bool _initialized;

    // 筛选状态
    private string _keywordFilter = "";
    private List<int> _selectedSalesIds = new();
    private List<int> _selectedOrgTypeIds = new();
    private List<int> _selectedSourceIds = new();
    private bool _suppressFilterEvent;

    /// <summary>
    /// 基础 SQL：LEFT JOIN Sys_Dictionary 翻译状态/组织形式/来源。
    /// 匹配老系统双重过滤: TableName="Cust_Channel" + Type。
    /// Cust_Channel.Sales 存的是逗号分隔的 Sys_User.UserID（老系统靠
    /// CustomerDataConverter('AllUserIDs') 译名），这里用 OUTER APPLY + STRING_AGG
    /// 在 SQL 层集合化翻译，避免逐行调用 F_SplitValueToName 的标量函数性能坑。
    /// </summary>
    private const string BaseSql = @"
SELECT
    ch.ChannelID,
    ch.Name,
    ISNULL(d1.Name, '') AS StatusName,
    ISNULL(d2.Name, '') AS OrganizationTypeName,
    ISNULL(d3.Name, '') AS SourceName,
    ISNULL(sales.Names, '') AS SalesName,
    ISNULL(ch.Des, '') AS Des,
    ch.FoundTime,
    ch.CreateUserID,
    ISNULL(ch.EditorID, '') AS EditorId,
    ISNULL(ch.ReaderID, '') AS ReaderId
FROM Cust_Channel ch
LEFT JOIN Sys_Dictionary d1 ON d1.TableName = @p0 AND d1.Type = @p1 AND d1.DictionaryID = ch.Status
LEFT JOIN Sys_Dictionary d2 ON d2.TableName = @p2 AND d2.Type = @p3 AND d2.DictionaryID = ch.OrganizationType
LEFT JOIN Sys_Dictionary d3 ON d3.TableName = @p4 AND d3.Type = @p5 AND d3.DictionaryID = ch.Source
OUTER APPLY (
    SELECT STRING_AGG(u.Name, ',') AS Names
    FROM Sys_User u
    WHERE u.UserID IN (
        SELECT TRY_CAST(s.value AS int)
        FROM STRING_SPLIT(ISNULL(ch.Sales, ''), ',') s
    )
) sales";

    public SalesChannelListPage()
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

    #region EntityServerModeSource 生命周期

    private void InitializeServerMode()
    {
        _serverSource?.Dispose();
        _queryDbContext?.Dispose();

        _queryDbContext = new SageLightDbContext();

        var sql = BuildFilteredSql();
        var parameters = BuildParameters();

        var queryable = _queryDbContext.SalesChannelListRows
            .FromSqlRaw(sql, parameters);

        _serverSource = new EntityServerModeSource
        {
            ElementType = typeof(SalesChannelListRow),
            KeyExpression = nameof(SalesChannelListRow.ChannelId),
            DefaultSorting = nameof(SalesChannelListRow.Name),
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

    #region 动态 SQL 构建

    private string BuildFilteredSql()
    {
        var sql = BaseSql;
        var conditions = new List<string>();

        // 注意：基础 SQL 中 LEFT JOIN 已使用 @p0..@p5 共 6 个固定参数。
        // 关键字筛选追加为第 7 个参数 @p6，使用命名占位符避免与 EF FromSqlRaw 的 {n}
        // 位置占位符语义混淆（{0} 会被替换为 @p0，从而与字典 TableName 参数冲突）。
        if (!string.IsNullOrWhiteSpace(_keywordFilter))
        {
            conditions.Add("ch.Name LIKE @p6");
        }

        if (_selectedSalesIds.Count > 0)
        {
            // Sales 是逗号分隔的用户ID字符串：',' + Sales + ',' LIKE '%,id,%'
            var salesConditions = _selectedSalesIds
                .Select(id => $"',' + ISNULL(ch.Sales, '') + ',' LIKE '%,{id},%'");
            conditions.Add($"({string.Join(" OR ", salesConditions)})");
        }

        if (_selectedOrgTypeIds.Count > 0)
        {
            var ids = string.Join(",", _selectedOrgTypeIds);
            conditions.Add($"ch.OrganizationType IN ({ids})");
        }

        if (_selectedSourceIds.Count > 0)
        {
            var ids = string.Join(",", _selectedSourceIds);
            conditions.Add($"ch.Source IN ({ids})");
        }

        if (conditions.Count > 0)
        {
            sql += "\nWHERE " + string.Join("\nAND ", conditions);
        }

        // 不能在 raw SQL 末尾追加 ORDER BY：EntityServerModeSource 会通过
        // DefaultSorting 在外层包一层 SELECT ... ORDER BY，SQL Server 不允许
        // 子查询中含 ORDER BY（除非配合 TOP/OFFSET），会触发错误并导致 Grid 无数据。
        // 排序由 DefaultSorting / 用户点击列头下推到外层 OrderBy 处理。
        return sql;
    }

    private object[] BuildParameters()
    {
        var parameters = new List<object>
        {
            "Cust_Channel", DictType.Status,
            "Cust_Channel", DictType.OrganizationalType,
            "Cust_Channel", DictType.CustomerSource
        };

        if (!string.IsNullOrWhiteSpace(_keywordFilter))
        {
            parameters.Add($"%{_keywordFilter}%");
        }

        return parameters.ToArray();
    }

    #endregion

    #region 筛选面板初始化

    private void InitializeFilters()
    {
        using var db = new SageLightDbContext();

        // 业务人员筛选（仅 admin 可见，匹配老系统 isSupperUser 逻辑）
        bool isAdmin = Session.CurrentUser?.LoginName == "admin";
        ExpSales.Visibility = isAdmin ? Visibility.Visible : Visibility.Collapsed;

        if (isAdmin)
        {
            // 只列业务人员角色（45）授权用户
            var users = RoleUserService.GetUsersInRole(db, RoleUserService.BusinessRoleId)
                .Select(u => new SalesFilterItem { UserId = u.UserId, Name = u.Name })
                .ToList();
            LstSalesFilter.DisplayMemberPath = nameof(SalesFilterItem.Name);
            LstSalesFilter.SelectedValuePath = nameof(SalesFilterItem.UserId);
            LstSalesFilter.ItemsSource = users;
        }

        // 组织形式筛选 (匹配老系统: TableName="Cust_Channel" + Type="OrganizationalType")
        var orgTypes = db.SysDictionaries
            .Where(d => d.TableName == "Cust_Channel" && d.Type == DictType.OrganizationalType)
            .OrderBy(d => d.Sort)
            .ToList();
        LstOrgTypeFilter.DisplayMemberPath = nameof(SysDictionary.Name);
        LstOrgTypeFilter.SelectedValuePath = nameof(SysDictionary.DictionaryId);
        LstOrgTypeFilter.ItemsSource = orgTypes;

        // 来源筛选 (匹配老系统: TableName="Cust_Channel" + Type="CustomerSource")
        var sources = db.SysDictionaries
            .Where(d => d.TableName == "Cust_Channel" && d.Type == DictType.CustomerSource)
            .OrderBy(d => d.Sort)
            .ToList();
        LstSourceFilter.DisplayMemberPath = nameof(SysDictionary.Name);
        LstSourceFilter.SelectedValuePath = nameof(SysDictionary.DictionaryId);
        LstSourceFilter.ItemsSource = sources;
    }

    /// <summary>业务人员筛选条目（强类型，避免 dynamic 反射）</summary>
    private sealed class SalesFilterItem
    {
        public int UserId { get; set; }
        public string Name { get; set; } = string.Empty;
    }

    #endregion

    #region 筛选事件

    private void TxtKeyword_EditValueChanged(object sender, DevExpress.Xpf.Editors.EditValueChangedEventArgs e)
    {
        _keywordFilter = TxtKeyword.Text?.Trim() ?? "";
        ReloadData();
    }

    private void Filter_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressFilterEvent) return;

        // 业务人员是 SalesFilterItem，其它两个是 SysDictionary —— 全部强类型，避免 dynamic。
        _selectedSalesIds = LstSalesFilter.SelectedItems
            .OfType<SalesFilterItem>()
            .Select(i => i.UserId)
            .ToList();

        _selectedOrgTypeIds = LstOrgTypeFilter.SelectedItems
            .OfType<SysDictionary>()
            .Select(d => (int)d.DictionaryId)
            .ToList();

        _selectedSourceIds = LstSourceFilter.SelectedItems
            .OfType<SysDictionary>()
            .Select(d => (int)d.DictionaryId)
            .ToList();

        ReloadData();
    }

    #endregion

    #region 工具栏事件

    private void BtnAdd_Click(object sender, DevExpress.Xpf.Bars.ItemClickEventArgs e)
    {
        if (!Session.CanCreate(Session.CurrentModuleId))
        {
            MessageBox.Show("您没有新增销售渠道的权限", "提示",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var window = new SalesChannelWindow(moduleCode: Session.CurrentModuleId);
        if (window.ShowDialog() == true)
            ReloadData();
    }

    private void BtnEdit_Click(object sender, DevExpress.Xpf.Bars.ItemClickEventArgs e)
    {
        if (!Session.CanModify(Session.CurrentModuleId))
        {
            MessageBox.Show("您没有修改销售渠道的权限", "提示",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (gridControl.GetFocusedRow() is not SalesChannelListRow row)
            return;

        using var db = new SageLightDbContext();
        var entity = db.CustChannels.Find(row.ChannelId);
        if (entity == null) return;

        var window = new SalesChannelWindow(entity, Session.CurrentModuleId);
        if (window.ShowDialog() == true)
            ReloadData();
    }

    private void BtnDelete_Click(object sender, DevExpress.Xpf.Bars.ItemClickEventArgs e)
    {
        if (!Session.CanDelete(Session.CurrentModuleId))
        {
            MessageBox.Show("您没有删除销售渠道的权限", "提示",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (gridControl.GetFocusedRow() is not SalesChannelListRow row)
            return;

        var result = MessageBox.Show($"确定要删除销售渠道「{row.Name}」吗？",
            "确认删除", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (result != MessageBoxResult.Yes) return;

        using var db = new SageLightDbContext();
        var entity = db.CustChannels.Find(row.ChannelId);
        if (entity != null)
        {
            db.CustChannels.Remove(entity);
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
        string? path = null;
        var exported = GridExportHelper.ExportWithFieldSelection(gridView, "选择导出字段", () =>
        {
            var dialog = new System.Windows.Forms.SaveFileDialog
            {
                Filter = "Excel Files (*.xlsx)|*.xlsx",
                FileName = $"销售渠道_{DateTime.Now:yyyyMMdd}.xlsx"
            };
            if (dialog.ShowDialog() != System.Windows.Forms.DialogResult.OK) return null;
            path = dialog.FileName;
            return path;
        });
        if (!exported) return;

        MessageBox.Show("导出成功", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    #endregion

    #region Grid 事件

    /// <summary>
    /// 名称列点击 → 打开编辑窗口（匹配老系统 ChannelHyperLink_Click）
    /// </summary>
    private void NameColumn_Click(object sender, MouseButtonEventArgs e)
    {
        if (!Session.CanModify(Session.CurrentModuleId))
        {
            MessageBox.Show("您没有修改销售渠道的权限", "提示",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (gridControl.GetFocusedRow() is not SalesChannelListRow row)
            return;

        using var db = new SageLightDbContext();
        var entity = db.CustChannels.Find(row.ChannelId);
        if (entity == null) return;

        var window = new SalesChannelWindow(entity, Session.CurrentModuleId);
        if (window.ShowDialog() == true)
            ReloadData();
    }

    /// <summary>
    /// 行选中变化 → 更新右键菜单可用性
    /// </summary>
    private void GridView_FocusedRowChanged(object sender, FocusedRowChangedEventArgs e)
    {
        // 更新记录数显示
        var count = gridControl.VisibleRowCount;
        TxtRecordCount.Text = $"共 {count} 条记录";
    }

    /// <summary>
    /// 菜单图标点击 → 弹出右键菜单（匹配老系统 imgMenu_MouseLeftButtonUp）
    /// </summary>
    private void MenuIcon_Click(object sender, MouseButtonEventArgs e)
    {
        if (gridControl.GetFocusedRow() is not SalesChannelListRow row)
            return;

        var menu = new ContextMenu();
        bool isAdmin = Session.CurrentUser?.LoginName == "admin";
        int currentUserId = Session.CurrentUser?.UserId ?? 0;

        // 匹配老系统权限判断
        bool canManage = isAdmin || row.CreateUserId == currentUserId;
        bool canEdit = canManage
            || (!string.IsNullOrEmpty(row.EditorId) && row.EditorId.Contains(currentUserId.ToString()));

        if (canManage)
        {
            var shareItem = new MenuItem { Header = "共享设置" };
            shareItem.Click += (s, args) => ShareChannel(row);
            menu.Items.Add(shareItem);
        }

        if (canEdit)
        {
            var modifyItem = new MenuItem { Header = "修改" };
            modifyItem.Click += (s, args) =>
            {
                using var db = new SageLightDbContext();
                var entity = db.CustChannels.Find(row.ChannelId);
                if (entity != null)
                {
                    var window = new SalesChannelWindow(entity, Session.CurrentModuleId);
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
                var result = MessageBox.Show($"确定要删除销售渠道「{row.Name}」吗？",
                    "确认删除", MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (result != MessageBoxResult.Yes) return;

                using var db = new SageLightDbContext();
                var entity = db.CustChannels.Find(row.ChannelId);
                if (entity != null)
                {
                    db.CustChannels.Remove(entity);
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

    /// <summary>
    /// 共享设置（匹配老系统 ShareWindow）
    /// </summary>
    private void ShareChannel(SalesChannelListRow row)
    {
        MessageBox.Show($"共享设置功能：渠道「{row.Name}」(ID={row.ChannelId})", "共享设置",
            MessageBoxButton.OK, MessageBoxImage.Information);
        // TODO: 实现完整的共享设置窗口（匹配老系统 ShareWindow）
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
