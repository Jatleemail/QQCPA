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
/// 付款拆分对话框（对齐老系统 HasPayableWindow）：
/// 项目先行（可搜索），合同随项目自动带出；选中项目即显示「项目应付/已付/还可付」；
/// 明细列表行内可修改/删除；确定时校验：合计必须等于实付总额 + 项目应付校验。
/// </summary>
public partial class HasPayableSplitWindow : DXWindow
{
    /// <summary>一行付款拆分明细。合同由项目派生（ProjBaseInfo.ContractId），不可单独指定。</summary>
    public class SplitRow : INotifyPropertyChanged
    {
        public int HasPayableId { get; set; }

        private int? _projectId;
        private decimal? _amount;
        private string? _title;
        private string? _description;
        private string? _contractName;
        private string? _projectName;
        private string? _projectNumber;
        private string? _payTypeName;
        private short? _payType;

        public int? ProjectId
        {
            get => _projectId;
            set { _projectId = value; OnPropertyChanged(nameof(ProjectId)); }
        }

        public int? ContractId { get; set; }

        public decimal? Amount
        {
            get => _amount;
            set { _amount = value; OnPropertyChanged(nameof(Amount)); }
        }

        public string? Title
        {
            get => _title;
            set { _title = value; OnPropertyChanged(nameof(Title)); }
        }

        public string? Description
        {
            get => _description;
            set { _description = value; OnPropertyChanged(nameof(Description)); }
        }

        public short? PayType
        {
            get => _payType;
            set { _payType = value; OnPropertyChanged(nameof(PayType)); }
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

        public string? ProjectNumber
        {
            get => _projectNumber;
            set { _projectNumber = value; OnPropertyChanged(nameof(ProjectNumber)); }
        }

        public string? PayTypeName
        {
            get => _payTypeName;
            set { _payTypeName = value; OnPropertyChanged(nameof(PayTypeName)); }
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        private void OnPropertyChanged(string name)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    private readonly SageLightDbContext _db = new();
    private readonly decimal _total;
    private readonly int _realPayableId;
    private readonly ObservableCollection<SplitRow> _rows = new();

    private List<RealCollectionSplitService.ProjectOption> _projectOptions = new();
    private List<SysDictionary> _payTypes = new();

    private SplitRow? _editingRow;

    /// <summary>确定后的拆分明细（未落库，由主窗口在保存时统一写库）。</summary>
    public List<FinaHasPayable> Result { get; private set; } = new();

    /// <summary>拆分行集合（直测缝）。</summary>
    public ObservableCollection<SplitRow> SplitRows => _rows;

    public HasPayableSplitWindow(decimal total, List<FinaHasPayable>? existing = null, int realPayableId = 0)
    {
        InitializeComponent();
        _total = total;
        _realPayableId = realPayableId;

        Resources["PayableSplitEditIcon"] = LoadIcon("svgimages/xaf/action_edit.svg");
        Resources["PayableSplitDeleteIcon"] = LoadIcon("svgimages/xaf/action_delete.svg");

        TxtTotal.Text = total.ToString("F2");
        LoadComboBoxData();

        if (existing != null)
        {
            foreach (var h in existing)
            {
                var row = new SplitRow
                {
                    HasPayableId = h.HasPayableId,
                    ProjectId = h.ProjectId,
                    Amount = h.Amount,
                    Title = h.Title,
                    PayType = h.HasPayableType,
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

    private static System.Windows.Media.ImageSource LoadIcon(string resourcePath)
        => new DXImageExtension(resourcePath).ProvideValue(null) as System.Windows.Media.ImageSource
           ?? throw new InvalidOperationException($"内置 SVG 图标不存在：{resourcePath}");

    private void LoadComboBoxData()
    {
        _projectOptions = RealCollectionSplitService.GetProjectOptions(_db);
        CmbProject.ItemsSource = _projectOptions;

        // 老系统 DictionaryModel 的键是 Fina_HasPayableType（不是 Fina_HasPayable）
        _payTypes = _db.SysDictionaries
            .Where(d => d.TableName == "Fina_HasPayableType" && d.Type == "HasPayableType")
            .OrderBy(d => d.Sort).ToList();
        CmbPayType.ItemsSource = _payTypes;
        CmbPayType.DisplayMember = "Name";
    }

    private void ApplyProjectDerivation(SplitRow row)
    {
        var option = row.ProjectId is int pid
            ? _projectOptions.FirstOrDefault(p => p.ProjectId == pid)
            : null;
        row.ContractId = option?.ContractId;
        row.ContractName = option?.ContractName ?? "";
        row.ProjectName = option?.Name ?? "";
        row.ProjectNumber = option?.ProjectNumber ?? "";
        row.PayTypeName = _payTypes.FirstOrDefault(d => d.DictionaryId == row.PayType)?.Name ?? row.PayTypeName;
    }

    #region 表单

    private void CmbProject_EditValueChanged(object sender, EditValueChangedEventArgs e)
    {
        var option = SelectedProjectOption();
        TxtContract.Text = option?.ContractName ?? "";
        RefreshProjectInfo();
    }

    private RealCollectionSplitService.ProjectOption? SelectedProjectOption()
        => _projectOptions.FirstOrDefault(p => p.ProjectId == (CmbProject.EditValue as int?));

    /// <summary>
    /// 项目在本次拆分暂存口径下还可分配的金额：
    /// 数据库应付余额（排除当前实付单）− 本次拆分中该项目已分配的行金额（编辑某行时排除该行自身）。
    /// </summary>
    private decimal RemainingForProject(int projectId, SplitRow? excludeRow)
    {
        var (_, remaining) =
            RealPayableSplitService.GetProjectPayableInfo(_db, projectId, _realPayableId);
        var allocatedInDialog = _rows
            .Where(r => !ReferenceEquals(r, excludeRow) && r.ProjectId == projectId)
            .Sum(r => r.Amount ?? 0);
        return remaining - allocatedInDialog;
    }

    /// <summary>直测缝：暂存口径下该项目的剩余可分配额。</summary>
    public decimal RemainingForProjectForTest(int projectId) => RemainingForProject(projectId, null);

    private void RefreshProjectInfo()
    {
        var option = SelectedProjectOption();
        if (option == null)
        {
            TxtProjectInfo.Text = "";
            return;
        }

        var (payable, remaining) =
            RealPayableSplitService.GetProjectPayableInfo(_db, option.ProjectId, _realPayableId);
        var available = RemainingForProject(option.ProjectId, _editingRow);
        TxtProjectInfo.Text =
            $"项目应付：{payable:F2}，已付：{payable - remaining:F2}，还可付：{available:F2}";
    }

    private void AddOrUpdate_Click(object sender, RoutedEventArgs e)
    {
        var option = SelectedProjectOption();
        if (option == null)
        {
            MessageBox.Show("请先选择项目", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var available = RemainingForProject(option.ProjectId, _editingRow);
        if (available <= 0)
        {
            MessageBox.Show("项目已经全部付款，无需付款！", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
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
                $"项目「{option.Name}」还可付 {available:F2} 元，本次分配 {amount:F2} 元超出，请调整金额（不超过 {available:F2} 元）。",
                "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var payType = CmbPayType.SelectedItem as SysDictionary;
        var title = string.IsNullOrWhiteSpace(TxtRowTitle.Text) ? option.Name : TxtRowTitle.Text;

        if (_editingRow == null)
        {
            var row = new SplitRow
            {
                ProjectId = option.ProjectId,
                Amount = amount,
                Title = title,
                PayType = (short?)payType?.DictionaryId,
                Description = TxtRowDesc.Text
            };
            ApplyProjectDerivation(row);
            row.PropertyChanged += Row_PropertyChanged;
            _rows.Add(row);
        }
        else
        {
            _editingRow.ProjectId = option.ProjectId;
            _editingRow.Amount = amount;
            _editingRow.Title = title;
            _editingRow.PayType = (short?)payType?.DictionaryId;
            _editingRow.Description = TxtRowDesc.Text;
            ApplyProjectDerivation(_editingRow);
        }

        ResetForm();
        RecalcTotals();
    }

    private void CancelEdit_Click(object sender, RoutedEventArgs e)
        => ResetForm();

    private void ResetForm()
    {
        _editingRow = null;
        CmbProject.SelectedItem = null;
        CmbPayType.SelectedItem = null;
        TxtRowAmount.Text = "";
        TxtRowTitle.Text = "";
        TxtRowDesc.Text = "";
        TxtContract.Text = "";
        TxtProjectInfo.Text = "";
        BtnAddOrUpdate.Content = "添加";
        BtnCancelEdit.Visibility = Visibility.Collapsed;
    }

    #endregion

    #region 明细行操作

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

        LoadRowIntoForm(row);
    }

    /// <summary>直测/主窗口用：按暂存明细下标把某行载入编辑表单。</summary>
    public void BeginEditAt(int index)
    {
        if (index < 0 || index >= _rows.Count) return;
        LoadRowIntoForm(_rows[index]);
    }

    private void LoadRowIntoForm(SplitRow row)
    {
        _editingRow = row;
        CmbProject.EditValue = row.ProjectId;
        CmbPayType.SelectedItem = _payTypes.FirstOrDefault(d => d.DictionaryId == row.PayType);
        TxtRowAmount.Text = row.Amount?.ToString("F2") ?? "";
        TxtRowTitle.Text = row.Title ?? "";
        TxtRowDesc.Text = row.Description ?? "";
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
        RefreshProjectInfo();
    }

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

    #region 确认/取消

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        var entries = _rows.Select(r => new RealPayableSplitService.SplitEntry(
            r.ContractId, r.ProjectId, r.Amount, r.HasPayableId)).ToList();

        var error = RealPayableSplitService.ValidateEntries(entries, _total);
        if (error == null)
            error = RealPayableSplitService.ValidateProjectPayable(entries, _realPayableId);

        if (error != null)
        {
            MessageBox.Show(error, "拆分错误", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        Result = _rows.Select(r => new FinaHasPayable
        {
            HasPayableId = r.HasPayableId,
            ContractId = r.ContractId,
            ProjectId = r.ProjectId,
            Title = r.Title,
            Amount = r.Amount,
            BalanceAmount = r.Amount,
            HasPayableType = r.PayType,
            Description = r.Description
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
