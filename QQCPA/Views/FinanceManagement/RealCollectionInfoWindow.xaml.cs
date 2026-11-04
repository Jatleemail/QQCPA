using DevExpress.Xpf.Core;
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

public partial class RealCollectionInfoWindow : DXWindow
{
    private readonly SageLightDbContext _db = new();
    private readonly FinaRealCollection? _editItem;
    private readonly string _moduleCode;
    private readonly int? _contractId;
    private int _realCollectionId;
    private bool _isEditing;

    private List<SysInstitution> _institutions = new();
    private List<BankAccount> _accounts = new();

    // 拆分明细暂存（对齐老系统 hasReceviedList 暂存模式）：
    // 新建实收保存前没有 RealCollectionId，明细先存内存，保存主表后统一落库。
    // HasReceivedId > 0 = DB 已有行，= 0 = 本次新增行；取消时用快照回滚。
    private List<FinaHasReceived> _pendingDetails = new();
    private List<FinaHasReceived> _detailsSnapshot = new();

    // 已收信息列表
    public class HasReceivedDisplay
    {
        public int HasReceivedId { get; set; }
        public string HasReceivedNumber { get; set; }
        public string Title { get; set; }
        public decimal? Amount { get; set; }
        public string ContractName { get; set; }
        public string ProjectName { get; set; }
        public string Description { get; set; }
        public DateTime? PaymentsReceivedDate { get; set; }
        public DateTime? BeginTime { get; set; }
        public DateTime? EndTime { get; set; }

        /// <summary>对应的暂存明细对象（新增行 HasReceivedId 同为 0，删除时按引用定位）。</summary>
        public FinaHasReceived? Source { get; set; }
    }

    /// <summary>
    /// 实收编辑窗口 (匹配老系统 RealCollectionInfoWindow)
    /// </summary>
    public RealCollectionInfoWindow(FinaRealCollection? item = null, string moduleCode = "", int? contractId = null)
    {
        InitializeComponent();
        _editItem = item;
        _realCollectionId = item?.RealCollectionId ?? -1;
        _moduleCode = moduleCode;
        _contractId = contractId;

        ApplyToolbarIcons();
        LoadComboBoxData();

        if (item != null)
        {
            Title = item.Title ?? "实收编辑";
            FillFormFields(item);
            LoadHasReceived();
            filePanel.Bind(item.RealCollectionId, "/Finance/RealCollection");
        }

        ApplyPermissions();
        SetToolbarState();

        if (item == null)
        {
            ToolbarCreate_Click(this, new RoutedEventArgs());
        }
    }

    #region 工具栏图标

    /// <summary>DevExpress 26.1 内置 SVG 图标（资源路径形式，ProvideValue(null) 直接可用）。</summary>
    private static ImageSource LoadIcon(string resourcePath)
        => new DXImageExtension(resourcePath).ProvideValue(null) as ImageSource
           ?? throw new InvalidOperationException($"内置 SVG 图标不存在：{resourcePath}");

    /// <summary>工具栏按钮图标（XAF 标准动作图标集，16x16 与 24-26px 按钮高度匹配）。</summary>
    private void ApplyToolbarIcons()
    {
        BtnToolbarCreate.Glyph = LoadIcon("svgimages/xaf/action_new.svg");
        BtnToolbarModify.Glyph = LoadIcon("svgimages/xaf/action_edit.svg");
        BtnToolbarDelete.Glyph = LoadIcon("svgimages/xaf/action_delete.svg");
        BtnToolbarSave.Glyph = LoadIcon("svgimages/xaf/action_save.svg");
        BtnToolbarCancel.Glyph = LoadIcon("svgimages/xaf/action_cancel.svg");
        BtnInsertDetail.Glyph = LoadIcon("svgimages/scheduling/splitappointment.svg");

        // 已收信息行内按钮（CellTemplate 用 DynamicResource 引用）
        Resources["HasReceivedEditIcon"] = LoadIcon("svgimages/xaf/action_edit.svg");
        Resources["HasReceivedDeleteIcon"] = LoadIcon("svgimages/xaf/action_delete.svg");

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
        bool canCreate = string.IsNullOrEmpty(_moduleCode) || Session.CanCreate(permCode);
        bool canModify = string.IsNullOrEmpty(_moduleCode) || Session.CanModify(permCode);
        bool canDelete = string.IsNullOrEmpty(_moduleCode) || Session.CanDelete(permCode);

        BtnToolbarCreate.Tag = canCreate;
        BtnToolbarModify.Tag = canModify;
        BtnToolbarDelete.Tag = canDelete;
        BtnToolbarSave.Tag = canCreate || canModify;
        BtnToolbarCancel.Tag = canCreate || canModify;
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
        _institutions = _db.SysInstitutions.OrderBy(i => i.Name).ToList();
        _accounts = _db.BankAccounts.OrderBy(a => a.AccountName).ToList();

        CmbInstitution.ItemsSource = _institutions;
        CmbInstitution.DisplayMember = "Name";
        CmbAccount.ItemsSource = _accounts;
        CmbAccount.DisplayMember = "AccountName";
    }

    private void FillFormFields(FinaRealCollection item)
    {
        TxtTitle.Text = item.Title;
        TxtAmount.Text = item.Amount?.ToString("F2");
        TxtDate.DateTime = item.RealCollectionTime ?? DateTime.Now;
        TxtSerial.Text = item.SerialNumber;
        TxtDesc.Text = item.Description;

        CmbInstitution.SelectedItem = _institutions.FirstOrDefault(i => i.InstitutionId == item.InstitutionId);
        CmbAccount.SelectedItem = _accounts.FirstOrDefault(a => a.AccountId == item.AccountId);
    }

    private void LoadHasReceived()
    {
        if (_realCollectionId <= 0) return;

        // 克隆为非跟踪副本进暂存列表，保存时按 HasReceivedId 与 DB 做 diff
        var entities = _db.FinaHasReceiveds
            .Where(h => h.RealCollectionId == _realCollectionId)
            .OrderBy(h => h.CreateTime)
            .ToList();
        _pendingDetails = entities.Select(CloneDetail).ToList();

        RefreshDetailsGrid();
    }

    /// <summary>把暂存明细投影到已收信息网格（合同/项目名即时查库显示）。</summary>
    private void RefreshDetailsGrid()
    {
        var contracts = _db.ContractBaseInfos.ToDictionary(c => c.ContractId, c => c.Name ?? "");
        var projects = _db.ProjBaseInfos.ToDictionary(p => p.ProjectId, p => p.Name ?? "");

        hasReceivedGrid.ItemsSource = _pendingDetails.Select(h => new HasReceivedDisplay
        {
            HasReceivedId = h.HasReceivedId,
            HasReceivedNumber = h.HasReceivedNumber ?? "",
            Title = h.Title,
            Amount = h.Amount,
            ContractName = h.ContractId is int cid ? contracts.GetValueOrDefault(cid, "") : "",
            ProjectName = h.ProjectId is int pid ? projects.GetValueOrDefault(pid, "") : "",
            Description = h.Description,
            PaymentsReceivedDate = h.PaymentsReceivedDate,
            BeginTime = h.BeginTime,
            EndTime = h.EndTime,
            Source = h
        }).ToList();
    }

    private static FinaHasReceived CloneDetail(FinaHasReceived h) => new()
    {
        HasReceivedId = h.HasReceivedId,
        HasReceivedNumber = h.HasReceivedNumber,
        RealCollectionId = h.RealCollectionId,
        Title = h.Title,
        ContractId = h.ContractId,
        ProjectId = h.ProjectId,
        Amount = h.Amount,
        BalanceAmount = h.BalanceAmount,
        PaymentsReceivedDate = h.PaymentsReceivedDate,
        BeginTime = h.BeginTime,
        EndTime = h.EndTime,
        Description = h.Description,
        CreateTime = h.CreateTime,
        CreateUserId = h.CreateUserId
    };

    #endregion

    #region 工具栏事件

    private void ToolbarCreate_Click(object sender, RoutedEventArgs e)
    {
        _realCollectionId = -1;
        ClearFormFields();
        _pendingDetails = new List<FinaHasReceived>();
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

        var result = MessageBox.Show($"确定要删除实收「{_editItem.Title}」吗？",
            "确认删除", MessageBoxButton.OKCancel, MessageBoxImage.Question);
        if (result != MessageBoxResult.OK) return;

        var entity = _db.FinaRealCollections.Find(_editItem.RealCollectionId);
        if (entity != null)
        {
            _db.FinaRealCollections.Remove(entity);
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
            MessageBox.Show("实收内容不能为空", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        // 保存兜底校验（双重校验第二道）：拆分明细合计必须等于实收金额
        if (!decimal.TryParse(TxtAmount.Text, out var totalAmount))
        {
            MessageBox.Show("请先填写正确的实收金额", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        var entries = _pendingDetails.Select(h =>
            new RealCollectionSplitService.SplitEntry(
                h.ContractId, h.ProjectId, h.Amount, h.HasReceivedId,
                h.BeginTime, h.EndTime)).ToList();
        var error = RealCollectionSplitService.ValidateEntries(entries, totalAmount);
        if (error != null)
        {
            MessageBox.Show(error, "拆分错误", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        // 财务服务项目：明细开始/结束时间必填（兜底校验，拆分对话框已做第一道）
        var projectIds = _pendingDetails
            .Where(h => h.ProjectId != null)
            .Select(h => h.ProjectId!.Value)
            .Distinct()
            .ToList();
        var serviceTypes = _db.ProjBaseInfos
            .Where(p => projectIds.Contains(p.ProjectId))
            .ToDictionary(p => p.ProjectId, p => p.ServiceTypeId);
        var periodError = RealCollectionSplitService.ValidateFinancialPeriods(entries, serviceTypes);
        if (periodError != null)
        {
            MessageBox.Show(periodError, "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (_editItem != null)
        {
            var p = _db.FinaRealCollections.Find(_editItem.RealCollectionId);
            if (p != null)
            {
                ApplyFormToEntity(p);
                _db.SaveChanges();
            }
        }
        else
        {
            var newCollection = new FinaRealCollection
            {
                CreateTime = DateTime.Now,
                CreateUserId = Session.CurrentUser?.UserId,
                RelationId = Guid.NewGuid().ToString()
            };
            ApplyFormToEntity(newCollection);
            _db.FinaRealCollections.Add(newCollection);
            _db.SaveChanges();
            _realCollectionId = newCollection.RealCollectionId;
            filePanel.Bind(newCollection.RealCollectionId, "/Finance/RealCollection");
        }

        // 暂存明细统一落库（新增插入 / 变更更新 / 缺失删除）
        RealCollectionSplitService.ApplyPendingDetails(_db, _realCollectionId,
            _pendingDetails, TxtDate.DateTime, Session.CurrentUser?.UserId ?? 0);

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
            _pendingDetails = new List<FinaHasReceived>();
            RefreshDetailsGrid();
        }

        SetToolbarState();
    }

    private void ApplyFormToEntity(FinaRealCollection c)
    {
        c.Title = TxtTitle.Text;
        c.Amount = decimal.TryParse(TxtAmount.Text, out var a) ? a : 0;
        c.RealCollectionTime = TxtDate.DateTime;
        c.SerialNumber = TxtSerial.Text;
        c.Description = TxtDesc.Text;
        c.InstitutionId = (CmbInstitution.SelectedItem as SysInstitution)?.InstitutionId;
        c.AccountId = (CmbAccount.SelectedItem as BankAccount)?.AccountId;
    }

    private void SetFormEnabled(bool enabled)
    {
        TxtTitle.IsEnabled = enabled;
        TxtAmount.IsEnabled = enabled;
        TxtDate.IsEnabled = enabled;
        TxtSerial.IsEnabled = enabled;
        TxtDesc.IsEnabled = enabled;
        CmbInstitution.IsEnabled = enabled;
        CmbAccount.IsEnabled = enabled;
    }

    private void ClearFormFields()
    {
        TxtTitle.Text = "";
        TxtAmount.Text = "";
        TxtDate.DateTime = DateTime.Now;
        TxtSerial.Text = "";
        TxtDesc.Text = "";
        CmbInstitution.SelectedItem = null;
        CmbAccount.SelectedItem = null;
    }

    #endregion

    #region 已收信息操作

    /// <summary>从行内按钮反查所属行（CellTemplate 的 DataContext 是 DXGrid 包装对象，不能直接转行）。</summary>
    private HasReceivedDisplay? RowFromButton(object sender)
    {
        if (sender is not DependencyObject element) return null;
        var view = hasReceivedGrid.View as DevExpress.Xpf.Grid.TableView;
        if (view == null) return null;
        var handle = view.GetRowHandleByTreeElement(element);
        return hasReceivedGrid.GetRow(handle) as HasReceivedDisplay;
    }

    /// <summary>
    /// 直测缝（public：本仓没有 InternalsVisibleTo）。「插入」弹的是模态拆分对话框，
    /// 本机无合成输入，端到端直测改为：真实驱动拆分对话框拿到 Result 后，经本方法注入
    /// ——与 InsertDetail_Click 确定分支完全相同的路径（覆盖暂存列表 + 刷新网格）。
    /// </summary>
    public void ApplySplitResultForTest(List<FinaHasReceived> result)
    {
        _pendingDetails = result;
        RefreshDetailsGrid();
    }

    /// <summary>「插入」：打开收款拆分对话框，把实收金额分配到合同/项目（预载当前明细）。</summary>
    private void InsertDetail_Click(object sender, RoutedEventArgs e)
    {
        if (!_isEditing) return;

        if (!decimal.TryParse(TxtAmount.Text, out var totalAmount) || totalAmount <= 0)
        {
            MessageBox.Show("请先填写正确的实收金额，再进行拆分", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var window = new HasReceivedSplitWindow(totalAmount, _pendingDetails, _realCollectionId, _contractId) { Owner = this };
        if (window.ShowDialog() == true)
        {
            _pendingDetails = window.Result;
            RefreshDetailsGrid();
        }
    }

    private void EditHasReceived_Click(object sender, RoutedEventArgs e)
    {
        // 行级编辑统一走拆分对话框（可在其中改行/删行/加行）
        InsertDetail_Click(sender, e);
    }

    private void DeleteHasReceived_Click(object sender, RoutedEventArgs e)
    {
        if (!_isEditing) return;
        var row = RowFromButton(sender);
        if (row == null)
        {
            MessageBox.Show("未能定位到所选明细行，请重试", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var result = MessageBox.Show($"确定要删除已收信息「{row.Title}」吗？",
            "确认删除", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (result != MessageBoxResult.Yes) return;

        _pendingDetails.Remove(row.Source);
        RefreshDetailsGrid();
    }

    #endregion
}
