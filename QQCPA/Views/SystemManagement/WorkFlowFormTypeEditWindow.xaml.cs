using DevExpress.Xpf.Core;
using QQCPA.Data;
using QQCPA.Models;
using System;
using System.Linq;
using System.Windows;

namespace QQCPA.Views.SystemManagement;

public partial class WorkFlowFormTypeEditWindow : DXWindow
{
    private readonly SageLightDbContext _db = new();
    private readonly FlowFormType? _editItem;

    public WorkFlowFormTypeEditWindow(FlowFormType? item = null)
    {
        InitializeComponent();
        _editItem = item;

        CmbModule.ItemsSource = _db.SysModules.OrderBy(m => m.ModuleName).ToList();
        CmbModule.DisplayMember = "ModuleName";
        CmbModule.ValueMember = "ModuleId";

        if (item != null)
        {
            TxtName.Text = item.FormTypeName;
            TxtDesc.Text = item.Description;
            CmbModule.EditValue = item.ModuleId;
            SpnServiceType.Value = item.ServiceTypeId ?? 0;
        }
    }

    private void BtnSave_Click(object sender, RoutedEventArgs e)
    {
        if (_editItem != null)
        {
            var ft = _db.FlowFormTypes.Find(_editItem.FormTypeId);
            if (ft != null)
            {
                ft.FormTypeName = TxtName.Text;
                ft.Description = TxtDesc.Text;
                ft.ModuleId = CmbModule.EditValue?.ToString() ?? "";
                ft.ServiceTypeId = (int?)SpnServiceType.Value;
                _db.SaveChanges();
            }
        }
        else
        {
            _db.FlowFormTypes.Add(new FlowFormType
            {
                FormTypeName = TxtName.Text,
                Description = TxtDesc.Text,
                ModuleId = CmbModule.EditValue?.ToString() ?? "",
                ServiceTypeId = (int?)SpnServiceType.Value,
                CreateTime = DateTime.Now
            });
            _db.SaveChanges();
        }
        DialogResult = true;
        Close();
    }

    private void BtnCancel_Click(object sender, RoutedEventArgs e) => Close();
}
