using DevExpress.Xpf.Core;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Services;
using System;
using System.Linq;
using System.Windows;

namespace QQCPA.Views.SystemManagement;

/// <summary>
/// 表单类型（Flow_FormType）编辑窗口。
/// 老系统对应 WorkFlowFormTypeWindow：表单名称、关联模块、关联服务、注释；
/// 名称必填、不得含标点，无“启用”字段（数据库中也没有对应列）。
/// </summary>
public partial class WorkFlowFormTypeEditWindow : DXWindow
{
    private readonly SageLightDbContext _db = new();
    private readonly FlowFormType? _editItem;

    /// <summary>保存后的表单类型编号，供调用方（新增流程窗口）回选。</summary>
    public int SavedFormTypeId { get; private set; }

    public WorkFlowFormTypeEditWindow(FlowFormType? item = null)
    {
        InitializeComponent();
        _editItem = item;

        LoadDropdowns();

        if (item != null)
        {
            TxtName.Text = item.FormTypeName;
            TxtDesc.Text = item.Description ?? string.Empty;
            CmbModule.EditValue = item.ModuleId;
            CmbServiceType.EditValue = item.ServiceTypeId;
        }
    }

    private void LoadDropdowns()
    {
        var modules = _db.SysModules.AsNoTracking()
            .OrderBy(m => m.Sort).ThenBy(m => m.ModuleName).ToList();
        CmbModule.ItemsSource = modules;
        CmbModule.DisplayMember = "ModuleName";
        CmbModule.ValueMember = "ModuleId";

        // 老系统：Level 1 + Level 2 的服务类型扁平展示
        CmbServiceType.ItemsSource = WorkflowConfigService.LoadServiceTypes(_db);
        CmbServiceType.DisplayMember = "Name";
        CmbServiceType.ValueMember = "FileDictionaryId";
    }

    private void BtnSave_Click(object sender, RoutedEventArgs e)
    {
        var name = TxtName.Text?.Trim();
        var error = WorkflowConfigService.ValidateName(name, 20);
        if (error != null)
        {
            MessageBox.Show(error, "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            TxtName.Focus();
            return;
        }

        var moduleId = (CmbModule.EditValue as SysModule)?.ModuleId
                       ?? CmbModule.EditValue?.ToString();
        if (string.IsNullOrWhiteSpace(moduleId))
        {
            MessageBox.Show("请选择关联模块", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            CmbModule.Focus();
            return;
        }

        var serviceTypeId = CmbServiceType.EditValue is SysFileDictionary service
            ? service.FileDictionaryId
            : CmbServiceType.EditValue as int?;

        if (_editItem != null)
        {
            var ft = _db.FlowFormTypes.Find(_editItem.FormTypeId);
            if (ft == null)
            {
                MessageBox.Show("记录已不存在，请刷新后重试", "提示");
                DialogResult = false;
                Close();
                return;
            }
            ft.FormTypeName = name;
            ft.ModuleId = moduleId;
            ft.ServiceTypeId = serviceTypeId;
            ft.Description = string.IsNullOrWhiteSpace(TxtDesc.Text) ? null : TxtDesc.Text.Trim();
            _db.SaveChanges();
            SavedFormTypeId = ft.FormTypeId;
        }
        else
        {
            var ft = new FlowFormType
            {
                FormTypeName = name,
                ModuleId = moduleId,
                ServiceTypeId = serviceTypeId,
                Description = string.IsNullOrWhiteSpace(TxtDesc.Text) ? null : TxtDesc.Text.Trim(),
                CreateTime = DateTime.Now,
                CreateUserId = Session.CurrentUser?.UserId
            };
            _db.FlowFormTypes.Add(ft);
            _db.SaveChanges();
            SavedFormTypeId = ft.FormTypeId;
        }

        DialogResult = true;
        Close();
    }

    private void BtnCancel_Click(object sender, RoutedEventArgs e) => Close();
}
