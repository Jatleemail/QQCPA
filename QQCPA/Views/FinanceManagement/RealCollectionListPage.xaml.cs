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

public partial class RealCollectionListPage : UserControl
{
    private EntityServerModeSource _serverSource;
    private EntityServerModeSource _detailMasterSource;
    private SageLightDbContext _queryDbContext;
    private SageLightDbContext _detailQueryDbContext;
    private bool _initialized;

    private const string BaseSql = @"
SELECT
    rc.RealCollectionID,
    ISNULL(rc.Title, '') AS Title,
    rc.Amount,
    rc.RealCollectionTime,
    ISNULL(si.Name, '') AS InstitutionName,
    ISNULL(ba.AccountName + ' (' + ba.AccountNumber + ')', '') AS AccountInfo,
    ISNULL(rc.SerialNumber, '') AS SerialNumber,
    ISNULL(rc.Description, '') AS Description,
    rc.CreateTime,
    rc.CreateUserID,
    ISNULL(rc.EditorID, '') AS EditorId,
    ISNULL(rc.ReaderID, '') AS ReaderId,
    CAST(CASE WHEN rc.CreateUserID = {0} OR rc.EditorID LIKE '%' + {1} + '%' THEN 1 ELSE 0 END AS int) AS IsEditor
FROM Fina_RealCollection rc
LEFT JOIN Sys_Institution si ON si.InstitutionID = rc.InstitutionID
LEFT JOIN BankAccount ba ON ba.AccountID = rc.AccountID";

    public RealCollectionListPage()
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

    /// <summary>
    /// 列表查询（搜索条件真正作用到 SQL；供页面与直测共用）。
    /// 关键字/流水号用 CHARINDEX 做包含匹配，避免用户输入的 % _ 被当通配符。
    /// </summary>
    public static IQueryable<RealCollectionListRow> QueryRows(
        SageLightDbContext db,
        int currentUserId,
        string? keyword = null,
        string? serialNumber = null,
        byte? institutionId = null,
        int? accountId = null,
        DateTime? dateFrom = null,
        DateTime? dateTo = null)
    {
        var args = new List<object> { currentUserId, currentUserId.ToString() };
        var conditions = new List<string>();

        void AddCondition(string condition, object value)
        {
            // 把条件里的 {0} 换成当前参数序号的字面量（如 {2}），供 FromSqlRaw 占位符替换。
            conditions.Add(condition.Replace("{0}", "{" + args.Count + "}"));
            args.Add(value);
        }

        if (!string.IsNullOrWhiteSpace(keyword))
            AddCondition("CHARINDEX({0}, ISNULL(rc.Title, '')) > 0", keyword.Trim());
        if (!string.IsNullOrWhiteSpace(serialNumber))
            AddCondition("CHARINDEX({0}, ISNULL(rc.SerialNumber, '')) > 0", serialNumber.Trim());
        if (institutionId is > 0)
            AddCondition("rc.InstitutionID = {0}", institutionId.Value);
        if (accountId is > 0)
            AddCondition("rc.AccountID = {0}", accountId.Value);
        if (dateFrom != null)
            AddCondition("rc.RealCollectionTime >= {0}", dateFrom.Value.Date);
        if (dateTo != null)
            AddCondition("rc.RealCollectionTime < {0}", dateTo.Value.Date.AddDays(1));

        var sql = conditions.Count == 0
            ? BaseSql
            : BaseSql + Environment.NewLine + "WHERE " + string.Join(" AND ", conditions);

        return db.RealCollectionListRows.FromSqlRaw(sql, args.ToArray());
    }

    /// <summary>「已收信息」tab 主从表的明细行（只读展示）。</summary>
    public sealed class HasReceivedDetailRow
    {
        public int HasReceivedId { get; init; }
        public int RealCollectionId { get; init; }
        public string HasReceivedNumber { get; init; } = "";
        public string Title { get; init; } = "";
        public decimal? Amount { get; init; }
        public string ContractName { get; init; } = "";
        public string ProjectName { get; init; } = "";
        public DateTime? BeginTime { get; init; }
        public DateTime? EndTime { get; init; }
        public string Description { get; init; } = "";
    }

    /// <summary>
    /// 查询某条实收下的全部已收明细（一对多的「多」方），带出合同名/项目名。
    /// 只查当前实收涉及的合同与项目，避免整表加载。供页面与直测共用。
    /// </summary>
    public static List<HasReceivedDetailRow> QueryDetails(SageLightDbContext db, int realCollectionId)
    {
        if (realCollectionId <= 0) return new List<HasReceivedDetailRow>();

        var details = db.FinaHasReceiveds.AsNoTracking()
            .Where(h => h.RealCollectionId == realCollectionId)
            .OrderBy(h => h.CreateTime)
            .ThenBy(h => h.HasReceivedId)
            .ToList();
        if (details.Count == 0) return new List<HasReceivedDetailRow>();

        var contractIds = details.Where(h => h.ContractId.HasValue)
            .Select(h => h.ContractId!.Value).Distinct().ToList();
        var projectIds = details.Where(h => h.ProjectId.HasValue)
            .Select(h => h.ProjectId!.Value).Distinct().ToList();

        var contracts = contractIds.Count == 0
            ? new Dictionary<int, string>()
            : db.ContractBaseInfos.AsNoTracking()
                .Where(c => contractIds.Contains(c.ContractId))
                .Select(c => new { c.ContractId, c.Name })
                .ToDictionary(c => c.ContractId, c => c.Name ?? "");
        var projects = projectIds.Count == 0
            ? new Dictionary<int, string>()
            : db.ProjBaseInfos.AsNoTracking()
                .Where(p => projectIds.Contains(p.ProjectId))
                .Select(p => new { p.ProjectId, p.Name })
                .ToDictionary(p => p.ProjectId, p => p.Name ?? "");

        return details.Select(h => new HasReceivedDetailRow
        {
            HasReceivedId = h.HasReceivedId,
            RealCollectionId = h.RealCollectionId ?? 0,
            HasReceivedNumber = h.HasReceivedNumber ?? "",
            Title = h.Title ?? "",
            Amount = h.Amount,
            ContractName = h.ContractId is int cid ? contracts.GetValueOrDefault(cid, "") : "",
            ProjectName = h.ProjectId is int pid ? projects.GetValueOrDefault(pid, "") : "",
            BeginTime = h.BeginTime,
            EndTime = h.EndTime,
            Description = h.Description ?? ""
        }).ToList();
    }

    /// <summary>按搜索面板当前值构造查询（页面初始化与直测共用）。</summary>
    private IQueryable<RealCollectionListRow> BuildCurrentQuery(SageLightDbContext db)
        => QueryRows(
            db,
            Session.CurrentUser?.UserId ?? 0,
            keyword: TxtKeyword.Text,
            serialNumber: TxtSerial.Text,
            institutionId: (CmbInstitution.SelectedItem as InstitutionFilterOption)?.InstitutionId,
            accountId: (CmbAccount.SelectedItem as AccountFilterOption)?.AccountId,
            // DateEdit.DateTime 是非空类型且默认返回当天；只有 EditValue 被用户实际设置时才启用日期筛选。
            dateFrom: DatDateFrom.EditValue is DateTime ? DatDateFrom.DateTime : null,
            dateTo: DatDateTo.EditValue is DateTime ? DatDateTo.DateTime : null);

    /// <summary>直测缝：按页面当前筛选条件取行（本仓没有 InternalsVisibleTo）。</summary>
    public List<RealCollectionListRow> QueryCurrentRowsForTest(int take = 50)
    {
        using var db = new SageLightDbContext();
        return BuildCurrentQuery(db).Take(take).ToList();
    }

    private void InitializeServerMode()
    {
        DisposeServerMode();

        _queryDbContext = new SageLightDbContext();
        _serverSource = new EntityServerModeSource
        {
            ElementType = typeof(RealCollectionListRow),
            KeyExpression = nameof(RealCollectionListRow.RealCollectionId),
            DefaultSorting = nameof(RealCollectionListRow.RealCollectionTime) + " DESC",
            QueryableSource = BuildCurrentQuery(_queryDbContext)
        };
        gridControl.ItemsSource = _serverSource;

        // 「已收信息」tab 的主表与 Tab1 共用同一套筛选条件，但各自持有独立上下文/数据源。
        _detailQueryDbContext = new SageLightDbContext();
        _detailMasterSource = new EntityServerModeSource
        {
            ElementType = typeof(RealCollectionListRow),
            KeyExpression = nameof(RealCollectionListRow.RealCollectionId),
            DefaultSorting = nameof(RealCollectionListRow.RealCollectionTime) + " DESC",
            QueryableSource = BuildCurrentQuery(_detailQueryDbContext)
        };
        detailMasterGrid.ItemsSource = _detailMasterSource;
        hasReceivedDetailGrid.ItemsSource = Array.Empty<HasReceivedDetailRow>();
    }

    private void ReloadData() => InitializeServerMode();

    private void DisposeServerMode()
    {
        _serverSource?.Dispose();
        _detailMasterSource?.Dispose();
        _queryDbContext?.Dispose();
        _detailQueryDbContext?.Dispose();
        _serverSource = null;
        _detailMasterSource = null;
        _queryDbContext = null;
        _detailQueryDbContext = null;
    }

    #endregion

    #region 筛选面板

    private sealed class InstitutionFilterOption
    {
        public byte InstitutionId { get; init; }
        public string Name { get; init; } = "";
    }

    private sealed class AccountFilterOption
    {
        public int AccountId { get; init; }
        public string DisplayName { get; init; } = "";
    }

    private void InitializeFilters()
    {
        using var db = new SageLightDbContext();

        var institutions = db.SysInstitutions.OrderBy(i => i.Name)
            .Select(i => new InstitutionFilterOption { InstitutionId = i.InstitutionId, Name = i.Name })
            .ToList();
        institutions.Insert(0, new InstitutionFilterOption { InstitutionId = 0, Name = "全部" });
        CmbInstitution.ItemsSource = institutions;
        CmbInstitution.DisplayMember = "Name";
        CmbInstitution.SelectedIndex = 0;

        var accounts = db.BankAccounts.OrderBy(a => a.AccountName)
            .Select(a => new AccountFilterOption
            {
                AccountId = a.AccountId,
                DisplayName = a.AccountName + " (" + a.AccountNumber + ")"
            })
            .ToList();
        accounts.Insert(0, new AccountFilterOption { AccountId = 0, DisplayName = "全部" });
        CmbAccount.ItemsSource = accounts;
        CmbAccount.DisplayMember = "DisplayName";
        CmbAccount.SelectedIndex = 0;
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
            MessageBox.Show("您没有新增实收的权限", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var window = new RealCollectionInfoWindow(moduleCode: Session.CurrentModuleId);
        if (window.ShowDialog() == true) ReloadData();
    }

    private void BtnEdit_Click(object sender, ItemClickEventArgs e)
    {
        if (!Session.CanModify(Session.CurrentModuleId))
        {
            MessageBox.Show("您没有修改实收的权限", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (GetActiveRow() is not RealCollectionListRow row) return;

        using var db = new SageLightDbContext();
        var entity = db.FinaRealCollections.Find(row.RealCollectionId);
        if (entity == null) return;

        var window = new RealCollectionInfoWindow(entity, Session.CurrentModuleId);
        if (window.ShowDialog() == true) ReloadData();
    }

    private void BtnDelete_Click(object sender, ItemClickEventArgs e)
    {
        if (!Session.CanDelete(Session.CurrentModuleId))
        {
            MessageBox.Show("您没有删除实收的权限", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (GetActiveRow() is not RealCollectionListRow row) return;

        var result = MessageBox.Show($"确定要删除实收「{row.Title}」吗？",
            "确认删除", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (result != MessageBoxResult.Yes) return;

        using var db = new SageLightDbContext();
        var entity = db.FinaRealCollections.Find(row.RealCollectionId);
        if (entity != null)
        {
            db.FinaRealCollections.Remove(entity);
            db.SaveChanges();
            ReloadData();
        }
    }

    /// <summary>工具栏操作对象：当前选中的 tab 的主表行。</summary>
    private RealCollectionListRow? GetActiveRow()
        => tabMain.SelectedIndex == 1
            ? detailMasterGrid.GetFocusedRow() as RealCollectionListRow
            : gridControl.GetFocusedRow() as RealCollectionListRow;

    private void BtnRefresh_Click(object sender, ItemClickEventArgs e) => ReloadData();

    private void BtnExport_Click(object sender, ItemClickEventArgs e)
    {
        var dialog = new System.Windows.Forms.SaveFileDialog
        {
            Filter = "Excel Files (*.xlsx)|*.xlsx",
            FileName = $"实收列表_{DateTime.Now:yyyyMMdd}.xlsx"
        };

        if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
        {
            gridView.ExportToXlsx(dialog.FileName);
            MessageBox.Show("导出成功", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    #endregion

    #region Grid 事件

    private void Title_Click(object sender, MouseButtonEventArgs e)
    {
        if (!Session.CanModify(Session.CurrentModuleId))
        {
            MessageBox.Show("您没有修改实收的权限", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (gridControl.GetFocusedRow() is not RealCollectionListRow row) return;

        using var db = new SageLightDbContext();
        var entity = db.FinaRealCollections.Find(row.RealCollectionId);
        if (entity == null) return;

        var window = new RealCollectionInfoWindow(entity, Session.CurrentModuleId);
        if (window.ShowDialog() == true) ReloadData();
    }

    private void GridView_FocusedRowChanged(object sender, FocusedRowChangedEventArgs e)
    {
        var count = gridControl.VisibleRowCount;
        TxtRecordCount.Text = $"共 {count} 条记录";
        UpdateSum();
    }

    private void UpdateSum()
    {
        var rows = gridControl.VisibleRowCount;
        // 汇总通过遍历可见行计算
    }

    private void MenuIcon_Click(object sender, MouseButtonEventArgs e)
    {
        if (gridControl.GetFocusedRow() is not RealCollectionListRow row) return;

        var menu = new ContextMenu();
        bool isAdmin = Session.CurrentUser?.LoginName == "admin";

        if (isAdmin || row.IsEditor == 1)
        {
            var shareItem = new MenuItem { Header = "共享设置" };
            shareItem.Click += (s, args) =>
                MessageBox.Show($"共享设置：实收「{row.Title}」", "共享设置",
                    MessageBoxButton.OK, MessageBoxImage.Information);
            menu.Items.Add(shareItem);
        }

        if (isAdmin || row.IsEditor == 1)
        {
            var modifyItem = new MenuItem { Header = "修改" };
            modifyItem.Click += (s, args) =>
            {
                using var db = new SageLightDbContext();
                var entity = db.FinaRealCollections.Find(row.RealCollectionId);
                if (entity != null)
                {
                    var window = new RealCollectionInfoWindow(entity, Session.CurrentModuleId);
                    if (window.ShowDialog() == true) ReloadData();
                }
            };
            menu.Items.Add(modifyItem);
        }

        if (menu.Items.Count > 0) menu.IsOpen = true;
    }

    #endregion

    #region 已收信息 tab（主从表）

    /// <summary>主表选中实收变化时，刷新其已收明细。</summary>
    private void DetailMasterGrid_FocusedRowChanged(object sender, FocusedRowChangedEventArgs e)
        => LoadSelectedDetails();

    private void LoadSelectedDetails()
    {
        if (detailMasterGrid.GetFocusedRow() is not RealCollectionListRow row)
        {
            hasReceivedDetailGrid.ItemsSource = Array.Empty<HasReceivedDetailRow>();
            return;
        }

        using var db = new SageLightDbContext();
        hasReceivedDetailGrid.ItemsSource = QueryDetails(db, row.RealCollectionId);
    }

    /// <summary>切到「已收信息」tab 时若尚未选行，自动选中主表第一行。</summary>
    private void TabMain_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (e.Source != tabMain || tabMain.SelectedIndex != 1) return;
        if (detailMasterGrid.GetFocusedRow() != null) return;
        if (detailMasterGrid.VisibleRowCount > 0)
            detailMasterGridView.FocusedRowHandle = 0;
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
