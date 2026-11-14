using DevExpress.Xpf.Core;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Services;
using QQCPA.Views.ProjectManagement;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace QQCPA.Views.FinanceManagement;

/// <summary>
/// 发票冲销窗口：选择项目 → 该项目合同下可冲销（251/正数/无在途冲销）的发票，
/// 填写冲销事由/原因/金额与红字发票信息，保存即建台账行并立即发起冲销流程。
/// 结构照抄 <see cref="InvoiceWindow"/>：工具栏、权限闸门、流程进度与启动/流转按钮。
/// </summary>
public partial class InvoiceReversalWindow : DXWindow
{
    private readonly SageLightDbContext _db = new();
    private FinaInvoiceReversal? _editItem;
    private readonly string _moduleCode;
    private bool _isEditing;

    // 下拉数据源
    private List<SysDictionary> _statuses = new();
    private List<RealCollectionSplitService.ProjectOption> _projectOptions = new();
    private List<FinaInvoice> _invoices = new();

    private int _selectedContractId;

    public InvoiceReversalWindow(FinaInvoiceReversal? item = null, string moduleCode = "")
    {
        InitializeComponent();
        _editItem = item;
        _moduleCode = moduleCode;
        Title = item == null ? "发票冲销" : "发票冲销 - " + item.Title;

        LoadComboBoxData();

        if (item != null)
            FillFormFields(item);

        ApplyPermissions();
        SetToolbarState();

        if (item == null)
            ToolbarCreate_Click(this, new RoutedEventArgs());

        RefreshFlowState();
    }

    #region 权限控制
    private void ApplyPermissions()
    {
        // 004005 本身是 Sys_Module 权限节点（与发票子模块 004003001 不同，
        // 冲销没有独立的 004005001 菜单节点），因此直接用传入的模块编码闸门。
        string permCode = string.IsNullOrEmpty(_moduleCode) ? "004005" : _moduleCode;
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

    #region 工具栏状态管理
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
    }
    #endregion

    #region 数据加载
    private void LoadComboBoxData()
    {
        _statuses = InvoiceStatusService.Load(_db);
        _projectOptions = RealCollectionSplitService.GetProjectOptions(_db);

        CmbProject.ItemsSource = _projectOptions;
    }

    private void FillFormFields(FinaInvoiceReversal item)
    {
        _selectedContractId = item.ContractId ?? 0;

        if (item.ContractId is int contractId && contractId > 0)
        {
            var option = _projectOptions.FirstOrDefault(p => p.ContractId == contractId);
            if (option != null) CmbProject.EditValue = option.ProjectId;
        }

        // 编辑已有冲销单时，原发票可能因本单在途冲销被服务排除，需补回当前所选发票。
        LoadReversibleInvoices(_selectedContractId, item.OriginalInvoiceId);
        CmbInvoice.EditValue = item.OriginalInvoiceId;

        TxtAmount.Text = item.Amount.ToString("F2");
        TxtTitle.Text = item.Title;
        TxtReason.Text = item.Reason;
        TxtRedInvoiceNumber.Text = item.RedInvoiceNumber;
        DatRedInvoiceDate.EditValue = item.RedInvoiceDate;
        TxtStatus.Text = StatusName(item.Status);
    }

    /// <summary>
    /// 装载合同下可冲销发票；<paramref name="includeInvoiceId"/> 用于编辑态回显当前原发票
    /// （即使它已被本冲销单的在途记录排除）。
    /// </summary>
    private void LoadReversibleInvoices(int contractId, int? includeInvoiceId)
    {
        var list = contractId > 0
            ? InvoiceReversalService.ListReversibleInvoices(_db, contractId)
            : new List<FinaInvoice>();

        if (includeInvoiceId is int invoiceId && list.All(i => i.InvoiceId != invoiceId))
        {
            var current = _db.FinaInvoices.AsNoTracking()
                .FirstOrDefault(i => i.InvoiceId == invoiceId);
            if (current != null) list.Insert(0, current);
        }

        _invoices = list;
        CmbInvoice.ItemsSource = _invoices;

        if (CmbInvoice.EditValue is int selectedId
            && _invoices.All(i => i.InvoiceId != selectedId))
        {
            CmbInvoice.EditValue = null;
        }
    }

    private string StatusName(short status)
        => _statuses.FirstOrDefault(d => d.DictionaryId == status)?.Name ?? status.ToString();

    private FinaInvoice? SelectedInvoice
        => _invoices.FirstOrDefault(i => i.InvoiceId == (CmbInvoice.EditValue as int?));

    private void CmbProject_EditValueChanged(object sender, DevExpress.Xpf.Editors.EditValueChangedEventArgs e)
    {
        var option = _projectOptions.FirstOrDefault(p => p.ProjectId == (CmbProject.EditValue as int?));
        _selectedContractId = option?.ContractId ?? 0;

        LoadReversibleInvoices(_selectedContractId, includeInvoiceId: null);
        CmbInvoice.EditValue = null;
        TxtAmount.Text = "";
    }

    private void CmbInvoice_EditValueChanged(object sender, DevExpress.Xpf.Editors.EditValueChangedEventArgs e)
    {
        var invoice = SelectedInvoice;
        if (invoice == null)
        {
            TxtAmount.Text = "";
            return;
        }

        // 冲销金额始终为正数；红字发票在流程完成时按该金额生成负数。
        TxtAmount.Text = Math.Abs(invoice.Amount ?? 0m).ToString("F2");
    }
    #endregion

    #region 工具栏事件
    private void ToolbarCreate_Click(object sender, RoutedEventArgs e)
    {
        // 新增进入空白单据：清掉当前编辑对象，避免在已有冲销单上点“新增”后
        // 保存把改动的表单写回原记录。
        _editItem = null;
        ClearFormFields();
        SetFormEnabled(true);
        _isEditing = true;
        SetToolbarState();
    }

    private void ToolbarModify_Click(object sender, RoutedEventArgs e)
    {
        if (_editItem == null) return;
        SetFormEnabled(true);
        _isEditing = true;
        SetToolbarState();
    }

    private void ToolbarDelete_Click(object sender, RoutedEventArgs e)
    {
        if (_editItem == null) return;

        var result = MessageBox.Show(
            $"确定要删除冲销单「{_editItem.Title}」吗？",
            "确认删除", MessageBoxButton.OKCancel, MessageBoxImage.Question);
        if (result != MessageBoxResult.OK) return;

        var entity = _db.FinaInvoiceReversals.Find(_editItem.ReversalId);
        if (entity != null)
        {
            _db.FinaInvoiceReversals.Remove(entity);
            _db.SaveChanges();
        }

        MessageBox.Show("删除成功", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
        DialogResult = true;
        Close();
    }

    private void ToolbarSave_Click(object sender, RoutedEventArgs e)
    {
        // 1. 必填与金额校验
        if (CmbProject.EditValue is not int)
        {
            MessageBox.Show("项目不能为空", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (CmbInvoice.EditValue is not int invoiceId)
        {
            MessageBox.Show("发票不能为空", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (string.IsNullOrWhiteSpace(TxtTitle.Text))
        {
            MessageBox.Show("冲销事由不能为空", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (string.IsNullOrWhiteSpace(TxtReason.Text))
        {
            MessageBox.Show("冲销原因不能为空", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (!decimal.TryParse(TxtAmount.Text, out var amount) || amount <= 0)
        {
            MessageBox.Show("冲销金额必须大于 0", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        // 2. 冲销入口校验（编辑态排除本单自身）
        var error = InvoiceReversalService.ValidateReversal(_db, invoiceId, _editItem?.ReversalId);
        if (error != null)
        {
            MessageBox.Show(error, "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var isNew = _editItem == null || _editItem.ReversalId == 0;

        if (!isNew)
        {
            var entity = _db.FinaInvoiceReversals.Find(_editItem!.ReversalId);
            if (entity != null)
            {
                ApplyFormToEntity(entity);
                _db.SaveChanges();
                _editItem = entity;
            }
        }
        else
        {
            var reversal = new FinaInvoiceReversal
            {
                Status = InvoiceStatusService.Apply,
                TransationGuid = Guid.NewGuid().ToString().ToUpperInvariant(),
                CreateTime = DateTime.Now,
                CreateUserId = Session.CurrentUser?.UserId
            };
            ApplyFormToEntity(reversal);
            _db.FinaInvoiceReversals.Add(reversal);
            _db.SaveChanges();
            _editItem = reversal;
        }

        _isEditing = false;
        SetFormEnabled(false);
        SetToolbarState();
        TxtStatus.Text = StatusName(_editItem.Status);

        MessageBox.Show("保存成功", "提示", MessageBoxButton.OK, MessageBoxImage.Information);

        // 新增保存后立即发起冲销流程；若在流程窗口取消，窗口内仍留“启动流程”按钮可重试。
        RefreshFlowState();
        if (isNew && _editItem?.Status == InvoiceStatusService.Apply)
            StartReversalFlow();
    }

    private void ToolbarCancel_Click(object sender, RoutedEventArgs e)
    {
        _isEditing = false;
        SetFormEnabled(false);
        if (_editItem != null) FillFormFields(_editItem);
        else ClearFormFields();
        SetToolbarState();
    }
    #endregion

    #region 冲销流程

    private void BtnStartFlow_Click(object sender, RoutedEventArgs e) => StartReversalFlow();

    private void BtnGotoFlow_Click(object sender, RoutedEventArgs e)
    {
        if (_editItem == null || !HasFlowHistory()) return;
        OpenFlowWindow(isStart: false);
    }

    private bool HasFlowHistory()
        => _editItem != null
           && FlowHistoryService.Load(_db, _editItem.TransationGuid).Count > 0;

    private void StartReversalFlow()
    {
        if (_editItem == null || HasFlowHistory()) return;
        OpenFlowWindow(isStart: true);
    }

    private void OpenFlowWindow(bool isStart)
    {
        if (_editItem == null) return;

        var win = new FlowWindow(
            WorkflowConfigService.ReversalFormTypeModuleId,
            isStart,
            _editItem.TransationGuid,
            serviceTypeId: null,
            businessName: "发票冲销")
        {
            Owner = this
        };
        win.ShowDialog();

        if (win.IsSuccessStart || win.IsSuccessGoto || win.IsSuccessBack)
            ReloadFromDb();

        RefreshFlowState();
    }

    /// <summary>流程窗口用独立 DbContext 改过状态；这里清掉跟踪并重新取一行。</summary>
    private void ReloadFromDb()
    {
        if (_editItem == null) return;

        var reversalId = _editItem.ReversalId;
        _db.ChangeTracker.Clear();

        var fresh = _db.FinaInvoiceReversals.AsNoTracking()
            .FirstOrDefault(r => r.ReversalId == reversalId);
        if (fresh == null) return;

        _editItem = fresh;
        Title = "发票冲销 - " + fresh.Title;
        FillFormFields(fresh);
    }

    /// <summary>刷新流程进度条与启动/流转按钮。</summary>
    private void RefreshFlowState()
    {
        if (_editItem == null || _editItem.ReversalId == 0)
        {
            ReversalFlowProgress.ItemsSource = null;
            ReversalFlowProgress.Visibility = Visibility.Collapsed;
            BtnStartFlow.Visibility = Visibility.Collapsed;
            BtnGotoFlow.Visibility = Visibility.Collapsed;
            return;
        }

        var history = FlowHistoryService.Load(_db, _editItem.TransationGuid);

        if (history.Count == 0)
        {
            ReversalFlowProgress.ItemsSource = null;
            ReversalFlowProgress.Visibility = Visibility.Collapsed;
        }
        else
        {
            var flowId = history.First().FlowId;
            var templateNodes = flowId == null
                ? new List<FlowNode>()
                : _db.FlowNodes.AsNoTracking()
                    .Where(n => n.FlowId == flowId.Value).ToList();

            ReversalFlowProgress.ItemsSource = FlowProgressBuilder.Build(history, templateNodes);
            ReversalFlowProgress.Visibility = Visibility.Visible;
        }

        UpdateFlowButtons(history);
    }

    private void UpdateFlowButtons(IReadOnlyList<FlowDealTransation> history)
    {
        var userId = Session.CurrentUser?.UserId;
        var current = history.FirstOrDefault(t => t.IsCurrentDeal);

        var isHandler = current != null && userId.HasValue && (
            string.IsNullOrWhiteSpace(current.ToDoUser)
            || ("," + current.ToDoUser + ",").Contains("," + userId.Value + ","));

        var canStart = history.Count == 0
            && _editItem != null
            && _editItem.Status == InvoiceStatusService.Apply
            && _editItem.CreateUserId == userId;

        var canGoto = current != null
            && (isHandler || Session.CurrentUser?.LoginName == "admin");

        BtnStartFlow.Visibility = canStart ? Visibility.Visible : Visibility.Collapsed;
        BtnGotoFlow.Visibility = canGoto ? Visibility.Visible : Visibility.Collapsed;
    }

    #endregion

    private void ApplyFormToEntity(FinaInvoiceReversal reversal)
    {
        reversal.Title = (TxtTitle.Text ?? "").Trim();
        reversal.OriginalInvoiceId = CmbInvoice.EditValue as int? ?? 0;
        reversal.ContractId = _selectedContractId > 0 ? _selectedContractId : null;
        reversal.Amount = decimal.TryParse(TxtAmount.Text, out var amount) ? amount : 0m;
        reversal.Reason = (TxtReason.Text ?? "").Trim();
        reversal.RedInvoiceNumber = TxtRedInvoiceNumber.Text;
        reversal.RedInvoiceDate = DatRedInvoiceDate.EditValue is DateTime redDate ? redDate : null;
    }

    private void SetFormEnabled(bool enabled)
    {
        CmbProject.IsEnabled = enabled;
        CmbInvoice.IsEnabled = enabled;
        TxtAmount.IsEnabled = enabled;
        TxtTitle.IsEnabled = enabled;
        TxtReason.IsEnabled = enabled;
        TxtRedInvoiceNumber.IsEnabled = enabled;
        DatRedInvoiceDate.IsEnabled = enabled;
    }

    private void ClearFormFields()
    {
        TxtTitle.Text = "";
        TxtReason.Text = "";
        TxtAmount.Text = "";
        TxtRedInvoiceNumber.Text = "";
        DatRedInvoiceDate.EditValue = null;
        CmbProject.EditValue = null;
        CmbInvoice.EditValue = null;
        CmbInvoice.ItemsSource = null;
        _invoices = new List<FinaInvoice>();
        _selectedContractId = 0;
        TxtStatus.Text = "";
    }
}
