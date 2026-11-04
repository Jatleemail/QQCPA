using DevExpress.Data.Filtering;
using DevExpress.Xpf.Core;
using DevExpress.Xpf.Editors;
using DevExpress.Xpf.Grid;
using QQCPA.Data;
using QQCPA.Models;
using QQCPA.Services;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Windows;

namespace QQCPA.Views.FinanceManagement;

/// <summary>
/// 收款拆分对话框（结构对齐老系统「已收信息」窗口：单条表单录入 + 明细列表）：
/// 项目先行（可搜索 LookUpEdit），合同随项目自动带出；选中项目即显示
/// 「项目应收/已收/还需接收」（老系统 ProjectRe）；明细列表行内可直接改
/// 项目（可搜索下拉）/金额/说明，合同列自动更新，✕ 删除行；
/// 确定时校验：合计必须等于实收总额 + 项目应收校验（老系统 ReceivedValidateWithSave）。
/// </summary>
public partial class HasReceivedSplitWindow : DXWindow
{
    /// <summary>一行拆分明细。合同由项目派生（ProjBaseInfo.ContractId），不可单独指定。</summary>
    public class SplitRow : INotifyPropertyChanged
    {
        public int HasReceivedId { get; set; }

        /// <summary>已收编号（新增行在保存时生成，这里只做展示/回传）。</summary>
        public string? HasReceivedNumber { get; set; }

        private DateTime? _beginTime;
        public DateTime? BeginTime
        {
            get => _beginTime;
            set { _beginTime = value; OnPropertyChanged(nameof(BeginTime)); }
        }

        private DateTime? _endTime;
        public DateTime? EndTime
        {
            get => _endTime;
            set { _endTime = value; OnPropertyChanged(nameof(EndTime)); }
        }

        private int? _projectId;
        private decimal? _amount;
        private string? _description;
        private string? _contractName;
        private string? _projectName;

        public int? ProjectId
        {
            get => _projectId;
            set { _projectId = value; OnPropertyChanged(nameof(ProjectId)); }
        }

        /// <summary>合同编号（由项目派生，随 ProjectId 联动更新）。</summary>
        public int? ContractId { get; set; }

        public decimal? Amount
        {
            get => _amount;
            set { _amount = value; OnPropertyChanged(nameof(Amount)); }
        }

        public string? Description
        {
            get => _description;
            set { _description = value; OnPropertyChanged(nameof(Description)); }
        }

        public string? ContractName
        {
            get => _contractName;
            set { _contractName = value; OnPropertyChanged(nameof(ContractName)); }
        }

        public string? ProjectName
        {
            get => _projectName;
            set { _projectName = value; OnPropertyChanged(nameof(ProjectName)); }
        }

        private string? _projectNumber;
        public string? ProjectNumber
        {
            get => _projectNumber;
            set { _projectNumber = value; OnPropertyChanged(nameof(ProjectNumber)); }
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        private void OnPropertyChanged(string name)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    private readonly SageLightDbContext _db = new();
    private readonly decimal _total;
    private readonly int _realCollectionId;
    private readonly int? _contractId;
    private readonly ObservableCollection<SplitRow> _rows = new();

    private List<RealCollectionSplitService.ProjectOption> _projectOptions = new();

    /// <summary>当前载入表单编辑的行（null = 新增模式）。</summary>
    private SplitRow? _editingRow;

    /// <summary>确定后的拆分明细（未落库，由主窗口在保存时统一写库）。</summary>
    public List<FinaHasReceived> Result { get; private set; } = new();

    /// <summary>拆分行集合（直测缝：本仓没有 InternalsVisibleTo，端到端直测从这里取行断言）。</summary>
    public ObservableCollection<SplitRow> SplitRows => _rows;

    public HasReceivedSplitWindow(decimal total, List<FinaHasReceived>? existing = null,
        int realCollectionId = 0, int? contractId = null)
    {
        InitializeComponent();
        _total = total;
        _contractId = contractId;

        // 行内 ✎/✕ 按钮的 SVG 图标（DevExpress 内置，代码加载进资源供 CellTemplate DynamicResource 引用）
        Resources["SplitEditIcon"] = LoadIcon("svgimages/xaf/action_edit.svg");
        Resources["SplitDeleteIcon"] = LoadIcon("svgimages/xaf/action_delete.svg");
        _realCollectionId = realCollectionId;

        TxtTotal.Text = total.ToString("F2");

        // 搜索关键字作用到下拉的全部展示列（名称/编号/业务人员/项目经理/状态）
        CmbProject.SubstituteDisplayFilter += ApplyMultiFieldLookupFilter;

        LoadComboBoxData();

        if (existing != null)
        {
            foreach (var h in existing)
            {
                var row = new SplitRow
                {
                    HasReceivedId = h.HasReceivedId,
                    HasReceivedNumber = h.HasReceivedNumber,
                    ProjectId = h.ProjectId,
                    Amount = h.Amount,
                    BeginTime = h.BeginTime,
                    EndTime = h.EndTime,
                    Description = h.Description
                };
                ApplyProjectDerivation(row);
                _rows.Add(row);
            }
        }

        foreach (var row in _rows)
            row.PropertyChanged += Row_PropertyChanged;

        splitGrid.ItemsSource = _rows;
        RecalcTotals();
    }

    /// <summary>DevExpress 26.1 内置 SVG 图标（资源路径形式，ProvideValue(null) 直接可用）。</summary>
    private static System.Windows.Media.ImageSource LoadIcon(string resourcePath)
        => new DXImageExtension(resourcePath).ProvideValue(null) as System.Windows.Media.ImageSource
           ?? throw new InvalidOperationException($"内置 SVG 图标不存在：{resourcePath}");

    private void LoadComboBoxData()
    {
        // 只含带合同的项目（合同由项目派生，无合同的项目无法参与拆分）
        _projectOptions = RealCollectionSplitService.GetProjectOptions(_db);
        if (_contractId is int cid && cid > 0)
            _projectOptions = _projectOptions.Where(p => p.ContractId == cid).ToList();

        CmbProject.ItemsSource = _projectOptions;
    }

    /// <summary>按行项目派生合同编号与显示名（项目先行，合同自动带出）。</summary>
    private void ApplyProjectDerivation(SplitRow row)
    {
        var option = row.ProjectId is int pid
            ? _projectOptions.FirstOrDefault(p => p.ProjectId == pid)
            : null;
        row.ContractId = option?.ContractId;
        row.ContractName = option?.ContractName ?? "";
        row.ProjectName = option?.Name ?? "";
        row.ProjectNumber = option?.ProjectNumber ?? "";
    }

    #region 表单

    /// <summary>项目变化 → 合同自动带出 + 显示「项目应收/已收/还需接收」。</summary>
    private void CmbProject_EditValueChanged(object sender, EditValueChangedEventArgs e)
    {
        var option = SelectedProjectOption();
        TxtContract.Text = option?.ContractName ?? "";
        RefreshProjectInfo();
        UpdatePeriodRequirementIndicators(option);
    }

    /// <summary>财务服务项目：开始/结束时间标签显示必填星号。</summary>
    private void UpdatePeriodRequirementIndicators(RealCollectionSplitService.ProjectOption? option)
    {
        var required = ContractFinanceService.IsFinancialServiceType(option?.ServiceTypeId);
        LblBegin.Text = required ? "*开始时间" : "开始时间";
        LblEnd.Text = required ? "*结束时间" : "结束时间";
    }

    private RealCollectionSplitService.ProjectOption? SelectedProjectOption()
        => _projectOptions.FirstOrDefault(p => p.ProjectId == (CmbProject.EditValue as int?));

    /// <summary>
    /// 项目在**本次拆分暂存口径**下还可分配的金额：
    /// 数据库应收余额（排除当前实收单）− 本次拆分中该项目已分配的行金额（编辑某行时排除该行自身）。
    /// </summary>
    private decimal RemainingForProject(int projectId, SplitRow? excludeRow)
    {
        var (_, remaining) =
            RealCollectionSplitService.GetProjectReceivableInfo(_db, projectId, _realCollectionId);
        var allocatedInDialog = _rows
            .Where(r => !ReferenceEquals(r, excludeRow) && r.ProjectId == projectId)
            .Sum(r => r.Amount ?? 0);
        return remaining - allocatedInDialog;
    }

    /// <summary>直测缝（public：本仓没有 InternalsVisibleTo）：暂存口径下该项目的剩余可分配额。</summary>
    public decimal RemainingForProjectForTest(int projectId) => RemainingForProject(projectId, null);

    private void RefreshProjectInfo()
    {
        var option = SelectedProjectOption();
        if (option == null)
        {
            TxtProjectInfo.Text = "";
            return;
        }

        var (receivable, remaining) =
            RealCollectionSplitService.GetProjectReceivableInfo(_db, option.ProjectId, _realCollectionId);
        // 还需接收按暂存口径显示（已扣除本次拆分中该项目已分配的行，编辑态排除当前编辑行）
        var available = RemainingForProject(option.ProjectId, _editingRow);
        TxtProjectInfo.Text =
            $"项目应收：{receivable:F2}，已收：{receivable - remaining:F2}，还需接收：{available:F2}";
    }

    /// <summary>「添加 / 保存修改」：表单校验通过后新增或写回明细行。</summary>
    private void AddOrUpdate_Click(object sender, RoutedEventArgs e)
    {
        var option = SelectedProjectOption();
        if (option == null)
        {
            MessageBox.Show("请先选择项目", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        // 暂存口径下的剩余可分配额（含本次拆分中该项目已添加的行；编辑态排除当前编辑行）
        var available = RemainingForProject(option.ProjectId, _editingRow);
        if (available <= 0)
        {
            MessageBox.Show("项目已经全部回款，无需收款！", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (!decimal.TryParse(TxtRowAmount.Text, out var amount) || amount <= 0)
        {
            MessageBox.Show("金额必须填写且大于 0", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (amount > available)
        {
            MessageBox.Show(
                $"项目「{option.Name}」还需接收 {available:F2} 元，本次分配 {amount:F2} 元超出，请调整金额（不超过 {available:F2} 元）。",
                "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var beginTime = DatBegin.EditValue as DateTime?;
        var endTime = DatEnd.EditValue as DateTime?;
        if (ContractFinanceService.IsFinancialServiceType(option.ServiceTypeId)
            && (beginTime == null || endTime == null))
        {
            MessageBox.Show("财务服务项目的已收信息必须填写开始时间和结束时间",
                "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (_editingRow == null)
        {
            var row = new SplitRow
            {
                ProjectId = option.ProjectId,
                Amount = amount,
                BeginTime = beginTime,
                EndTime = endTime,
                Description = TxtRowDesc.Text
            };
            ApplyProjectDerivation(row);
            row.PropertyChanged += Row_PropertyChanged;
            _rows.Add(row);
        }
        else
        {
            // 修改：项目可换（合同随之自动更新），金额/说明/起止时间写回
            _editingRow.ProjectId = option.ProjectId;
            _editingRow.Amount = amount;
            _editingRow.BeginTime = beginTime;
            _editingRow.EndTime = endTime;
            _editingRow.Description = TxtRowDesc.Text;
        }

        ResetForm();
        RecalcTotals();
    }

    /// <summary>放弃当前编辑，回到新增模式。</summary>
    private void CancelEdit_Click(object sender, RoutedEventArgs e)
        => ResetForm();

    private void ResetForm()
    {
        _editingRow = null;
        CmbProject.SelectedItem = null;
        TxtRowAmount.Text = "";
        TxtRowDesc.Text = "";
        TxtContract.Text = "";
        TxtProjectInfo.Text = "";
        TxtRowNumber.Text = "保存后自动生成";
        DatBegin.EditValue = null;
        DatEnd.EditValue = null;
        BtnAddOrUpdate.Content = "添加";
        BtnCancelEdit.Visibility = Visibility.Collapsed;
        UpdatePeriodRequirementIndicators(null);
    }

    #endregion

    #region 明细行操作（按钮维护：✎ 载回表单修改 / ✕ 删除）

    /// <summary>
    /// 从行内按钮反查所属行。CellTemplate 的 DataContext 是 DXGrid 的 RowData 包装对象、
    /// 不是行对象本身（直接 `DataContext as SplitRow` 会静默失败），故按官方 API
    /// 用元素反查行句柄再取行。
    /// </summary>
    private SplitRow? RowFromButton(object sender)
    {
        if (sender is not DependencyObject element) return null;
        var handle = splitView.GetRowHandleByTreeElement(element);
        return splitGrid.GetRow(handle) as SplitRow;
    }

    private void EditRow_Click(object sender, RoutedEventArgs e)
    {
        if (RowFromButton(sender) is not SplitRow row)
        {
            MessageBox.Show("未能定位到所选明细行，请重试", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        _editingRow = row;
        CmbProject.EditValue = row.ProjectId;
        TxtRowAmount.Text = row.Amount?.ToString("F2") ?? "";
        TxtRowDesc.Text = row.Description ?? "";
        TxtRowNumber.Text = string.IsNullOrWhiteSpace(row.HasReceivedNumber)
            ? "保存后自动生成"
            : row.HasReceivedNumber;
        DatBegin.EditValue = row.BeginTime;
        DatEnd.EditValue = row.EndTime;
        BtnAddOrUpdate.Content = "保存修改";
        BtnCancelEdit.Visibility = Visibility.Visible;
    }

    private void DeleteRow_Click(object sender, RoutedEventArgs e)
    {
        if (RowFromButton(sender) is not SplitRow row)
        {
            MessageBox.Show("未能定位到所选明细行，请重试", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var result = MessageBox.Show(
            $"确定要删除「{row.ProjectName}」的 {row.Amount:F2} 元拆分行吗？",
            "确认删除", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (result != MessageBoxResult.Yes) return;

        _rows.Remove(row);
        row.PropertyChanged -= Row_PropertyChanged;
        if (ReferenceEquals(_editingRow, row))
            ResetForm();
        RecalcTotals();
        RefreshProjectInfo();   // 删除后释放的额度反映到暂存显示
    }

    /// <summary>行属性变化：项目变 → 重算派生合同并刷新；金额变 → 刷新合计。</summary>
    private void Row_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is not SplitRow row) return;
        if (e.PropertyName == nameof(SplitRow.ProjectId))
            ApplyProjectDerivation(row);
        if (e.PropertyName == nameof(SplitRow.Amount))
            RecalcTotals();
    }

    private void RecalcTotals()
    {
        var allocated = _rows.Sum(r => r.Amount ?? 0);
        TxtAllocated.Text = $"已分配 {allocated:F2} / 剩余 {_total - allocated:F2}";
    }

    #endregion

    /// <summary>
    /// 搜索关键字作用到下拉的全部展示列（默认只按 DisplayMember 过滤）。
    /// 任一字段 Contains 命中即保留该行。
    /// </summary>
    private static void ApplyMultiFieldLookupFilter(object? sender, DevExpress.Xpf.Editors.Helpers.SubstituteDisplayFilterEventArgs e)
    {
        if (string.IsNullOrEmpty(e.DisplayText)) return;

        var fields = new[] { "Name", "ProjectNumber", "SalesUserName", "PmUserName", "StatusText" };
        e.DisplayFilter = new GroupOperator(GroupOperatorType.Or,
            fields.Select(f => (CriteriaOperator)new FunctionOperator(
                FunctionOperatorType.Contains, new OperandProperty(f), e.DisplayText)));
    }

    #region 确认/取消

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        var entries = _rows.Select(r => new RealCollectionSplitService.SplitEntry(
            r.ContractId, r.ProjectId, r.Amount, r.HasReceivedId,
            r.BeginTime, r.EndTime)).ToList();

        // 校验一：合计必须等于实收总额
        var error = RealCollectionSplitService.ValidateEntries(entries, _total);
        // 校验二：财务服务项目的开始/结束时间必填
        if (error == null)
        {
            var projectIds = _rows.Where(r => r.ProjectId != null)
                .Select(r => r.ProjectId!.Value).Distinct().ToList();
            var serviceTypes = _db.ProjBaseInfos
                .Where(p => projectIds.Contains(p.ProjectId))
                .ToDictionary(p => p.ProjectId, p => p.ServiceTypeId);
            error = RealCollectionSplitService.ValidateFinancialPeriods(entries, serviceTypes);
        }
        // 校验三：项目应收（无应收 / 超应收拦截，对齐老系统）
        if (error == null)
            error = RealCollectionSplitService.ValidateProjectReceivable(entries, _realCollectionId);
        if (error != null)
        {
            MessageBox.Show(error, "拆分错误", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        Result = _rows.Select(r => new FinaHasReceived
        {
            HasReceivedId = r.HasReceivedId,
            HasReceivedNumber = r.HasReceivedNumber,
            ContractId = r.ContractId,
            ProjectId = r.ProjectId,
            Amount = r.Amount,
            BalanceAmount = r.Amount,
            BeginTime = r.BeginTime,
            EndTime = r.EndTime,
            Description = r.Description,
            // 拆分行标题默认取项目名（同老系统已收信息标题语义）
            Title = r.ProjectName ?? ""
        }).ToList();

        DialogResult = true;
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    #endregion
}
