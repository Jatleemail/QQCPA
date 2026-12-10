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
    private bool _initializingFilters;
    /// <summary>年度下拉的全部可选项（用于判断「全选＝不筛选」）。</summary>
    private List<string> _annualOptions = new();

    /// <summary>
    /// 基础 SQL（含 IsEditor 列，@p0/@p1 为当前用户 ID/字符串参数）：LEFT JOIN 翻译字典和关联表，
    /// 匹配老系统 spGetContract_BaseInfoByCondition 的结果。字段以 c. 限定，避免 JOIN 列名歧义。
    /// WHERE 由 BuildListSql(where, keywordWhere) 拼接。
    ///
    /// 老系统原版 SELECT 里每行调 6 次标量函数(F_GetContracttNumber ×2 +
    /// F_SplitValueToName ×4)，19827 行合同数据库端实测 48.4 秒；多语句标量函数
    /// SQL Server 2022 也不内联，且本页挂在 EntityServerModeSource 上——网格每次
    /// 取数/计数都会重跑这条 SQL。这里名字列全部集合化(OUTER APPLY + STRING_AGG)，
    /// 实测同数据 2.0 秒(24 倍)，各名字列 19827 行零差异。
    /// 合同编号直接读 Contract_BaseInfo.ContractNumber(入库时由编号规则生成并回填)，
    /// 不再在查询时实时计算。
    ///
    /// IsEditor 列原先靠 BuildListSql 运行时 Replace(\"AS IsReturn\\nFROM\", ...) 插入——
    /// 锚点按 \n 写死，本文件是 CRLF 行尾，锚点从未匹配过(IsEditor 从未真正插入，
    /// TC-CONFLT-01/02 因 EF 报「缺 IsEditor 列」长期红)。现直接并入 BaseSql，
    /// 删掉那次 Replace，不再依赖行尾。
    ///
    /// 关键字搜索引用 c.ContractNumber(ContractFilter.BuildKeywordWhere)。
    /// </summary>
    private const string BaseSql = @"
SELECT
    c.ContractID,
    ISNULL(c.Name, '') AS Name,
    ISNULL(c.ContractNumber, '') AS ContractNumber,
    /* 编号未分配（NULL/空白）时按「客户[年度][未分配]」显示；年度用 c.Annual。 */
    CASE WHEN LTRIM(RTRIM(ISNULL(c.ContractNumber, ''))) = ''
         THEN ISNULL(cust.Names, '')
              + CASE WHEN ISNULL(c.Annual, '') = '' THEN '' ELSE '[' + c.Annual + ']' END
              + '[未分配]'
         ELSE c.ContractNumber
    END AS DisplayNumber,
    ISNULL(c.Name, '') + ' (' + ISNULL(c.ContractNumber, '') + ')' AS NameWithNumber,
    ISNULL(inst.Names, '') AS InstitutionName,
    ISNULL(cust.Names, '') AS CustName,
    ISNULL(svc.Names, '') AS ServiceName,
    ISNULL(ch.Name, '') AS ChannelName,
    ISNULL(sales.Names, '') AS SalesName,
    ISNULL(d.Name, '') AS StatusName,
    c.Status,
    c.BeginDate,
    c.EndDate,
    c.CreateUserID,
    ISNULL(c.EditorID, '') AS EditorId,
    ISNULL(c.ReaderID, '') AS ReaderId,
    ISNULL(c.IsReturn, 0) AS IsReturn,
    CAST(CASE WHEN c.CreateUserID = @p0 OR c.EditorID LIKE '%' + @p1 + '%' THEN 1 ELSE 0 END AS int) AS IsEditor
FROM Contract_BaseInfo c
LEFT JOIN Sys_Dictionary d ON d.TableName = 'Contract_BaseInfo' AND d.Type = 'Status' AND d.DictionaryID = c.Status
LEFT JOIN Cust_Channel ch ON ch.ChannelID = c.ChannelID
OUTER APPLY (
    SELECT STRING_AGG(si.Name, ',') AS Names
    FROM Sys_Institution si
    WHERE si.InstitutionID IN (SELECT TRY_CAST(s.value AS int) FROM STRING_SPLIT(ISNULL(c.InstitutionID, ''), ',') s)
) inst
OUTER APPLY (
    SELECT STRING_AGG(co.Name, ',') AS Names
    FROM Cust_Organization co
    WHERE co.CustID IN (SELECT TRY_CAST(s.value AS int) FROM STRING_SPLIT(ISNULL(c.Customers, ''), ',') s)
) cust
OUTER APPLY (
    SELECT STRING_AGG(co.Name, ',') AS Names
    FROM Cust_Organization co
    WHERE co.CustID IN (SELECT TRY_CAST(s.value AS int) FROM STRING_SPLIT(ISNULL(c.ServiceOrganization, ''), ',') s)
) svc
OUTER APPLY (
    SELECT STRING_AGG(u.Name, ',') AS Names
    FROM Sys_User u
    WHERE u.UserID IN (SELECT TRY_CAST(s.value AS int) FROM STRING_SPLIT(ISNULL(c.SalesUserID, ''), ',') s)
) sales";

    /// <summary>
    /// 合同表字段别名前缀映射（FROM Contract_BaseInfo c），消除 JOIN Sys_Dictionary 列名歧义。
    /// </summary>
    private static readonly Dictionary<string, string> FieldQualifiers = new()
    {
        ["ChannelID"] = "c.ChannelID",
        ["Customers"] = "c.Customers",
        ["InstitutionID"] = "c.InstitutionID",
        ["Annual"] = "c.Annual",
        ["BeginDate"] = "c.BeginDate",
        ["EndDate"] = "c.EndDate"
    };

    /// <summary>
    /// 拼接基础 SQL + WHERE。where 来自 CombinationFilter（已转义），
    /// keywordWhere 来自 ContractFilter.BuildKeywordWhere（已转义）。两者均可空。
    /// SQL 含 @p0/@p1 参数占位，调用方需传入 currentUserId / currentUserIdStr。
    /// 公开供测试。IsEditor 列已在 BaseSql 里（原先靠行尾敏感的 Replace 插入，CRLF 下锚点
    /// 从未匹配过，详见 BaseSql 注释）。
    /// </summary>
    public static string BuildListSql(string where, string keywordWhere)
    {
        var hasWhere = !string.IsNullOrEmpty(where) || !string.IsNullOrEmpty(keywordWhere);
        var qualified = where ?? string.Empty;
        foreach (var kv in FieldQualifiers)
            qualified = QualifyField(qualified, kv.Key, kv.Value);
        var combined = qualified + (keywordWhere ?? string.Empty);
        return hasWhere ? BaseSql + " WHERE 1=1" + combined : BaseSql;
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
            // 默认按主键倒序：SQL Server 可用聚集索引直接取当前页，只对页内行计算
            // ContractNumber（实测 3009ms → 23ms）。按编号排序仍可点击列头触发。
            DefaultSorting = nameof(ContractListRow.ContractId) + " DESC",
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
            InstitutionId = CmbInstitutionFilter?.EditValue as string,
            Annuals = GetSelectedAnnuals()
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

    /// <summary>
    /// 年度多选下拉的已勾选年份。勾选「全部」（即与选项总数相同）等价于不筛选：
    /// 返回空列表，避免把 20 多个 charindex OR 拼进 SQL。
    /// </summary>
    private List<string> GetSelectedAnnuals()
    {
        var selected = CmbAnnualFilter?.SelectedItems?.OfType<string>().ToList()
                       ?? new List<string>();
        if (selected.Count == 0 || selected.Count >= _annualOptions.Count)
            return new List<string>();
        return selected;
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
        // 四个下拉初始化时会各设置一次 SelectedIndex=0。若不屏蔽，
        // 每次都会触发 SelectedIndexChanged → ReloadData()，把整条合同查询重复执行 4 次。
        _initializingFilters = true;
        try
        {
            using var db = new SageLightDbContext();

            // 销售渠道
            var channels = db.CustChannels.OrderBy(c => c.Name).ToList();
            channels.Insert(0, new CustChannel { ChannelId = 0, Name = "全部" });
            CmbChannelFilter.ItemsSource = channels;
            CmbChannelFilter.DisplayMember = "Name";
            CmbChannelFilter.SelectedItem = channels[0];

            // 客户
            var customers = db.CustOrganizations.OrderBy(c => c.Name)
                .Select(c => new { c.CustId, c.Name }).ToList();
            customers.Insert(0, new { CustId = 0, Name = "全部" });
            CmbCustomerFilter.ItemsSource = customers;
            CmbCustomerFilter.DisplayMember = "Name";
            CmbCustomerFilter.SelectedItem = customers[0];

            // 机构 (InstitutionId 是 byte 类型)
            var institutions = db.SysInstitutions.OrderBy(i => i.Name)
                .Select(i => new { Id = i.InstitutionId.ToString(), i.Name }).ToList();
            institutions.Insert(0, new { Id = "-1", Name = "全部" });
            CmbInstitutionFilter.ItemsSource = institutions;
            CmbInstitutionFilter.DisplayMember = "Name";
            // ValueMember 必须设：否则 EditValue 是整个匿名对象，BuildFilterFromUi 里
            // `EditValue as string` 恒为 null，「搜索」按钮永远不带机构条件。
            CmbInstitutionFilter.ValueMember = "Id";
            CmbInstitutionFilter.SelectedIndex = 0;

            // 年度：与老系统 spGetTable_Annuals 一致，取合同数据中实际出现的年度，倒序。
            // 多选下拉：未勾选＝全部；「全部」项由 CheckedComboBoxStyleSettings 提供。
            _annualOptions = db.ContractBaseInfos
                .Where(c => c.Annual != null && c.Annual != "")
                .Select(c => c.Annual)
                .Distinct()
                .OrderByDescending(a => a)
                .ToList();
            CmbAnnualFilter.ItemsSource = _annualOptions;
            CmbAnnualFilter.UnselectAllItems();
        }
        finally
        {
            _initializingFilters = false;
        }
    }

    #endregion

    #region 筛选事件

    private void TxtKeyword_EditValueChanged(object sender, DevExpress.Xpf.Editors.EditValueChangedEventArgs e)
    {
        ReloadData();
    }

    /// <summary>可搜索下拉（销售渠道/客户）选中后触发；输入过滤阶段不改 EditValue，不会误触发。</summary>
    private void LookupFilter_EditValueChanged(object sender, DevExpress.Xpf.Editors.EditValueChangedEventArgs e)
    {
        if (_initializingFilters) return;
        ReloadData();
    }

    private void CmbInstitutionFilter_Changed(object sender, RoutedEventArgs e)
    {
        if (_initializingFilters) return;
        ReloadData();
    }

    private void CmbAnnualFilter_EditValueChanged(object sender, DevExpress.Xpf.Editors.EditValueChangedEventArgs e)
    {
        if (_initializingFilters) return;
        ReloadData();
    }

    private void BtnSearch_Click(object sender, RoutedEventArgs e)
    {
        ReloadData();
    }

    #endregion

    #region 工具栏事件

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
        window.ShowDialog();
        if (window.HasSavedChanges)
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
        string? path = null;
        var exported = GridExportHelper.ExportWithFieldSelection(gridView, "选择导出字段", () =>
        {
            var dialog = new System.Windows.Forms.SaveFileDialog
            {
                Filter = "Excel Files (*.xlsx)|*.xlsx",
                FileName = $"合同列表_{DateTime.Now:yyyyMMdd}.xlsx"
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
        window.ShowDialog();
        if (window.HasSavedChanges)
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
                    window.ShowDialog();
                    if (window.HasSavedChanges) ReloadData();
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
