using DevExpress.Data.Linq;
using DevExpress.Xpf.Bars;
using DevExpress.Xpf.Grid;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Services;
using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace QQCPA.Views.FinanceManagement;

/// <summary>
/// 发票冲销列表页：项目→发票联动创建的冲销台账，行点开 <see cref="InvoiceReversalWindow"/>
/// 看详情与流程。列表形态照抄 <see cref="InvoiceListPage"/>（EntityServerModeSource 分页）。
///
/// 权限节点是菜单模块 004005（Sys_RoleModule 种在 004005，而非表单类型 004005001），
/// 因此工具栏闸门读 Session.CurrentModuleId、打开窗口固定传 "004005"。
/// </summary>
public partial class InvoiceReversalListPage : UserControl
{
    private const string ReversalModuleCode = "004005";

    private EntityServerModeSource _serverSource;
    private SageLightDbContext _queryDbContext;
    private bool _initialized;

    public InvoiceReversalListPage()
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

        _serverSource = new EntityServerModeSource
        {
            ElementType = typeof(InvoiceReversalListRow),
            KeyExpression = nameof(InvoiceReversalListRow.ReversalId),
            DefaultSorting = nameof(InvoiceReversalListRow.ReversalId) + " DESC",
            QueryableSource = BuildCurrentQuery(_queryDbContext)
        };

        gridControl.ItemsSource = _serverSource;
    }

    /// <summary>按搜索面板当前值构造查询（页面初始化与直测共用）。</summary>
    private IQueryable<InvoiceReversalListRow> BuildCurrentQuery(SageLightDbContext db)
    {
        var project = CmbProject.SelectedItem as RealCollectionSplitService.ProjectOption;
        var status = CmbStatus.SelectedItem as SysDictionary;
        var user = CmbCreateUser.SelectedItem as SysUser;

        return InvoiceReversalListQueryService.Query(
            db,
            keyword: TxtKeyword.Text,
            contractId: project is { ProjectId: > 0 } ? project.ContractId : null,
            status: status is { DictionaryId: > 0 } ? status.DictionaryId : null,
            createUserId: user is { UserId: > 0 } ? user.UserId : null,
            // DateEdit.DateTime 默认返回当天；只有 EditValue 被用户实际设置时才启用日期筛选。
            dateFrom: DatDateFrom.EditValue is DateTime ? DatDateFrom.DateTime : null,
            dateTo: DatDateTo.EditValue is DateTime ? DatDateTo.DateTime : null);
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

        // 项目（项目↔合同一一对应，选中项目即按合同过滤冲销记录）
        var projects = RealCollectionSplitService.GetProjectOptions(db);
        projects.Insert(0, new RealCollectionSplitService.ProjectOption { ProjectId = 0, Name = "全部" });
        CmbProject.ItemsSource = projects;
        CmbProject.DisplayMember = "Name";
        CmbProject.SelectedIndex = 0;

        // 状态（复用发票状态字典 Fina_InvoiceState）
        var statuses = InvoiceStatusService.Load(db);
        statuses.Insert(0, new SysDictionary { DictionaryId = -1, Name = "全部" });
        CmbStatus.ItemsSource = statuses;
        CmbStatus.DisplayMember = "Name";
        CmbStatus.SelectedIndex = 0;

        // 申请人员
        var users = db.SysUsers.AsNoTracking().OrderBy(u => u.Name).ToList();
        users.Insert(0, new SysUser { UserId = 0, Name = "全部" });
        CmbCreateUser.ItemsSource = users;
        CmbCreateUser.DisplayMember = "Name";
        CmbCreateUser.SelectedIndex = 0;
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
            MessageBox.Show("您没有新增发票冲销的权限", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        // 权限种在 004005（不是流程表单类型 004005001），窗口闸门必须拿到 004005。
        var window = new InvoiceReversalWindow(moduleCode: ReversalModuleCode);
        window.ShowDialog();
        ReloadData();
    }

    private void BtnEdit_Click(object sender, ItemClickEventArgs e)
    {
        if (!Session.CanModify(Session.CurrentModuleId))
        {
            MessageBox.Show("您没有修改发票冲销的权限", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (gridControl.GetFocusedRow() is not InvoiceReversalListRow row)
            return;

        using var db = new SageLightDbContext();
        var entity = db.FinaInvoiceReversals.Find(row.ReversalId);
        if (entity == null) return;

        var window = new InvoiceReversalWindow(entity, ReversalModuleCode);
        window.ShowDialog();
        ReloadData();
    }

    private void BtnDelete_Click(object sender, ItemClickEventArgs e)
    {
        if (!Session.CanDelete(Session.CurrentModuleId))
        {
            MessageBox.Show("您没有删除发票冲销的权限", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (gridControl.GetFocusedRow() is not InvoiceReversalListRow row)
            return;

        var result = MessageBox.Show($"确定要删除冲销单「{row.Title}」吗？",
            "确认删除", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (result != MessageBoxResult.Yes) return;

        using var db = new SageLightDbContext();
        var entity = db.FinaInvoiceReversals.Find(row.ReversalId);
        if (entity != null)
        {
            db.FinaInvoiceReversals.Remove(entity);
            db.SaveChanges();
            ReloadData();
        }
    }

    private void BtnRefresh_Click(object sender, ItemClickEventArgs e) => ReloadData();

    private void BtnExport_Click(object sender, ItemClickEventArgs e)
    {
        string? path = null;
        var exported = GridExportHelper.ExportWithFieldSelection(gridView, "选择导出字段", () =>
        {
            var dialog = new System.Windows.Forms.SaveFileDialog
            {
                Filter = "Excel Files (*.xlsx)|*.xlsx",
                FileName = $"发票冲销列表_{DateTime.Now:yyyyMMdd}.xlsx"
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

    private void Title_Click(object sender, MouseButtonEventArgs e)
    {
        if (gridControl.GetFocusedRow() is not InvoiceReversalListRow row)
            return;

        using var db = new SageLightDbContext();
        var entity = db.FinaInvoiceReversals.Find(row.ReversalId);
        if (entity == null) return;

        var window = new InvoiceReversalWindow(entity, ReversalModuleCode);
        window.ShowDialog();
        ReloadData();
    }

    private void GridView_FocusedRowChanged(object sender, FocusedRowChangedEventArgs e)
    {
        var count = gridControl.VisibleRowCount;
        TxtRecordCount.Text = $"共 {count} 条记录";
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
