using DevExpress.Xpf.Core;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using System;
using System.Windows;

namespace QQCPA.Views.SystemManagement;

public partial class OrganizationEditWindow : DXWindow
{
    private readonly SageLightDbContext _db = new();
    private readonly SysOrganization? _editOrg;

    public OrganizationEditWindow(SysOrganization? org = null)
    {
        InitializeComponent();
        _editOrg = org;

        var types = new[] { "部门", "分所", "小组", "项目组" };
        CmbType.ItemsSource = types;

        if (org != null)
        {
            TxtName.Text = org.Name;
            TxtShortName.Text = org.ShortName;
            CmbType.EditValue = org.Type;
            TxtLeader.Text = org.Leader;
            TxtContact.Text = org.ConnetPerson;
            TxtPhone.Text = org.Phone;
            TxtAddress.Text = org.Address;
            SpnSort.Value = org.Sort ?? 99;
            TxtDescription.Text = org.Description;
        }
    }

    private void BtnSave_Click(object sender, RoutedEventArgs e)
    {
        if (_editOrg != null)
        {
            var org = _db.SysOrganizations.Find(_editOrg.OrganizationId);
            if (org != null)
            {
                org.Name = TxtName.Text;
                org.ShortName = TxtShortName.Text;
                org.Type = CmbType.EditValue?.ToString();
                org.Leader = TxtLeader.Text;
                org.ConnetPerson = TxtContact.Text;
                org.Phone = TxtPhone.Text;
                org.Address = TxtAddress.Text;
                org.Sort = (short?)SpnSort.Value;
                org.Description = TxtDescription.Text;
                _db.SaveChanges();
            }
        }
        else
        {
            var orgId = Guid.NewGuid().ToString().Substring(0, 30);
            _db.SysOrganizations.Add(new SysOrganization
            {
                OrganizationId = orgId,
                Name = TxtName.Text,
                ShortName = TxtShortName.Text,
                Type = CmbType.EditValue?.ToString(),
                Leader = TxtLeader.Text,
                ConnetPerson = TxtContact.Text,
                Phone = TxtPhone.Text,
                Address = TxtAddress.Text,
                Sort = (short?)SpnSort.Value,
                Description = TxtDescription.Text,
                CreateTime = DateTime.Now,
                CreateUserId = Session.CurrentUser?.UserId
            });
            _db.SaveChanges();
        }
        DialogResult = true;
        Close();
    }

    private void BtnCancel_Click(object sender, RoutedEventArgs e) => Close();
}
