using DevExpress.Xpf.Core;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Services;
using QQCPA.Views.CustomerManagement;
using QQCPA.Views.ProjectManagement;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace QQCPA.Views.FinanceManagement;

public partial class InvoiceWindow : DXWindow
{
    private readonly SageLightDbContext _db = new();
    private FinaInvoice? _editItem;
    private readonly string _moduleCode;
    private bool _isEditing;

    // ComboBox 数据源
    private List<SysDictionary> _types = new();
    private List<SysDictionary> _statuses = new();
    private List<CustOrganization> _customers = new();
    private List<ContractBaseInfo> _contracts = new();
    private List<RealCollectionSplitService.ProjectOption> _projectOptions = new();
    private List<SysUser> _users = new();
    private List<SysInstitution> _institutions = new();

    // 弹窗选择值
    private int _selectedContractId;
    private string _selectedContractName = "";
    private int _selectedCustomerId;
    private string _selectedCustomerName = "";

    public InvoiceWindow(FinaInvoice? item = null, string moduleCode = "")
    {
        InitializeComponent();
        _editItem = item;
        _moduleCode = moduleCode;

        LoadComboBoxData();

        if (item != null)
        {
            Title = item.Title ?? "发票编辑";
            FillFormFields(item);
            // 已有发票：绑定附件面板
            filePanel.Bind(item.InvoiceId, "/Finance/Invoice");
        }

        ApplyPermissions();
        SetToolbarState();

        if (item == null)
            ToolbarCreate_Click(this, new RoutedEventArgs());

        RefreshFlowState();
    }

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
        _types = _db.SysDictionaries.Where(d => d.TableName == "Fina_Invoice" && d.Type == "InvoiceType").OrderBy(d => d.Sort).ToList();
        _statuses = InvoiceStatusService.Load(_db);
        _customers = _db.CustOrganizations.OrderBy(c => c.Name).ToList();
        _contracts = _db.ContractBaseInfos.OrderByDescending(c => c.SignDate).ToList();
        _projectOptions = RealCollectionSplitService.GetProjectOptions(_db);
        _users = _db.SysUsers.OrderBy(u => u.Name).ToList();
        _institutions = _db.SysInstitutions.OrderBy(i => i.Name).ToList();

        CmbProject.ItemsSource = _projectOptions;
        CmbType.ItemsSource = _types; CmbType.DisplayMember = "Name";
        CmbStatus.ItemsSource = _statuses; CmbStatus.DisplayMember = "Name";
        CmbInvoicingUser.ItemsSource = _users; CmbInvoicingUser.DisplayMember = "Name";
        CmbInstitution.ItemsSource = _institutions; CmbInstitution.DisplayMember = "Name";
    }

    private void FillFormFields(FinaInvoice item)
    {
        TxtTitle.Text = item.Title;
        TxtAmount.Text = item.Amount?.ToString("F2");
        TxtInvoiceCode.Text = item.InvoiceCode;
        TxtInvoiceNumber.Text = item.InvoiceNumber;
        TxtDescription.Text = item.Description;
        TxtCompanyName.Text = item.CompanyName;
        TxtPhone.Text = item.PhoneNumber;
        TxtAddress.Text = item.Address;
        TxtPayTaxes.Text = item.PayTaxesNumber;
        TxtOpenBank.Text = item.OpenBank;
        TxtBankNumber.Text = item.BankNumber;
        TxtAccountNumber.Text = item.AccountNumber;
        DatInvoiceDate.DateTime = item.InvoiceDate ?? DateTime.Now;

        CmbType.SelectedItem = _types.FirstOrDefault(d => d.DictionaryId == item.Type);
        CmbStatus.SelectedItem = _statuses.FirstOrDefault(d => d.DictionaryId == item.Status);
        CmbInvoicingUser.EditValue = item.InvoicingUser;
        CmbInstitution.SelectedItem = _institutions.FirstOrDefault(i => i.InstitutionId == item.InstitutionId);

        // 合同 (TextBox)
        _selectedContractId = item.ContractId ?? 0;
        _selectedContractName = _contracts.FirstOrDefault(c => c.ContractId == item.ContractId)?.Name ?? "";
        TxtContractName.Text = _selectedContractName;

        // 付款单位 (TextBox)
        _selectedCustomerId = item.CustomerId;
        _selectedCustomerName = _customers.FirstOrDefault(c => c.CustId == item.CustomerId)?.Name ?? "";
        TxtCustomerName.Text = _selectedCustomerName;
    }
    #endregion

    #region 工具栏事件
    private void ToolbarCreate_Click(object sender, RoutedEventArgs e)
    { ClearFormFields(); SetFormEnabled(true); _isEditing = true; SetToolbarState(); }
    private void ToolbarModify_Click(object sender, RoutedEventArgs e)
    { if (_editItem == null) return; SetFormEnabled(true); _isEditing = true; SetToolbarState(); }
    private void ToolbarDelete_Click(object sender, RoutedEventArgs e)
    {
        if (_editItem == null) return;
        var result = MessageBox.Show($"确定要删除发票「{_editItem.Title}」吗？", "确认删除", MessageBoxButton.OKCancel, MessageBoxImage.Question);
        if (result != MessageBoxResult.OK) return;
        var entity = _db.FinaInvoices.Find(_editItem.InvoiceId);
        if (entity != null) { _db.FinaInvoices.Remove(entity); _db.SaveChanges(); }
        MessageBox.Show("删除成功", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
        DialogResult = true; Close();
    }

    private void ToolbarSave_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(TxtTitle.Text))
        { MessageBox.Show("发票项目不能为空", "提示", MessageBoxButton.OK, MessageBoxImage.Warning); return; }

        // 已选项目时，开票金额不得超过该项目应收金额合计
        var projectId = CmbProject.EditValue as int?;
        var invoiceAmount = decimal.TryParse(TxtAmount.Text, out var amt) ? amt : 0m;
        var amountError = ContractFinanceService.ValidateInvoiceAmount(_db, projectId, invoiceAmount);
        if (amountError != null)
        { MessageBox.Show(amountError, "提示", MessageBoxButton.OK, MessageBoxImage.Warning); return; }

        var isNew = _editItem == null || _editItem.InvoiceId == 0;

        if (!isNew)
        {
            var iv = _db.FinaInvoices.Find(_editItem!.InvoiceId);
            if (iv != null) { ApplyFormToEntity(iv); _db.SaveChanges(); _editItem = iv; }
        }
        else
        {
            var n = new FinaInvoice
            {
                CreateTime = DateTime.Now,
                CreateUserId = Session.CurrentUser?.UserId,
                Status = InvoiceStatusService.Apply,
                TransationGuid = Guid.NewGuid().ToString().ToUpperInvariant()
            };
            ApplyFormToEntity(n);
            _db.FinaInvoices.Add(n);
            _db.SaveChanges();
            _editItem = n;
            filePanel.Bind(n.InvoiceId, "/Finance/Invoice");
        }

        _isEditing = false; SetFormEnabled(false); SetToolbarState();
        MessageBox.Show("保存成功", "提示", MessageBoxButton.OK, MessageBoxImage.Information);

        // 窗口保持打开：新增发票保存后立即关联启动发票流程；
        // 用户若在流程窗口取消，窗口内仍保留“启动流程”按钮可重试。
        RefreshFlowState();
        if (isNew && _editItem?.Status == InvoiceStatusService.Apply)
            StartInvoiceFlow();
    }

    private void ToolbarCancel_Click(object sender, RoutedEventArgs e)
    { _isEditing = false; SetFormEnabled(false); if (_editItem != null) FillFormFields(_editItem); else ClearFormFields(); SetToolbarState(); }

    #region 发票流程

    /// <summary>启动发票流程：发票创建人、状态为“发票申请”且尚无流程记录时才可见。</summary>
    private void BtnStartFlow_Click(object sender, RoutedEventArgs e) => StartInvoiceFlow();

    /// <summary>流转/退回：打开流程窗口，由当前处理人推进或退回上一个节点。</summary>
    private void BtnGotoFlow_Click(object sender, RoutedEventArgs e)
    {
        if (_editItem == null || !HasFlowHistory()) return;
        OpenFlowWindow(isStart: false);
    }

    private bool HasFlowHistory()
        => _editItem != null
           && FlowHistoryService.Load(_db, _editItem.TransationGuid).Count > 0;

    private void StartInvoiceFlow()
    {
        if (_editItem == null || HasFlowHistory()) return;
        OpenFlowWindow(isStart: true);
    }

    private void OpenFlowWindow(bool isStart)
    {
        if (_editItem == null) return;

        var win = new FlowWindow(
            WorkflowConfigService.InvoiceModuleId,
            isStart,
            _editItem.TransationGuid,
            serviceTypeId: null,
            businessName: "发票")
        {
            Owner = this
        };
        win.ShowDialog();

        if (win.IsSuccessStart || win.IsSuccessGoto || win.IsSuccessBack)
            ReloadInvoiceFromDb();

        RefreshFlowState();
    }

    /// <summary>流程窗口用独立 DbContext 改过状态；这里清掉跟踪并重新取一行。</summary>
    private void ReloadInvoiceFromDb()
    {
        if (_editItem == null) return;

        var invoiceId = _editItem.InvoiceId;
        _db.ChangeTracker.Clear();

        var fresh = _db.FinaInvoices.AsNoTracking()
            .FirstOrDefault(i => i.InvoiceId == invoiceId);
        if (fresh == null) return;

        _editItem = fresh;
        Title = fresh.Title ?? "发票编辑";
        FillFormFields(fresh);
        filePanel.Bind(fresh.InvoiceId, "/Finance/Invoice");
    }

    /// <summary>刷新流程进度条与启动/流转按钮。</summary>
    private void RefreshFlowState()
    {
        if (_editItem == null || _editItem.InvoiceId == 0)
        {
            InvoiceFlowProgress.ItemsSource = null;
            InvoiceFlowProgress.Visibility = Visibility.Collapsed;
            BtnStartFlow.Visibility = Visibility.Collapsed;
            BtnGotoFlow.Visibility = Visibility.Collapsed;
            return;
        }

        var history = FlowHistoryService.Load(_db, _editItem.TransationGuid);

        if (history.Count == 0)
        {
            InvoiceFlowProgress.ItemsSource = null;
            InvoiceFlowProgress.Visibility = Visibility.Collapsed;
        }
        else
        {
            var flowId = history.First().FlowId;
            var templateNodes = flowId == null
                ? new List<FlowNode>()
                : _db.FlowNodes.AsNoTracking()
                    .Where(n => n.FlowId == flowId.Value).ToList();

            InvoiceFlowProgress.ItemsSource = FlowProgressBuilder.Build(history, templateNodes);
            InvoiceFlowProgress.Visibility = Visibility.Visible;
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

    private void ApplyFormToEntity(FinaInvoice iv)
    {
        iv.Title = TxtTitle.Text;
        iv.Amount = decimal.TryParse(TxtAmount.Text, out var a) ? a : 0;
        iv.InvoiceCode = TxtInvoiceCode.Text; iv.InvoiceNumber = TxtInvoiceNumber.Text;
        iv.Description = TxtDescription.Text; iv.CompanyName = TxtCompanyName.Text;
        iv.PhoneNumber = TxtPhone.Text; iv.Address = TxtAddress.Text;
        iv.PayTaxesNumber = TxtPayTaxes.Text; iv.OpenBank = TxtOpenBank.Text;
        iv.BankNumber = TxtBankNumber.Text; iv.AccountNumber = TxtAccountNumber.Text;
        iv.InvoiceDate = DatInvoiceDate.DateTime;
        iv.Type = (short?)(CmbType.SelectedItem as SysDictionary)?.DictionaryId;
        iv.Status = (short)((CmbStatus.SelectedItem as SysDictionary)?.DictionaryId
                            ?? InvoiceStatusService.Apply);
        iv.CustomerId = _selectedCustomerId;
        iv.ContractId = _selectedContractId > 0 ? _selectedContractId : null;
        iv.InvoicingUser = CmbInvoicingUser.EditValue as int?;
        iv.InstitutionId = (CmbInstitution.SelectedItem as SysInstitution)?.InstitutionId;
    }

    private void SetFormEnabled(bool enabled)
    {
        TxtTitle.IsEnabled = enabled; TxtAmount.IsEnabled = enabled;
        TxtInvoiceCode.IsEnabled = enabled; TxtInvoiceNumber.IsEnabled = enabled;
        TxtDescription.IsEnabled = enabled; TxtCompanyName.IsEnabled = enabled;
        TxtPhone.IsEnabled = enabled; TxtAddress.IsEnabled = enabled;
        TxtPayTaxes.IsEnabled = enabled; TxtOpenBank.IsEnabled = enabled;
        TxtBankNumber.IsEnabled = enabled; TxtAccountNumber.IsEnabled = enabled;
        DatInvoiceDate.IsEnabled = enabled;
        CmbType.IsEnabled = enabled; CmbStatus.IsEnabled = enabled;
        CmbInvoicingUser.IsEnabled = enabled; CmbInstitution.IsEnabled = enabled;
        CmbProject.IsEnabled = enabled; TxtContractName.IsEnabled = enabled;
        BtnSelectCustomer.IsEnabled = enabled;
    }

    private void ClearFormFields()
    {
        TxtTitle.Text = ""; TxtAmount.Text = ""; TxtInvoiceCode.Text = ""; TxtInvoiceNumber.Text = "";
        TxtDescription.Text = ""; TxtCompanyName.Text = ""; TxtPhone.Text = ""; TxtAddress.Text = "";
        TxtPayTaxes.Text = ""; TxtOpenBank.Text = ""; TxtBankNumber.Text = ""; TxtAccountNumber.Text = "";
        DatInvoiceDate.DateTime = DateTime.Now;
        CmbType.SelectedItem = _types.FirstOrDefault(); CmbStatus.SelectedItem = _statuses.FirstOrDefault();
        CmbInvoicingUser.EditValue = null; CmbInstitution.SelectedItem = null;
        CmbProject.EditValue = null;
        _selectedContractId = 0; _selectedContractName = ""; TxtContractName.Text = "";
        _selectedCustomerId = 0; _selectedCustomerName = ""; TxtCustomerName.Text = "";
    }
    #endregion

    #region 项目/合同联动（项目先行，合同自动带出）

    private void CmbProject_EditValueChanged(object sender, DevExpress.Xpf.Editors.EditValueChangedEventArgs e)
    {
        var option = _projectOptions.FirstOrDefault(p => p.ProjectId == (CmbProject.EditValue as int?));
        if (option == null) return;

        _selectedContractId = option.ContractId;
        _selectedContractName = option.ContractName;
        TxtContractName.Text = option.ContractName;

        // 发票项目为空时回填项目名称，已有内容不覆盖
        if (string.IsNullOrWhiteSpace(TxtTitle.Text))
            TxtTitle.Text = option.Name;
    }

    #endregion

    #region 弹窗选择
    private void BtnSelectCustomer_Click(object sender, RoutedEventArgs e)
    {
        var items = _db.CustOrganizations.OrderBy(c => c.Name)
            .Select(c => new SelectionItem(c.CustId.ToString(), c.Name)).ToList();
        var win = new CustomerManagement.SelectionWindow("选择付款单位", items);
        if (win.ShowDialog() == true && win.SelectedItem != null)
        {
            _selectedCustomerId = int.TryParse(win.SelectedItem.Id, out var id) ? id : 0;
            _selectedCustomerName = win.SelectedItem.Name;
            TxtCustomerName.Text = _selectedCustomerName;
        }
    }
    #endregion
}
