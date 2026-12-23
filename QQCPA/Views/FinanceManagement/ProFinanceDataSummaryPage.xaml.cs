using DevExpress.Xpf.Editors;
using DevExpress.Xpf.Grid;
using Microsoft.EntityFrameworkCore;
using QQCPA.Controls;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace QQCPA.Views.FinanceManagement;

public partial class ProFinanceDataSummaryPage : UserControl
{
    private SageLightDbContext _queryDbContext;
    private bool _initialized;
    private List<ProFinanceSummaryDisplayRow> _allRows = new();
    private string _keyword = string.Empty;
    private List<string> _annualOptions = new();

    /// <summary>表头全选框的三态显示（false=空 / true=全勾 / null=部分勾）。
    /// 表头 CheckBox 在 HeaderTemplate 里，拿不到控件字段，三态经此 DP 单向推送。</summary>
    public static readonly DependencyProperty SelectAllStateProperty = DependencyProperty.Register(
        "SelectAllState", typeof(bool?), typeof(ProFinanceDataSummaryPage),
        new PropertyMetadata(false));

    public bool? SelectAllState
    {
        get => (bool?)GetValue(SelectAllStateProperty);
        private set => SetValue(SelectAllStateProperty, value);
    }

    /// <summary>批量写库缝（本仓没有 InternalsVisibleTo，直测可替换为采集器）。</summary>
    public static Action<IReadOnlyList<int>, bool> SavePerformanceBatch = SavePerformanceBatchToDb;

    /// <summary>批量写 IsPerformance。按 1000 个 ID 分块：SQL Server 单条语句参数上限 2100，
    /// 全选 2 万行时必须分块；整体放在一个事务里，失败整批回滚。</summary>
    private static void SavePerformanceBatchToDb(IReadOnlyList<int> projectIds, bool value)
    {
        const int chunkSize = 1000;
        using var db = new SageLightDbContext();
        using var transaction = db.Database.BeginTransaction();
        foreach (var chunk in projectIds.Chunk(chunkSize))
        {
            var ids = chunk.ToList();
            db.ProjBaseInfos
                .Where(p => ids.Contains(p.ProjectId))
                .ExecuteUpdate(s => s.SetProperty(p => p.IsPerformance, value));
        }
        transaction.Commit();

        UserAuditLogService.WriteExplicit("财务总表", "修改", "项目绩效",
            $"{projectIds.Count} 个项目，绩效={(value ? "是" : "否")}");
    }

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
    ISNULL(p.Annual, '') AS Annual,
    p.InstitutionID AS InstitutionId,
    p.ServiceTypeID AS ServiceTypeId,
    p.Status AS Status,
    p.SalesUserID AS SalesUserId,
    p.PMUserID AS PmuserId,
    p.ChannelID AS ChannelId,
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

        _allRows = summary.Select(s => new ProFinanceSummaryDisplayRow
        {
            ProjectId = s.ProjectId,
            Name = s.Name,
            ProjectNumber = s.ProjectNumber,
            Annual = s.Annual,
            InstitutionId = s.InstitutionId,
            ServiceTypeId = s.ServiceTypeId,
            Status = s.Status,
            SalesUserId = s.SalesUserId,
            PmuserId = s.PmuserId,
            ChannelId = s.ChannelId,
            AccountReceiveable = s.AccountReceiveable,
            HasAmount = s.HasAmount,
            Payable = s.Payable,
            HasPayable = s.HasPayable,
            IsPerformance = s.IsPerformance
        }).ToList();

        ApplyKeywordFilter(_keyword);
        UpdateSelectAllState();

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

        // 服务类型：服务体系字典的二级节点（与老系统 DictionaryModel.ServiceSystemLevel2、
        // 本仓 ProjectWindow/ProjectListPage 同口径）。此前误查 Sys_Dictionary 的
        // TableName='Proj_BaseInfo' + Type='ServiceType'，该组合在库里 0 行 → 下拉永远为空。
        var serviceTypes = db.SysFileDictionaries
            .Where(d => d.FileType == "ServiceSystem" && d.Level == 2)
            .OrderBy(d => d.Sort).ToList();
        serviceTypes.Insert(0, new SysFileDictionary { FileDictionaryId = 0, Name = "全部" });
        CmbServiceType.ItemsSource = serviceTypes;
        CmbServiceType.DisplayMember = "Name";
        CmbServiceType.SelectedIndex = 0;

        // 年度：多选下拉，下拉内以 checkbox 勾选多个年份。
        // 「全部」项由 CheckedComboBoxStyleSettings 提供，不放进 ItemsSource；
        // 未勾选或勾选全部 = 不按年度筛选。
        var annuals = db.ProjBaseInfos
            .Where(p => p.Annual != null)
            .Select(p => p.Annual)
            .Distinct()
            .OrderByDescending(a => a)
            .ToList();
        _annualOptions = annuals;
        CmbAnnual.ItemsSource = annuals;
        CmbAnnual.UnselectAllItems();

        // 状态：项目状态字典（与老系统 DictionaryModel.ProjectStatus、
        // 本仓 WorkflowConfigService.LoadProjectStatuses 同口径）。此前误查 Sys_Dictionary
        // 的 TableName='Proj_BaseInfo' + Type='Status'，库里 0 行 → 下拉永远为空。
        var statuses = db.SysProjectDictionaries
            .Where(d => d.ProjectDictionary == "Status")
            .OrderBy(d => d.Sort).ToList();
        statuses.Insert(0, new SysProjectDictionary { ProjectDictionaryId = 0, Name = "全部" });
        CmbStatus.ItemsSource = statuses;
        CmbStatus.DisplayMember = "Name";
        CmbStatus.SelectedIndex = 0;

        // 业务人员（只列业务人员角色授权用户）
        var salesUsers = RoleUserService.GetUsersInRole(db, RoleUserService.BusinessRoleId);
        salesUsers.Insert(0, new SysUser { UserId = 0, Name = "全部" });
        CmbSales.ItemsSource = salesUsers;
        CmbSales.DisplayMember = "Name";
        CmbSales.SelectedItem = salesUsers[0];

        // PM（只列项目经理角色授权用户）
        var pmUsers = RoleUserService.GetUsersInRole(db, RoleUserService.PmRoleId);
        pmUsers.Insert(0, new SysUser { UserId = 0, Name = "全部" });
        CmbPm.ItemsSource = pmUsers;
        CmbPm.DisplayMember = "Name";
        CmbPm.SelectedItem = pmUsers[0];

        // 渠道
        var channels = db.CustChannels.OrderBy(c => c.Name).ToList();
        channels.Insert(0, new CustChannel { ChannelId = 0, Name = "全部" });
        CmbChannel.ItemsSource = channels;
        CmbChannel.DisplayMember = "Name";
        CmbChannel.SelectedItem = channels[0];

        // 收款
        CmbHasCollection.ItemsSource = new[] { "全部", "有收款", "无收款" };
        CmbHasCollection.SelectedIndex = 0;

        // 绩效
        CmbPerformance.ItemsSource = new[] { "全部", "是", "否" };
        CmbPerformance.SelectedIndex = 0;
    }

    private void Filter_Changed(object sender, RoutedEventArgs e) => ApplyMemoryFilter();

    /// <summary>可搜索下拉（业务人员/PM/渠道）选中后触发；输入过滤阶段不改 EditValue，不会误触发。</summary>
    private void LookupFilter_Changed(object sender, EditValueChangedEventArgs e) => ApplyMemoryFilter();

    /// <summary>年度多选：每次勾选/取消都会触发，重新应用筛选。</summary>
    private void CmbAnnual_EditValueChanged(object sender, EditValueChangedEventArgs e) => ApplyMemoryFilter();

    private void BtnSearch_Click(object sender, RoutedEventArgs e) => LoadData();

    private void BtnKeywordSearch_Click(object sender, RoutedEventArgs e)
        => ApplyKeywordFilter(TxtKeyword.Text);

    /// <summary>按项目编号/名称过滤当前全量行；空关键字恢复全量。</summary>
    public void ApplyKeywordFilter(string keyword)
    {
        _keyword = (keyword ?? string.Empty).Trim();

        // 输入框与内部关键字保持一致：搜索面板「搜索」触发 LoadData() 时用到的是框内文本。
        if (!string.Equals(TxtKeyword.Text, _keyword, StringComparison.Ordinal))
            TxtKeyword.Text = _keyword;

        ApplyMemoryFilter();
    }

    private static bool Contains(string value, string keyword)
        => (value ?? string.Empty).Contains(keyword, StringComparison.OrdinalIgnoreCase);

    /// <summary>当前展示行（过滤后可能是全量子集）；ItemsSource 未设置时回退全量。</summary>
    private List<ProFinanceSummaryDisplayRow> CurrentDisplayRows()
        => (gridControl.ItemsSource as IEnumerable<ProFinanceSummaryDisplayRow>)?.ToList()
           ?? _allRows;

    public IReadOnlyList<ProFinanceSummaryDisplayRow> DisplayRowsForTest
        => (gridControl.ItemsSource as IEnumerable<ProFinanceSummaryDisplayRow>)?.ToList()
           ?? new List<ProFinanceSummaryDisplayRow>();

    public string SummaryReceiveableForTest => TxtSumReceiveable.Text;

    public bool? SelectAllStateForTest => SelectAllState;

    public void SelectAllPerformanceForTest()
        => SelectAllPerformance_Click(this, new RoutedEventArgs());

    /// <summary>
    /// 组合当前关键字与搜索面板各条件，过滤内存中的全量行。
    /// 各下拉的「全部」（年度未勾选/勾选全部）不参与过滤。
    /// </summary>
    private void ApplyMemoryFilter()
    {
        IEnumerable<ProFinanceSummaryDisplayRow> filtered = _allRows;

        if (_keyword.Length > 0)
            filtered = filtered.Where(r =>
                Contains(r.ProjectNumber, _keyword) || Contains(r.Name, _keyword));

        // 机构：首项「全部」的 Id 是 "-1"
        if (CmbInstitution.SelectedItem is { } institution
            && institution.GetType().GetProperty("Id")?.GetValue(institution) is string institutionId
            && institutionId != "-1")
            filtered = filtered.Where(r => r.InstitutionId.ToString() == institutionId);

        // 服务类型
        if (CmbServiceType.SelectedItem is SysFileDictionary serviceType
            && serviceType.FileDictionaryId > 0)
            filtered = filtered.Where(r => r.ServiceTypeId == serviceType.FileDictionaryId);

        // 年度（多选）：未勾选或勾选全部 = 不筛选
        var annuals = CmbAnnual.SelectedItems?.OfType<string>().ToList() ?? new List<string>();
        if (annuals.Count > 0 && annuals.Count < _annualOptions.Count)
            filtered = filtered.Where(r => annuals.Contains(r.Annual));

        // 状态
        if (CmbStatus.SelectedItem is SysProjectDictionary status
            && status.ProjectDictionaryId > 0)
            filtered = filtered.Where(r => r.Status == status.ProjectDictionaryId);

        // 业务人员
        if (CmbSales.SelectedItem is SysUser sales && sales.UserId > 0)
            filtered = filtered.Where(r => r.SalesUserId == sales.UserId);

        // PM
        if (CmbPm.SelectedItem is SysUser pm && pm.UserId > 0)
            filtered = filtered.Where(r => r.PmuserId == pm.UserId);

        // 渠道
        if (CmbChannel.SelectedItem is CustChannel channel && channel.ChannelId > 0)
            filtered = filtered.Where(r => r.ChannelId == channel.ChannelId);

        // 收款
        if (CmbHasCollection.SelectedIndex == 1)
            filtered = filtered.Where(r => r.HasAmount > 0);
        else if (CmbHasCollection.SelectedIndex == 2)
            filtered = filtered.Where(r => r.HasAmount == 0);

        // 绩效
        if (CmbPerformance.SelectedIndex == 1)
            filtered = filtered.Where(r => r.IsPerformance);
        else if (CmbPerformance.SelectedIndex == 2)
            filtered = filtered.Where(r => !r.IsPerformance);

        gridControl.ItemsSource = filtered.ToList();
        UpdateSummaryFooter();
        UpdateSelectAllState();
    }

    #endregion

    #region 汇总栏

    private void UpdateSummaryFooter()
    {
        var rows = gridControl.ItemsSource as IEnumerable<ProFinanceSummaryDisplayRow>;
        if (rows == null) return;

        var list = rows.ToList();
        TxtSumReceiveable.Text = list.Sum(r => r.AccountReceiveable).ToString("N2");
        TxtSumHasAmount.Text = list.Sum(r => r.HasAmount).ToString("N2");
        TxtSumNotHasAmount.Text = list.Sum(r => r.NotHasAmount).ToString("N2");
        // 利润合计暂时隐藏（业务确认后再开放）：TxtSumProfit.Text = list.Sum(r => r.Profit).ToString("N2");
        TxtSumPayable.Text = list.Sum(r => r.Payable).ToString("N2");
        TxtSumHasPayable.Text = list.Sum(r => r.HasPayable).ToString("N2");
        TxtSumNotPayable.Text = list.Sum(r => r.NotPayable).ToString("N2");
    }

    #endregion

    #region Grid 事件

    private void ProjectNumber_Click(object sender, MouseButtonEventArgs e)
    {
        var row = gridControl.GetFocusedRow() as ProFinanceSummaryDisplayRow;
        if (row == null) return;

        using var db = new SageLightDbContext();
        var project = db.ProjBaseInfos.Find(row.ProjectId);
        if (project != null)
        {
            var window = new ProjectManagement.ProjectWindow(project);
            window.ShowDialog();
            LoadData();
        }
    }

    /// <summary>行勾选（用户点击）：只翻这一行，立即写库，不整表重载。
    /// 走 Click 而不是 Checked/Unchecked：表头批量改值经绑定回推也会触发 Checked，
    /// 只有真实点击才会派发 Click，避免万行逐个写库。</summary>
    private void PerformanceCheckBox_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement element
            || element.DataContext is not GridCellData cellData
            || cellData.Row is not ProFinanceSummaryDisplayRow row)
            return;

        try
        {
            using var db = new SageLightDbContext();
            db.ProjBaseInfos
                .Where(p => p.ProjectId == row.ProjectId)
                .ExecuteUpdate(s => s.SetProperty(p => p.IsPerformance, row.IsPerformance));

            UserAuditLogService.WriteExplicit("财务总表", "修改", "项目绩效",
                $"项目ID={row.ProjectId}，绩效={(row.IsPerformance ? "是" : "否")}");
        }
        catch (Exception ex)
        {
            // 落库失败：把勾选态翻回去（INPC 同步刷新视觉），不留下与库不一致的界面。
            row.IsPerformance = !row.IsPerformance;
            MessageBox.Show($"保存绩效失败：{ex.Message}", "提示",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        UpdateSelectAllState();
    }

    /// <summary>表头全选/全不选点击：存在未勾行 → 全部勾上，否则全部取消。
    /// 先改内存模型（各已渲染格的勾选框随 INPC 刷新），再一次性批量写库；
    /// 写库失败整批回滚界面状态。只作用于当前展示行：过滤态下不写被隐藏的行。</summary>
    private void SelectAllPerformance_Click(object sender, RoutedEventArgs e)
    {
        var rows = CurrentDisplayRows();
        if (rows.Count == 0)
        {
            UpdateSelectAllState();
            return;
        }

        var target = rows.Any(r => !r.IsPerformance);
        var changed = rows.Where(r => r.IsPerformance != target).ToList();
        foreach (var row in changed)
            row.IsPerformance = target;

        if (changed.Count > 0)
        {
            try
            {
                SavePerformanceBatch(changed.Select(r => r.ProjectId).ToList(), target);
            }
            catch (Exception ex)
            {
                foreach (var row in changed)
                    row.IsPerformance = !target;
                MessageBox.Show($"批量保存绩效失败：{ex.Message}", "提示",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        UpdateSelectAllState();
    }

    /// <summary>表头三态刷新：无行=空；部分勾=不定；全勾=勾。按当前展示行计算。</summary>
    private void UpdateSelectAllState()
    {
        var rows = CurrentDisplayRows();
        var total = rows.Count;
        var checkedCount = rows.Count(r => r.IsPerformance);
        SelectAllState = total == 0 || checkedCount == 0
            ? false
            : checkedCount == total ? true : null;
    }

    #endregion

    #region 导出

    public void ExportToExcel()
    {
        string? path = null;
        var exported = GridExportHelper.ExportWithFieldSelection(gridView, "选择导出字段", () =>
        {
            var dialog = new System.Windows.Forms.SaveFileDialog
            {
                Filter = "Excel Files (*.xlsx)|*.xlsx",
                FileName = $"项目财务汇总_{DateTime.Now:yyyyMMdd}.xlsx"
            };
            if (dialog.ShowDialog() != System.Windows.Forms.DialogResult.OK) return null;
            path = dialog.FileName;
            return path;
        });
        if (!exported) return;

        MessageBox.Show("导出成功", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    /// <summary>绩效导出：展示字段按勾选导出 + 项目ID；绩效列为可编辑的 是/否。
    /// 「绩效」「项目ID（勿修改）」为回导格式必需列，在勾选框中锁定必选。</summary>
    public void ExportPerformance()
    {
        // 当前展示行（过滤后）为空时不弹勾选/保存框，直接提示。
        var rows = CurrentDisplayRows();
        if (rows.Count == 0)
        {
            MessageBox.Show("没有可导出的数据", "提示",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var selectionWindow = new ExportFieldSelectionWindow(
            PerformanceBatchService.GetExportFieldOptions(), "选择导出字段");
        // Owner 不能用 Application.MainWindow（可能是已关闭的登录窗），沿用 PickOwnerWindow 惯例。
        selectionWindow.Owner = KnowledgeManagement.ProgressDialog.PickOwnerWindow(
            Application.Current?.Windows?.OfType<Window>() ?? System.Linq.Enumerable.Empty<Window>());
        if (selectionWindow.ShowDialog() != true) return; // 取消 → 中止导出
        var selectedKeys = selectionWindow.GetSelectedKeys();

        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Filter = "Excel Files (*.xlsx)|*.xlsx",
            FileName = $"项目财务绩效_{DateTime.Now:yyyyMMddHHmm}.xlsx"
        };
        if (dialog.ShowDialog() != true) return;

        try
        {
            PerformanceBatchService.Export(rows, dialog.FileName, selectedKeys);
            MessageBox.Show("导出成功", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"导出失败：{ex.Message}", "提示",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    /// <summary>批处理绩效导入：进度框 + 结果/日志窗口。</summary>
    public async Task ImportPerformanceAsync()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Filter = "Excel Files (*.xlsx)|*.xlsx",
            CheckFileExists = true
        };
        if (dialog.ShowDialog() != true) return;

        int batchId;
        try
        {
            batchId = await KnowledgeManagement.ProgressDialog.RunModalAsync(
                "正在批量更新绩效",
                dlg => Task.Run(() => PerformanceBatchService.RunImport(
                    dialog.FileName,
                    new Progress<PerformanceBatchProgress>(p =>
                        dlg.Report(new KnowledgeManagement.ProgressState(
                            p.Done, p.Total, p.Current))),
                    System.IO.Path.GetFileName(dialog.FileName),
                    Session.CurrentUser?.UserId,
                    Session.CurrentUser?.Name)));
        }
        catch (PerformanceBatchLogException ex)
        {
            // 绩效已经写库，只是审计日志没落上：必须如实告知，不能报「导入失败」。
            MessageBox.Show(
                $"绩效已更新 {ex.Result.Total} 行（成功 {ex.Result.Success} / 失败 {ex.Result.Fail}），" +
                $"但批处理日志写入失败：{ex.InnerException?.Message ?? ex.Message}",
                "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        catch (Exception ex)
        {
            MessageBox.Show($"批量导入失败：{ex.Message}", "提示",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        // async void 的调用方（工具栏按钮）没法 catch：刷新/弹窗异常在这里兜住。
        try
        {
            LoadData();
            ShowOwnedWindow(new PerformanceBatchLogWindow(batchId));
        }
        catch (Exception ex)
        {
            MessageBox.Show($"导入已完成，但刷新列表或打开日志失败：{ex.Message}", "提示",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    public void OpenPerformanceBatchLog()
        => ShowOwnedWindow(new PerformanceBatchLogWindow());

    private static void ShowOwnedWindow(Window window)
    {
        window.Owner = KnowledgeManagement.ProgressDialog.PickOwnerWindow(
            Application.Current?.Windows?.OfType<Window>() ?? System.Linq.Enumerable.Empty<Window>());
        window.ShowDialog();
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

/// <summary>
/// 项目财务总表行模型。原先用匿名对象，但勾选框需要可写、可通知的 IsPerformance
/// （用户勾选 TwoWay 回写；表头批量改值时靠 INPC 刷新已渲染行的勾选态）。
/// </summary>
public class ProFinanceSummaryDisplayRow : System.ComponentModel.INotifyPropertyChanged
{
    public int ProjectId { get; set; }
    public string Name { get; set; }
    public string ProjectNumber { get; set; }
    public string Annual { get; set; }
    public byte InstitutionId { get; set; }
    public int ServiceTypeId { get; set; }
    public short Status { get; set; }
    public int? SalesUserId { get; set; }
    public int? PmuserId { get; set; }
    public int? ChannelId { get; set; }
    public decimal AccountReceiveable { get; set; }
    public decimal HasAmount { get; set; }
    public decimal NotHasAmount => AccountReceiveable - HasAmount;
    public decimal RecivedBalanceAmount { get; set; }
    public decimal Payable { get; set; }
    public decimal HasPayable { get; set; }
    public decimal NotPayable => Payable - HasPayable;
    public decimal PayableBalanceAmount { get; set; }
    public decimal Profit => AccountReceiveable - Payable;

    private bool _isPerformance;

    public bool IsPerformance
    {
        get => _isPerformance;
        set
        {
            if (_isPerformance == value) return;
            _isPerformance = value;
            PropertyChanged?.Invoke(this,
                new System.ComponentModel.PropertyChangedEventArgs(nameof(IsPerformance)));
        }
    }

    public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
}
