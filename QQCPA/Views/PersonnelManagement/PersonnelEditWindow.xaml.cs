using DevExpress.Xpf.Core;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using System;
using System.Linq;
using System.Windows;

namespace QQCPA.Views.PersonnelManagement;

public partial class PersonnelEditWindow : DXWindow
{
    private readonly SageLightDbContext _db = new();
    private readonly PersEmployInfo? _editEmp;

    public PersonnelEditWindow(PersEmployInfo? emp = null)
    {
        InitializeComponent();
        _editEmp = emp;

        CmbUser.ItemsSource = _db.SysUsers.OrderBy(u => u.Name).ToList();
        CmbUser.DisplayMember = "Name";
        CmbUser.ValueMember = "UserId";

        CmbDepartment.ItemsSource = _db.SysOrganizations.OrderBy(o => o.Name).ToList();
        CmbDepartment.DisplayMember = "Name";
        CmbDepartment.ValueMember = "OrganizationId";

        if (emp != null)
        {
            CmbUser.EditValue = emp.UserId;
            if (emp.HireTime.HasValue) DtHireTime.DateTime = emp.HireTime.Value;
            if (emp.StartTime.HasValue) DtStartTime.DateTime = emp.StartTime.Value;
            if (emp.EndTime.HasValue) DtEndTime.DateTime = emp.EndTime.Value;
            CmbDepartment.EditValue = emp.DepartmentId;
            TxtDescription.Text = emp.Description;
            // 已有员工记录：绑定附件面板（对齐老 PersonnelPage my:FileBox）
            filePanel.Bind(emp.EmployId, "/Personnel/Employ");
        }
    }

    private void BtnSave_Click(object sender, RoutedEventArgs e)
    {
        if (_editEmp != null)
        {
            var emp = _db.PersEmployInfos.Find(_editEmp.EmployId);
            if (emp != null)
            {
                emp.UserId = CmbUser.EditValue as int?;
                emp.HireTime = DtHireTime.DateTime;
                emp.StartTime = DtStartTime.DateTime;
                emp.EndTime = DtEndTime.DateTime;
                emp.DepartmentId = CmbDepartment.EditValue?.ToString();
                emp.Description = TxtDescription.Text;
                _db.SaveChanges();
            }
        }
        else
        {
            var emp = new PersEmployInfo
            {
                UserId = CmbUser.EditValue as int?,
                HireTime = DtHireTime.DateTime,
                StartTime = DtStartTime.DateTime,
                EndTime = DtEndTime.DateTime,
                DepartmentId = CmbDepartment.EditValue?.ToString(),
                Description = TxtDescription.Text,
                CreateTime = DateTime.Now,
                CreateUserId = Session.CurrentUser?.UserId
            };
            _db.PersEmployInfos.Add(emp);
            _db.SaveChanges();
            filePanel.Bind(emp.EmployId, "/Personnel/Employ");
        }
        DialogResult = true;
        Close();
    }

    private void BtnCancel_Click(object sender, RoutedEventArgs e) => Close();
}
