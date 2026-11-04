using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DevExpress.Xpf.Core;
using DevExpress.Xpf.Editors;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Services;
using QQCPA.Views.CustomerManagement;

namespace QQCPA.Controls.Finance;

public partial class ReceiveableTabControl : ContractFinanceTabBase
{
    private const string ModuleId = "002002002";

    private bool _editing;
    private bool _isNew;
    private int _editId;
    private int? _projectId;
    private List<SysDictionary> _types = new();
    private bool _dictionariesLoaded;

    public ReceiveableTabControl()
    {
        InitializeComponent();
        ApplyToolbarIcons();
        ApplyPermissions();
        SetFormEnabled(false);
    }

    public override bool HasUnsavedChanges => _editing;

    public override void CancelEdit()
    {
        _editing = false;
        SetFormEnabled(false);
        ClearForm();
        SetToolbarState();
    }

    public override void Load()
    {
        if (ContractId <= 0)
        {
            gridReceiveable.ItemsSource = null;
            return;
        }

        EnsureDictionaries();
        var list = ContractFinanceService.ListReceiveables(ContractId);
        var projects = LoadProjectDisplayMap();
        var types = _types.ToDictionary(d => d.DictionaryId, d => d.Name ?? "");

        gridReceiveable.ItemsSource = list.Select(r => new ReceiveableRow
        {
            Source = r,
            ProjectDisplay = r.ProjectId is int pid && projects.TryGetValue(pid, out var pn) ? pn : "",
            ReceiveableTypeDisplay = r.ReceiveableType is short t && types.TryGetValue(t, out var tn)
                ? tn
                : r.ReceiveableType?.ToString() ?? ""
        }).ToList();

        if (!_editing) ClearForm();
        SetToolbarState();
    }

    protected override void ApplyReadOnly(bool readOnly)
    {
        if (!IsInitialized) return;
        ToolbarBorder.Visibility = readOnly ? Visibility.Collapsed : Visibility.Visible;
        EditForm.Visibility = readOnly ? Visibility.Collapsed : Visibility.Visible;
        if (readOnly) CancelEdit();
    }

    private void EnsureDictionaries()
    {
        if (_dictionariesLoaded) return;
        using var db = new SageLightDbContext();
        _types = db.SysDictionaries
            .Where(d => d.TableName == "Fina_RealCollection" && d.Type == "RealCollectionType")
            .OrderBy(d => d.Sort)
            .ToList();
        cmbType.ItemsSource = _types;
        cmbType.DisplayMember = "Name";
        _dictionariesLoaded = true;
    }

    private void ApplyPermissions()
    {
        btnCreate.Visibility = HasCreate(ModuleId) ? Visibility.Visible : Visibility.Collapsed;
        btnModify.Visibility = HasModify(ModuleId) ? Visibility.Visible : Visibility.Collapsed;
        btnDelete.Visibility = HasDelete(ModuleId) ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SetToolbarState()
    {
        var hasRow = gridReceiveable.GetFocusedRow() is ReceiveableRow;
        btnCreate.IsEnabled = !_editing;
        btnModify.IsEnabled = !_editing && hasRow;
        btnDelete.IsEnabled = !_editing && hasRow;
        btnSave.IsEnabled = _editing;
        btnCancel.IsEnabled = _editing;
    }

    private void SetFormEnabled(bool enabled)
    {
        txtTitle.IsEnabled = enabled;
        txtAmount.IsEnabled = enabled;
        btnSelectProject.IsEnabled = enabled;
        cmbType.IsEnabled = enabled;
        datBegin.IsEnabled = enabled;
        datEnd.IsEnabled = enabled;
        txtDescription.IsEnabled = enabled;
    }

    private void ClearForm()
    {
        txtTitle.Text = "";
        txtAmount.Text = "";
        cmbType.SelectedItem = null;
        datBegin.EditValue = null;
        datEnd.EditValue = null;
        txtDescription.Text = "";
        txtNumber.Text = "保存后自动生成";

        _projectId = DefaultProjectId;
        txtProjectName.Text = ProjectNameOf(_projectId);
        UpdatePeriodRequirementIndicators();
    }

    private void FillForm(ContractReceiveable source)
    {
        txtTitle.Text = source.Title ?? "";
        txtAmount.Text = source.Amount?.ToString("0.##") ?? "";
        cmbType.SelectedItem = source.ReceiveableType is short t
            ? _types.FirstOrDefault(d => d.DictionaryId == t)
            : null;
        datBegin.EditValue = source.BeginTime;
        datEnd.EditValue = source.EndTime;
        txtDescription.Text = source.Description ?? "";
        txtNumber.Text = string.IsNullOrWhiteSpace(source.ReceiveableNumber)
            ? "（历史记录无编号）"
            : source.ReceiveableNumber;
        _projectId = source.ProjectId;
        txtProjectName.Text = ProjectNameOf(_projectId);
        UpdatePeriodRequirementIndicators();
    }

    private void Grid_FocusedRowChanged(
        object sender, DevExpress.Xpf.Grid.FocusedRowChangedEventArgs e)
    {
        if (!_editing && gridReceiveable.GetFocusedRow() is ReceiveableRow row)
            FillForm(row.Source);
        SetToolbarState();
    }

    private void BtnCreate_Click(object sender, RoutedEventArgs e)
    {
        if (ContractId <= 0)
        {
            MessageBox.Show("请先保存项目/合同", "提示",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        _editing = true;
        _isNew = true;
        _editId = 0;
        ClearForm();
        SetFormEnabled(true);
        SetToolbarState();
    }

    private void BtnModify_Click(object sender, RoutedEventArgs e)
    {
        if (gridReceiveable.GetFocusedRow() is not ReceiveableRow row)
        {
            MessageBox.Show("请先选择一条应收信息", "提示",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        _editing = true;
        _isNew = false;
        _editId = row.Source.ReceiveableId;
        FillForm(row.Source);
        SetFormEnabled(true);
        SetToolbarState();
    }

    private void BtnSave_Click(object sender, RoutedEventArgs e)
    {
        decimal? amount = decimal.TryParse(txtAmount.Text, out var parsed) ? parsed : null;
        var requirePeriod = IsFinancialProject(_projectId);
        var error = ContractFinanceService.ValidateReceiveable(
            txtTitle.Text, amount, _projectId,
            datBegin.EditValue as DateTime?, datEnd.EditValue as DateTime?, requirePeriod);
        if (error != null)
        {
            MessageBox.Show(error, "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        try
        {
            var item = new ContractReceiveable
            {
                ReceiveableId = _isNew ? 0 : _editId,
                ContractId = ContractId,
                Title = txtTitle.Text.Trim(),
                ProjectId = _projectId,
                Amount = amount,
                BeginTime = datBegin.EditValue as DateTime?,
                EndTime = datEnd.EditValue as DateTime?,
                ReceiveableType = (short?)(cmbType.SelectedItem as SysDictionary)?.DictionaryId,
                Description = txtDescription.Text?.Trim()
            };
            ContractFinanceService.SaveReceiveable(item, CurrentUserId);

            _editing = false;
            SetFormEnabled(false);
            Load();
            MessageBox.Show("保存成功", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"保存失败：{ex.Message}", "错误",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void BtnDelete_Click(object sender, RoutedEventArgs e)
    {
        if (gridReceiveable.GetFocusedRow() is not ReceiveableRow row)
        {
            MessageBox.Show("请先选择一条应收信息", "提示",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var confirm = MessageBox.Show($"确定要删除应收信息「{row.Title}」吗？",
            "确认删除", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (confirm != MessageBoxResult.Yes) return;

        var error = ContractFinanceService.DeleteReceiveable(row.Source.ReceiveableId);
        if (error != null)
        {
            MessageBox.Show(error, "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        Load();
        MessageBox.Show("删除成功", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void BtnCancel_Click(object sender, RoutedEventArgs e) => CancelEdit();

    private void BtnSelectProject_Click(object sender, RoutedEventArgs e)
    {
        var win = new SelectionWindow("选择项目", LoadProjectSelectionItems(),
            preselectedId: _projectId?.ToString());
        if (win.ShowDialog() == true && win.SelectedItem != null)
        {
            _projectId = int.Parse(win.SelectedItem.Id);
            txtProjectName.Text = win.SelectedItem.Name;
            UpdatePeriodRequirementIndicators();
        }
    }

    /// <summary>项目服务类型为「财务服务」时，开始/结束时间标签显示必填星号。</summary>
    private void UpdatePeriodRequirementIndicators()
    {
        var required = IsFinancialProject(_projectId);
        lblBegin.Text = required ? "*开始时间" : "开始时间";
        lblEnd.Text = required ? "*结束时间" : "结束时间";
    }

    private bool IsFinancialProject(int? projectId)
    {
        if (projectId == null) return false;
        using var db = new SageLightDbContext();
        var serviceTypeId = db.ProjBaseInfos
            .Where(p => p.ProjectId == projectId.Value)
            .Select(p => (int?)p.ServiceTypeId)
            .FirstOrDefault();
        return ContractFinanceService.IsFinancialServiceType(serviceTypeId);
    }

    private List<SelectionItem> LoadProjectSelectionItems()
    {
        using var db = new SageLightDbContext();
        return db.ProjBaseInfos
            .Where(p => p.ContractId == ContractId)
            .OrderBy(p => p.Name)
            .ToList()
            .Select(p => new SelectionItem(
                p.ProjectId.ToString(),
                string.IsNullOrWhiteSpace(p.ProjectNumber)
                    ? p.Name ?? ""
                    : $"{p.ProjectNumber} {p.Name}".Trim()))
            .ToList();
    }

    private Dictionary<int, string> LoadProjectDisplayMap()
    {
        using var db = new SageLightDbContext();
        return db.ProjBaseInfos
            .Where(p => p.ContractId == ContractId)
            .Select(p => new { p.ProjectId, p.ProjectNumber, p.Name })
            .ToList()
            .ToDictionary(
                p => p.ProjectId,
                p => string.IsNullOrWhiteSpace(p.ProjectNumber)
                    ? p.Name ?? ""
                    : $"{p.ProjectNumber} {p.Name}".Trim());
    }

    private string ProjectNameOf(int? projectId)
    {
        if (projectId == null) return "";
        using var db = new SageLightDbContext();
        var p = db.ProjBaseInfos.Find(projectId.Value);
        if (p == null) return "";
        return string.IsNullOrWhiteSpace(p.ProjectNumber)
            ? p.Name ?? ""
            : $"{p.ProjectNumber} {p.Name}".Trim();
    }

    private void ApplyToolbarIcons()
    {
        btnCreate.Glyph = LoadIcon("svgimages/xaf/action_new.svg");
        btnModify.Glyph = LoadIcon("svgimages/xaf/action_edit.svg");
        btnDelete.Glyph = LoadIcon("svgimages/xaf/action_delete.svg");
        btnSave.Glyph = LoadIcon("svgimages/xaf/action_save.svg");
        btnCancel.Glyph = LoadIcon("svgimages/xaf/action_cancel.svg");
        btnSelectProject.Glyph = LoadIcon("svgimages/xaf/action_search.svg");

        foreach (var btn in new[] { btnCreate, btnModify, btnDelete, btnSave, btnCancel })
        {
            btn.GlyphWidth = 16;
            btn.GlyphHeight = 16;
        }
        btnSelectProject.GlyphWidth = 14;
        btnSelectProject.GlyphHeight = 14;
    }

    private static ImageSource LoadIcon(string resourcePath)
        => new DXImageExtension(resourcePath).ProvideValue(null) as ImageSource
           ?? throw new InvalidOperationException($"内置 SVG 图标不存在：{resourcePath}");
}
