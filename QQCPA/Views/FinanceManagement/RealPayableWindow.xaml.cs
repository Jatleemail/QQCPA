using DevExpress.Xpf.Core;
using DevExpress.Xpf.Grid;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace QQCPA.Views.FinanceManagement;

public partial class RealPayableWindow : DXWindow
{
    private readonly SageLightDbContext _db = new();
    private readonly FinaRealPayable? _editItem;
    private readonly string _moduleCode;
    private bool _isEditing;

    private List<SysDictionary> _payWays = new();
    private List<SysDictionary> _hasPayableTypes = new();
    private List<SysInstitution> _institutions = new();
    private List<BankAccount> _accounts = new();

    // 已付明细暂存（对齐老系统 hasPayableList 暂存模式）：
    // 新建实付保存前没有 RealPayableID，明细先存内存，保存主表后统一落库。
    private int _realPayableId;
    private List<FinaHasPayable> _pendingDetails = new();
    private List<FinaHasPayable> _detailsSnapshot = new();

    /// <summary>已付信息网格行显示对象。</summary>
    public class HasPayableDisplay
    {
        /// <summary>在暂存明细中的下标（新增行 HasPayableID 均为 0，行内编辑按下标定位）。</summary>
        public int Index { get; set; }
        public int HasPayableId { get; set; }
        public string Title { get; set; } = "";
        public decimal? Amount { get; set; }
        public string ContractName { get; set; } = "";
        public string ProjectName { get; set; } = "";
        public string PayTypeName { get; set; } = "";
        public string Description { get; set; } = "";
        public FinaHasPayable? Source { get; set; }
    }

    /// <summary>
    /// 实付编辑窗口 (匹配老系统 PayableInfoWindow)
    /// </summary>
    public RealPayableWindow(FinaRealPayable? item = null, string moduleCode = "")
    {
        InitializeComponent();
        _editItem = item;
        _moduleCode = moduleCode;
        _realPayableId = item?.RealPayableId ?? -1;

        ApplyRowIcons();
        LoadComboBoxData();

        if (item != null)
        {
            Title = item.Title ?? "实付编辑";
            FillFormFields(item);
            LoadHasPayables();
            filePanel.Bind(item.RealPayableId, "/Finance/RealPayable");
        }

        ApplyPermissions();
        SetToolbarState();

        if (item == null)
        {
            ToolbarCreate_Click(this, new RoutedEventArgs());
        }
    }

    #region 行内按钮图标

    /// <summary>DevExpress 26.1 内置 SVG 图标（资源路径形式，ProvideValue(null) 直接可用）。</summary>
    private static ImageSource LoadIcon(string resourcePath)
        => new DXImageExtension(resourcePath).ProvideValue(null) as ImageSource
           ?? throw new InvalidOperationException($"内置 SVG 图标不存在：{resourcePath}");

    private void ApplyRowIcons()
    {
        // 行内按钮（CellTemplate 用 DynamicResource 引用）
        Resources["HasPayableEditIcon"] = LoadIcon("svgimages/xaf/action_edit.svg");
        Resources["HasPayableDeleteIcon"] = LoadIcon("svgimages/xaf/action_delete.svg");

        // 工具栏 + 插入按钮图标（与实收窗口一致）
        BtnToolbarCreate.Glyph = LoadIcon("svgimages/xaf/action_new.svg");
        BtnToolbarModify.Glyph = LoadIcon("svgimages/xaf/action_edit.svg");
        BtnToolbarDelete.Glyph = LoadIcon("svgimages/xaf/action_delete.svg");
        BtnToolbarSave.Glyph = LoadIcon("svgimages/xaf/action_save.svg");
        BtnToolbarCancel.Glyph = LoadIcon("svgimages/xaf/action_cancel.svg");
        BtnInsertDetail.Glyph = LoadIcon("svgimages/scheduling/splitappointment.svg");

        foreach (var btn in new[] { BtnToolbarCreate, BtnToolbarModify, BtnToolbarDelete,
                                    BtnToolbarSave, BtnToolbarCancel, BtnInsertDetail })
        {
            btn.GlyphWidth = 16;
            btn.GlyphHeight = 16;
        }
    }

    #endregion

    #region 权限控制

    private void ApplyPermissions()
    {
        string permCode = string.IsNullOrEmpty(_moduleCode) ? "005" : _moduleCode + "001";
        BtnToolbarCreate.Tag = string.IsNullOrEmpty(_moduleCode) || Session.CanCreate(permCode);
        BtnToolbarModify.Tag = string.IsNullOrEmpty(_moduleCode) || Session.CanModify(permCode);
        BtnToolbarDelete.Tag = string.IsNullOrEmpty(_moduleCode) || Session.CanDelete(permCode);
        BtnToolbarSave.Tag = BtnToolbarCreate.Tag is true || BtnToolbarModify.Tag is true;
        BtnToolbarCancel.Tag = BtnToolbarSave.Tag;
    }

    #endregion

    #region 工具栏状态

    private void SetToolbarState()
    {
        BtnToolbarCreate.Visibility = BtnToolbarCreate.Tag is true ? Visibility.Visible : Visibility.Collapsed;
        BtnToolbarModify.Visibility = BtnToolbarModify.Tag is true ? Visibility.Visible : Visibility.Collapsed;
        BtnToolbarDelete.Visibility = BtnToolbarDelete.Tag is true ? Visibility.Visible : Visibility.Collapsed;
        BtnToolbarSave.Visibility = BtnToolbarSave.Tag is true ? Visibility.Visible : Visibility.Collapsed;
        BtnToolbarCancel.Visibility = BtnToolbarCancel.Tag is true ? Visibility.Visible : Visibility.Collapsed;

        BtnToolbarCreate.IsEnabled = !_isEditing;
        BtnToolbarModify.IsEnabled = !_isEditing && _editItem != null;
        BtnToolbarDelete.IsEnabled = !_isEditing && _editItem != null;
        BtnToolbarSave.IsEnabled = _isEditing;
        BtnToolbarCancel.IsEnabled = _isEditing;
        BtnInsertDetail.IsEnabled = _isEditing;
    }

    #endregion

    #region 数据加载

    private void LoadComboBoxData()
    {
        _payWays = _db.SysDictionaries
            .Where(d => d.TableName == "Fina_RealPayable" && d.Type == "RealPayableWay")
            .OrderBy(d => d.Sort).ToList();
        _hasPayableTypes = _db.SysDictionaries
            .Where(d => d.TableName == "Fina_HasPayableType" && d.Type == "HasPayableType")
            .OrderBy(d => d.Sort).ToList();
        _institutions = _db.SysInstitutions.OrderBy(i => i.Name).ToList();
        _accounts = _db.BankAccounts.OrderBy(a => a.AccountName).ToList();

        CmbPayWay.ItemsSource = _payWays;
        CmbPayWay.DisplayMember = "Name";
        CmbInstitution.ItemsSource = _institutions;
        CmbInstitution.DisplayMember = "Name";
        CmbAccount.ItemsSource = _accounts;
        CmbAccount.DisplayMember = "AccountName";
    }

    private void FillFormFields(FinaRealPayable item)
    {
        TxtTitle.Text = item.Title;
        TxtAmount.Text = item.Amount?.ToString("F2");
        TxtPayTarget.Text = item.PayableTarget;
        TxtSerial.Text = item.SerialNumber;
        TxtDesc.Text = item.Description;
        DatPayTime.DateTime = item.PayableTime ?? DateTime.Now;

        CmbPayWay.SelectedItem = _payWays.FirstOrDefault(d => d.DictionaryId == item.RealPayableWay);
        CmbInstitution.SelectedItem = _institutions.FirstOrDefault(i => i.InstitutionId == item.InstitutionId);
        CmbAccount.SelectedItem = _accounts.FirstOrDefault(a => a.AccountId == item.AccountId);
    }

    /// <summary>载入已有已付明细到暂存列表（克隆为非跟踪副本，保存时按 HasPayableID 做 diff）。</summary>
    private void LoadHasPayables()
    {
        if (_realPayableId <= 0) return;

        var entities = _db.FinaHasPayables
            .Where(h => h.RealPayableId == _realPayableId)
            .OrderBy(h => h.CreateTime)
            .ToList();
        _pendingDetails = entities.Select(CloneDetail).ToList();
        RefreshDetailsGrid();
    }

    /// <summary>把暂存明细投影到已付信息网格（合同/项目/付款类型名即时查库显示）。</summary>
    private void RefreshDetailsGrid()
    {
        var contracts = _db.ContractBaseInfos.ToDictionary(c => c.ContractId, c => c.Name ?? "");
        var projects = _db.ProjBaseInfos.ToDictionary(p => p.ProjectId, p => p.Name ?? "");
        var payTypes = _hasPayableTypes.ToDictionary(d => d.DictionaryId, d => d.Name ?? "");

        hasPayableGrid.ItemsSource = _pendingDetails.Select((h, index) => new HasPayableDisplay
        {
            Index = index,
            HasPayableId = h.HasPayableId,
            Title = h.Title ?? "",
            Amount = h.Amount,
            ContractName = h.ContractId is int cid ? contracts.GetValueOrDefault(cid, "") : "",
            ProjectName = h.ProjectId is int pid ? projects.GetValueOrDefault(pid, "") : "",
            PayTypeName = h.HasPayableType is short t ? payTypes.GetValueOrDefault(t, "") : "",
            Description = h.Description ?? "",
            Source = h
        }).ToList();
    }

    private static FinaHasPayable CloneDetail(FinaHasPayable h) => new()
    {
        HasPayableId = h.HasPayableId,
        RealPayableId = h.RealPayableId,
        Title = h.Title,
        ContractId = h.ContractId,
        ProjectId = h.ProjectId,
        HasPayableType = h.HasPayableType,
        HasPayableTargetType = h.HasPayableTargetType,
        HasPayableTarget = h.HasPayableTarget,
        HasPayableTargetAnother = h.HasPayableTargetAnother,
        Amount = h.Amount,
        BalanceAmount = h.BalanceAmount,
        HasPayableDate = h.HasPayableDate,
        Description = h.Description,
        CreateTime = h.CreateTime,
        CreateUserId = h.CreateUserId,
        ReaderId = h.ReaderId,
        EditorId = h.EditorId,
        RelationId = h.RelationId
    };

    #endregion

    #region 工具栏事件

    private void ToolbarCreate_Click(object sender, RoutedEventArgs e)
    {
        _realPayableId = -1;
        ClearFormFields();
        _pendingDetails = new List<FinaHasPayable>();
        RefreshDetailsGrid();
        SetFormEnabled(true);
        _isEditing = true;
        SetToolbarState();
    }

    private void ToolbarModify_Click(object sender, RoutedEventArgs e)
    {
        if (_editItem == null) return;
        _detailsSnapshot = _pendingDetails.Select(CloneDetail).ToList();
        SetFormEnabled(true);
        _isEditing = true;
        SetToolbarState();
    }

    private void ToolbarDelete_Click(object sender, RoutedEventArgs e)
    {
        if (_editItem == null) return;

        var result = MessageBox.Show($"确定要删除付款「{_editItem.Title}」吗？",
            "确认删除", MessageBoxButton.OKCancel, MessageBoxImage.Question);
        if (result != MessageBoxResult.OK) return;

        var entity = _db.FinaRealPayables.Find(_editItem.RealPayableId);
        if (entity != null)
        {
            _db.FinaRealPayables.Remove(entity);
            _db.SaveChanges();
        }

        MessageBox.Show("删除成功", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
        DialogResult = true;
        Close();
    }

    private void ToolbarSave_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(TxtTitle.Text))
        {
            MessageBox.Show("款项不能为空", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        // 保存兜底校验：已付明细合计必须等于实付金额 + 项目应付校验（对齐老系统）
        if (!decimal.TryParse(TxtAmount.Text, out var totalAmount) || totalAmount <= 0)
        {
            MessageBox.Show("请先填写正确的实付金额", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var entries = _pendingDetails.Select(h =>
            new RealPayableSplitService.SplitEntry(h.ContractId, h.ProjectId, h.Amount, h.HasPayableId)).ToList();
        var splitError = RealPayableSplitService.ValidateEntries(entries, totalAmount);
        if (splitError == null)
            splitError = RealPayableSplitService.ValidateProjectPayable(entries, _realPayableId);
        if (splitError != null)
        {
            MessageBox.Show(splitError, "拆分错误", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var userId = Session.CurrentUser?.UserId ?? 0;

        if (_editItem != null)
        {
            var p = _db.FinaRealPayables.Find(_editItem.RealPayableId);
            if (p != null)
            {
                ApplyFormToEntity(p);
                _db.SaveChanges();
                RealPayableSplitService.ApplyPendingDetails(_db, p.RealPayableId,
                    _pendingDetails, DatPayTime.DateTime, userId);
            }
        }
        else
        {
            var newPayable = new FinaRealPayable
            {
                CreateTime = DateTime.Now,
                CreateUserId = userId,
                RelationId = Guid.NewGuid().ToString()
            };
            ApplyFormToEntity(newPayable);
            _db.FinaRealPayables.Add(newPayable);
            _db.SaveChanges();
            _realPayableId = newPayable.RealPayableId;
            RealPayableSplitService.ApplyPendingDetails(_db, newPayable.RealPayableId,
                _pendingDetails, DatPayTime.DateTime, userId);
            filePanel.Bind(newPayable.RealPayableId, "/Finance/RealPayable");
        }

        _isEditing = false;
        SetFormEnabled(false);
        SetToolbarState();

        MessageBox.Show("保存成功", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
        DialogResult = true;
        Close();
    }

    private void ToolbarCancel_Click(object sender, RoutedEventArgs e)
    {
        _isEditing = false;
        SetFormEnabled(false);

        if (_editItem != null)
        {
            FillFormFields(_editItem);
            _pendingDetails = _detailsSnapshot.Select(CloneDetail).ToList();
            RefreshDetailsGrid();
        }
        else
        {
            ClearFormFields();
            _pendingDetails = new List<FinaHasPayable>();
            RefreshDetailsGrid();
        }

        SetToolbarState();
    }

    private void ApplyFormToEntity(FinaRealPayable p)
    {
        p.Title = TxtTitle.Text;
        p.Amount = decimal.TryParse(TxtAmount.Text, out var a) ? a : 0;
        p.RealPayableWay = (short?)(CmbPayWay.SelectedItem as SysDictionary)?.DictionaryId;
        p.PayableTarget = TxtPayTarget.Text;
        p.InstitutionId = (CmbInstitution.SelectedItem as SysInstitution)?.InstitutionId;
        p.AccountId = (CmbAccount.SelectedItem as BankAccount)?.AccountId;
        p.SerialNumber = TxtSerial.Text;
        p.PayableTime = DatPayTime.DateTime;
        p.Description = TxtDesc.Text;
    }

    private void SetFormEnabled(bool enabled)
    {
        TxtTitle.IsEnabled = enabled;
        TxtAmount.IsEnabled = enabled;
        TxtPayTarget.IsEnabled = enabled;
        TxtSerial.IsEnabled = enabled;
        TxtDesc.IsEnabled = enabled;
        DatPayTime.IsEnabled = enabled;
        CmbPayWay.IsEnabled = enabled;
        CmbInstitution.IsEnabled = enabled;
        CmbAccount.IsEnabled = enabled;
    }

    private void ClearFormFields()
    {
        TxtTitle.Text = "";
        TxtAmount.Text = "";
        TxtPayTarget.Text = "";
        TxtSerial.Text = "";
        TxtDesc.Text = "";
        DatPayTime.DateTime = DateTime.Now;
        CmbPayWay.SelectedItem = null;
        CmbInstitution.SelectedItem = null;
        CmbAccount.SelectedItem = null;
    }

    #endregion

    #region 已付信息（付款拆分）

    /// <summary>
    /// 直测缝（public：本仓没有 InternalsVisibleTo）。「插入」弹的是模态拆分对话框，
    /// 本机无合成输入，端到端直测改为：真实驱动拆分对话框拿到 Result 后，经本方法注入。
    /// </summary>
    public void ApplySplitResultForTest(List<FinaHasPayable> result)
    {
        _pendingDetails = result;
        RefreshDetailsGrid();
    }

    /// <summary>查看态点击行内按钮时自动进入编辑态（与工具栏「修改」同一路径）。</summary>
    private bool EnsureEditing()
    {
        if (_isEditing) return true;
        if (_editItem == null) return false;
        ToolbarModify_Click(this, new RoutedEventArgs());
        return _isEditing;
    }

    private HasPayableDisplay? RowFromButton(object sender)
    {
        if (sender is not DependencyObject element) return null;
        if (hasPayableGrid.View is not TableView view) return null;
        var handle = view.GetRowHandleByTreeElement(element);
        return hasPayableGrid.GetRow(handle) as HasPayableDisplay;
    }

    /// <summary>「插入」：打开付款拆分对话框，把实付金额分配到合同/项目（预载当前明细）。</summary>
    private void InsertDetail_Click(object sender, RoutedEventArgs e)
    {
        if (!EnsureEditing()) return;

        if (!decimal.TryParse(TxtAmount.Text, out var totalAmount) || totalAmount <= 0)
        {
            MessageBox.Show("请先填写正确的实付金额，再进行拆分", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var window = new HasPayableSplitWindow(totalAmount, _pendingDetails, _realPayableId) { Owner = this };
        if (window.ShowDialog() == true)
        {
            _pendingDetails = window.Result;
            RefreshDetailsGrid();
        }
    }

    /// <summary>行内「编辑」：打开拆分对话框并预载该行到编辑表单。</summary>
    private void EditHasPayable_Click(object sender, RoutedEventArgs e)
    {
        if (!EnsureEditing()) return;

        var row = RowFromButton(sender);
        if (row == null)
        {
            MessageBox.Show("未能定位到所选明细行，请重试", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (!decimal.TryParse(TxtAmount.Text, out var totalAmount) || totalAmount <= 0)
        {
            MessageBox.Show("请先填写正确的实付金额，再进行拆分", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var window = new HasPayableSplitWindow(totalAmount, _pendingDetails, _realPayableId) { Owner = this };
        window.BeginEditAt(row.Index);
        if (window.ShowDialog() == true)
        {
            _pendingDetails = window.Result;
            RefreshDetailsGrid();
        }
    }

    /// <summary>行内「删除」：从暂存明细移除，保存时统一落库。</summary>
    private void DeleteHasPayable_Click(object sender, RoutedEventArgs e)
    {
        if (!EnsureEditing()) return;

        var row = RowFromButton(sender);
        if (row == null)
        {
            MessageBox.Show("未能定位到所选明细行，请重试", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var result = MessageBox.Show($"确定要删除已付信息「{row.Title}」吗？",
            "确认删除", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (result != MessageBoxResult.Yes) return;

        if (row.Index >= 0 && row.Index < _pendingDetails.Count)
            _pendingDetails.RemoveAt(row.Index);
        RefreshDetailsGrid();
    }

    #endregion
}
