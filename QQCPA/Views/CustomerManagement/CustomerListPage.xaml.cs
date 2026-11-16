using DevExpress.Data.Linq;
using DevExpress.Xpf.Grid;
using Microsoft.EntityFrameworkCore;
using QQCPA.Controls;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Views.KnowledgeManagement;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace QQCPA.Views.CustomerManagement;

public partial class CustomerListPage : UserControl
{
    private EntityServerModeSource _serverSource;
    private SageLightDbContext _queryDbContext;
    private bool _initialized;
    private string _currentWhere;

    /// <summary>
    /// 客户列表基础 SQL（不含 WHERE）。字典类型字面量直接内联（常量，非用户输入）。
    /// WHERE 片段由 BuildListSql(where) 拼接，其中 where 来自 CombinationFilter.BuildWhere
    /// —— 列名经 CustomerFilter.AllowedFields 白名单、值经单引号转义。
    /// 与老系统 spGetCust_OrganizationByCondition(filterStr) 同款。
    /// 销售名原为逐行调 F_SplitValueToName（标量函数 SQL Server 2022 也不内联，
    /// 6807 行客户约 3 秒），改为 OUTER APPLY + STRING_AGG 集合化。
    /// </summary>
    private const string CustomerListSqlBase = @"
SELECT
    c.CustID,
    c.Name,
    ISNULL(d1.Name, '') AS CustomerTypeName,
    ISNULL(ch.Name, '') AS ChannelName,
    ISNULL(sales.Names, '') AS SalesName,
    ISNULL(cp.ContactNames, '') AS ConnectionPersonNames,
    ISNULL(d2.Name, '') AS OrganizationTypeName,
    ISNULL(d3.Name, '') AS TradeName,
    ISNULL(d4.Name, '') AS StatusName,
    c.CreateTime
FROM Cust_Organization c
LEFT JOIN Sys_Dictionary d1
    ON d1.Type = 'CustomerType' AND d1.DictionaryID = c.CustomerType
LEFT JOIN Cust_Channel ch
    ON ch.ChannelID = c.Channel
LEFT JOIN Sys_Dictionary d2
    ON d2.Type = 'OrganizationalType' AND d2.DictionaryID = c.OrganizationType
LEFT JOIN Sys_Dictionary d3
    ON d3.Type = 'Industry' AND d3.DictionaryID = c.Trade
LEFT JOIN Sys_Dictionary d4
    ON d4.Type = 'Status' AND d4.DictionaryID = c.Status
LEFT JOIN (
    SELECT CustID, STRING_AGG(Name, ', ') AS ContactNames
    FROM Cust_ConnectionPerson
    GROUP BY CustID
) cp ON cp.CustID = c.CustID
OUTER APPLY (
    SELECT STRING_AGG(u.Name, ',') AS Names
    FROM Sys_User u
    WHERE u.UserID IN (SELECT TRY_CAST(s.value AS int) FROM STRING_SPLIT(ISNULL(c.Sales, ''), ',') s)
) sales";

    /// <summary>
    /// 客户表字段别名前缀映射：FROM Cust_Organization c，故客户字段需以 c. 限定，
    /// 避免 JOIN Sys_Dictionary（同样有 Name 列）导致 "列名 'Name' 不明确"。
    /// 键 = CombinationFilter 输出的字段名，值 = SQL 中应替换为的限定名。
    /// </summary>
    private static readonly Dictionary<string, string> FieldQualifiers = new()
    {
        ["Name"] = "c.Name",
        ["Channel"] = "c.Channel",
        ["CustomerType"] = "c.CustomerType",
        ["CustomerCategory"] = "c.CustomerCategory",
        ["OrganizationType"] = "c.OrganizationType",
        ["Trade"] = "c.Trade",
        ["Sales"] = "c.Sales",
        ["CreateTime"] = "c.CreateTime"
    };

    /// <summary>
    /// 拼接基础 SQL + WHERE 片段。where 为空则不加 WHERE。
    /// where 中的字段名按 FieldQualifiers 限定为客户表别名 c.，消除 JOIN Sys_Dictionary
    /// 带来的列名歧义。公开供后端直测与 ExcelExporter 调用。
    /// </summary>
    public static string BuildListSql(string where)
    {
        if (string.IsNullOrEmpty(where))
            return CustomerListSqlBase;

        var qualified = where;
        foreach (var kv in FieldQualifiers)
        {
            // 仅替换作为列名出现的位置（前缀 " AND " 或 "(" 或 "(" 后紧跟字段名），
            // 不替换已是参数值的内部文本。CombinationFilter 生成的片段字段名总在 " AND " / " AND( " / " AND (" 之后。
            qualified = QualifyField(qualified, kv.Key, kv.Value);
        }
        return CustomerListSqlBase + " WHERE 1=1" + qualified;
    }

    /// <summary>
    /// 把 WHERE 片段中作为列名的 field 替换为 qualified。
    /// 仅匹配字段名出现在 charindex(...cast(【field】 as ... 或 " AND 【field】 like 或 isnull(【field】
    /// 这些列名位置，避免误伤值内的同名字符串。
    /// </summary>
    private static string QualifyField(string text, string field, string qualified)
    {
        // cast(<field> as nvarchar)
        text = text.Replace($"cast({field} as nvarchar)", $"cast({qualified} as nvarchar)");
        // AND <field> like
        text = text.Replace($" AND {field} like ", $" AND {qualified} like ");
        // isnull(<field>,
        text = text.Replace($"isnull({field},", $"isnull({qualified},");
        return text;
    }

    public CustomerListPage()
    {
        InitializeComponent();
        Loaded += (s, e) =>
        {
            if (!_initialized)
            {
                _initialized = true;
                BindFilterControls();
                InitializeServerMode();
            }
        };
        Unloaded += (s, e) => DisposeServerMode();
    }

    #region EntityServerModeSource 生命周期

    /// <summary>
    /// 初始化 EntityServerModeSource，通过 FromSqlRaw 执行内联 SQL 查询。
    /// 字典翻译和联系人聚合在 SQL 层完成，所有列为普通绑定列。
    /// 支持服务端排序、筛选（DevExpress 自动将 OrderBy/Where 下推到 SQL）。
    /// 传入 filter 时，按 CustomerFilter + CombinationFilter 生成 WHERE 片段注入 SQL
    /// （对齐老系统 spGetCust_OrganizationByCondition(filterStr) 行为）。
    /// </summary>
    private void InitializeServerMode(CustomerFilter filter = null)
    {
        _serverSource?.Dispose();
        _queryDbContext?.Dispose();

        _queryDbContext = new SageLightDbContext();

        var where = filter == null
            ? string.Empty
            : CombinationFilter.BuildWhere(filter.BuildFilters());
        _currentWhere = where;
        var sql = BuildListSql(where);

        var queryable = _queryDbContext.CustomerListRows
            .FromSqlRaw(sql);

        _serverSource = new EntityServerModeSource
        {
            ElementType = typeof(CustomerListRow),
            KeyExpression = nameof(CustomerListRow.CustId),
            DefaultSorting = nameof(CustomerListRow.Name),
            QueryableSource = queryable
        };

        gridControl.ItemsSource = _serverSource;
        UpdateRecordCount();
    }

    /// <summary>
    /// 应用筛选并重新加载。供搜索按钮与后端直测共用。
    /// </summary>
    public void ApplyFilter(CustomerFilter filter)
    {
        InitializeServerMode(filter);
    }

    /// <summary>
    /// 页面卸载时释放 DbContext 和数据源。
    /// </summary>
    private void DisposeServerMode()
    {
        _serverSource?.Dispose();
        _queryDbContext?.Dispose();
        _serverSource = null;
        _queryDbContext = null;
    }

    /// <summary>
    /// 返回给定 WHERE 条件下的总记录数（对应老 DataPagerBindView 的 GetPagerItemsCountByFilter）。
    /// 静态：不依赖 UI 实例，公开供后端直测调用（无需 STA 线程）。
    /// </summary>
    public static int CountRows(string where)
    {
        using var db = new SageLightDbContext();
        var sql = BuildListSql(where);
        return db.CustomerListRows.FromSqlRaw(sql).Count();
    }

    /// <summary>
    /// 更新记录数显示（对齐老系统 DataAccountText "共 N 条"）。
    /// </summary>
    private void UpdateRecordCount()
    {
        var count = CountRows(_currentWhere ?? string.Empty);
        if (RecordCountText != null)
            RecordCountText.Text = $"共 {count} 条";
    }

    #endregion

    #region 事件处理器

    private void GridView_RowDoubleClick(object sender, RowDoubleClickEventArgs e)
    {
        if (gridControl.GetFocusedRow() is not CustomerListRow row)
            return;

        OpenCustomerEdit(row.CustId);
    }

    private void NameColumn_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (gridControl.GetFocusedRow() is not CustomerListRow row)
            return;

        OpenCustomerEdit(row.CustId);
    }

    /// <summary>
    /// 打开客户编辑窗口（带权限检查）。
    /// 检查当前模块的修改权限，有权限则打开编辑窗口，无权限则提示。
    /// </summary>
    private void OpenCustomerEdit(int custId)
    {
        if (!Session.CanModify(Session.CurrentModuleId))
        {
            MessageBox.Show("您没有修改客户信息的权限", "提示",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        using var db = new SageLightDbContext();
        var entity = db.CustOrganizations.Find(custId);
        if (entity == null)
        {
            MessageBox.Show("未找到该客户记录", "提示",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var window = new CustomerWindow(entity, Session.CurrentModuleId);
        if (window.ShowDialog() == true)
            RefreshData();
    }

    private void BtnAdd_Click(object sender, DevExpress.Xpf.Bars.ItemClickEventArgs e)
    {
        if (!Session.CanCreate(Session.CurrentModuleId))
        {
            MessageBox.Show("您没有新增客户的权限", "提示",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var window = new CustomerWindow(moduleCode: Session.CurrentModuleId);
        if (window.ShowDialog() == true)
            RefreshData();
    }

    private void BtnEdit_Click(object sender, DevExpress.Xpf.Bars.ItemClickEventArgs e)
    {
        if (gridControl.GetFocusedRow() is not CustomerListRow row)
            return;

        OpenCustomerEdit(row.CustId);
    }

    private void BtnDelete_Click(object sender, DevExpress.Xpf.Bars.ItemClickEventArgs e)
    {
        if (gridControl.GetFocusedRow() is not CustomerListRow row)
            return;

        var result = MessageBox.Show(
            $"确定要删除客户「{row.Name}」吗？",
            "确认删除",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (result != MessageBoxResult.Yes)
            return;

        using var db = new SageLightDbContext();
        var entity = db.CustOrganizations.Find(row.CustId);
        if (entity != null)
        {
            db.CustOrganizations.Remove(entity);
            db.SaveChanges();
            RefreshData();
        }
    }

    private void BtnRefresh_Click(object sender, DevExpress.Xpf.Bars.ItemClickEventArgs e)
    {
        RefreshData();
    }

    /// <summary>
    /// 刷新数据：调用 Reload() 重新执行 SQL 查询，保留排序/筛选状态。
    /// </summary>
    private void RefreshData()
    {
        _serverSource?.Reload();
    }

    #endregion

    #region 筛选面板（对齐老系统左侧 310px 查询面板）

    /// <summary>
    /// 绑定销售渠道、服务类型下拉。对齐老系统 SetPageData() 中
    /// ChannelComboBox / ServiceTypeComboBox 的数据填充。
    /// </summary>
    private void BindFilterControls()
    {
        using var db = new SageLightDbContext();
        CmbChannel.ItemsSource = db.CustChannels
            .OrderBy(ch => ch.Name)
            .ToList();
        CmbServiceType.ItemsSource = db.SysDictionaries
            .Where(d => d.Type == "CustomerType")
            .OrderBy(d => d.Name)
            .ToList();
        CmbChannel.EditValue = null;
        CmbServiceType.EditValue = null;
    }

    /// <summary>
    /// 从 UI 控件收集筛选条件为 CustomerFilter。
    /// </summary>
    private CustomerFilter BuildFilterFromUi()
    {
        return new CustomerFilter
        {
            NameSearch = TxtNameSearch.Text?.Trim(),
            ChannelId = CmbChannel.EditValue as int?,
            ServiceTypeId = CmbServiceType.EditValue as short?
        };
    }

    private void BtnSearch_Click(object sender, RoutedEventArgs e)
    {
        ApplyFilter(BuildFilterFromUi());
    }

    private void BtnClear_Click(object sender, RoutedEventArgs e)
    {
        TxtNameSearch.Text = string.Empty;
        CmbChannel.EditValue = null;
        CmbServiceType.EditValue = null;
        ApplyFilter(null);
    }

    private void BtnExport_Click(object sender, DevExpress.Xpf.Bars.ItemClickEventArgs e)
    {
        var filter = BuildFilterFromUi();
        var where = CombinationFilter.BuildWhere(filter.BuildFilters());

        var selectedKeys = ShowExportFieldSelectionDialog();
        if (selectedKeys == null)
            return; // 用户取消字段勾选

        // 与 GridExportHelper 的 M2 语义一致：全不选按取消处理。
        if (selectedKeys.Count == 0)
        {
            MessageBox.Show("至少选择一个字段", "提示",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var path = ExcelExporter.ExportCustomers(where, selectedKeys);
        if (string.IsNullOrEmpty(path))
            return;

        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
        {
            FileName = path,
            UseShellExecute = true
        });
    }

    /// <summary>
    /// 弹通用字段勾选对话框（默认全选 9 项），返回勾选 keys；取消返回 null。
    /// Owner 不能用 Application.MainWindow（可能是已关闭的登录窗），沿用 PickOwnerWindow 惯例。
    /// </summary>
    private static IReadOnlyList<string> ShowExportFieldSelectionDialog()
    {
        var window = new ExportFieldSelectionWindow(
            ExcelExporter.BuildCustomerFieldOptions(), "选择导出字段");
        window.Owner = ProgressDialog.PickOwnerWindow(
            Application.Current?.Windows?.OfType<Window>() ?? Enumerable.Empty<Window>());

        return window.ShowDialog() == true ? window.GetSelectedKeys() : null;
    }

    /// <summary>搜索面板展开宽度：维持老系统 310px 查询面板的量级。</summary>
    private const double SearchPanelDefaultWidth = 310;

    /// <summary>切换搜索面板（面板 + Splitter + 列宽一起切，拖过的宽度记在面板上）。
    /// 直测也走这里（理由同各列表页的 *ForTest 缝：本仓没有 InternalsVisibleTo）。</summary>
    public bool ToggleSearchPanel()
    {
        var visible = SearchPanelToggle.Toggle(SearchPanel, SearchSplitter, SearchColumn, SearchPanelDefaultWidth);
        btnSearchPanel.Content = visible ? "收起面板" : "搜索面板";
        return visible;
    }

    private void BtnSearchPanel_ItemClick(object sender, DevExpress.Xpf.Bars.ItemClickEventArgs e) => ToggleSearchPanel();

    /// <summary>直测用只读视图（必须是 public：本仓没有 InternalsVisibleTo）。</summary>
    public FrameworkElement SearchPanelForTest => SearchPanel;

    /// <summary>直测用只读视图（同上）：钉搜索面板列的宽度随显隐切换。</summary>
    public System.Windows.Controls.ColumnDefinition SearchColumnForTest => SearchColumn;

    /// <summary>直测用只读视图（同上）：钉 BarButtonItem 的 Content 确实随显隐切换。</summary>
    public DevExpress.Xpf.Bars.BarButtonItem SearchToggleButtonForTest => btnSearchPanel;

    #endregion
}
