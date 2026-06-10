using DevExpress.Xpf.Core;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace QQCPA.Views.SystemManagement;

public partial class OrganizationEditWindow : DXWindow
{
    private readonly SageLightDbContext _db = new();
    private readonly SysOrganization _editOrg;
    private readonly string _initialParentId;

    public OrganizationEditWindow(SysOrganization org = null, string parentId = null)
    {
        InitializeComponent();
        _editOrg = org;
        _initialParentId = parentId;

        var types = new[] { "部门", "分所", "小组", "项目组" };
        CmbType.ItemsSource = types;

        var parents = new List<SysOrganization>
        {
            new SysOrganization { OrganizationId = "", Name = "<无 / 顶级部门>" }
        };
        parents.AddRange(_db.SysOrganizations
            .Where(o => org == null || o.OrganizationId != org.OrganizationId)
            .OrderBy(o => o.Sort).ThenBy(o => o.Name).ToList());
        CmbParent.ItemsSource = parents;

        var insts = new List<SysInstitution>
        {
            new SysInstitution { InstitutionId = 0, Name = "<无>" }
        };
        insts.AddRange(_db.SysInstitutions.OrderBy(i => i.Sort).ThenBy(i => i.Name).ToList());
        CmbInstitution.ItemsSource = insts;

        if (org != null)
        {
            TxtName.Text = org.Name;
            TxtShortName.Text = org.ShortName;
            CmbType.EditValue = org.Type;
            TxtLeader.Text = org.Leader;
            TxtContact.Text = org.ConnetPerson;
            TxtPhone.Text = org.Phone;
            SpnSort.Value = org.Sort ?? 99;
            TxtDescription.Text = org.Description;
            CmbParent.EditValue = org.ParentOrganizationId ?? "";
            CmbInstitution.EditValue = org.InstitutionId ?? (byte)0;
        }
        else
        {
            CmbParent.EditValue = parentId ?? "";
            CmbInstitution.EditValue = (byte)0;
            SpnSort.Value = 99;
        }
    }

    private void BtnSave_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(TxtName.Text))
        {
            MessageBox.Show("请填写部门名称", "提示");
            return;
        }

        var parentId = CmbParent.EditValue as string;
        if (string.IsNullOrEmpty(parentId)) parentId = null;

        byte? institutionId = null;
        if (CmbInstitution.EditValue is byte bid && bid > 0) institutionId = bid;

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
                org.Sort = (short?)SpnSort.Value;
                org.Description = TxtDescription.Text;
                org.ParentOrganizationId = parentId;
                org.InstitutionId = institutionId;
                _db.SaveChanges();
            }
        }
        else
        {
            var orgId = Guid.NewGuid().ToString("N").Substring(0, 20);
            _db.SysOrganizations.Add(new SysOrganization
            {
                OrganizationId = orgId,
                Name = TxtName.Text,
                ShortName = TxtShortName.Text,
                Type = CmbType.EditValue?.ToString(),
                Leader = TxtLeader.Text,
                ConnetPerson = TxtContact.Text,
                Phone = TxtPhone.Text,
                Sort = (short?)SpnSort.Value,
                Description = TxtDescription.Text,
                ParentOrganizationId = parentId,
                InstitutionId = institutionId,
                CreateTime = DateTime.Now,
                CreateOrganizationTime = DateTime.Now,
                CreateUserId = Session.CurrentUser?.UserId
            });
            _db.SaveChanges();
        }
        DialogResult = true;
        Close();
    }

    private void BtnCancel_Click(object sender, RoutedEventArgs e) => Close();
}
