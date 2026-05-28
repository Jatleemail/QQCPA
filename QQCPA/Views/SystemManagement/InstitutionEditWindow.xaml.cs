using DevExpress.Xpf.Core;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using System;
using System.Windows;

namespace QQCPA.Views.SystemManagement;

public partial class InstitutionEditWindow : DXWindow
{
    private readonly SageLightDbContext _db = new();
    private readonly SysInstitution? _editInst;

    public InstitutionEditWindow(SysInstitution? inst = null)
    {
        InitializeComponent();
        _editInst = inst;

        if (inst != null)
        {
            TxtName.Text = inst.Name;
            TxtShortName.Text = inst.ShortName;
            TxtLegalPerson.Text = inst.LegalPerson;
            TxtContact.Text = inst.ConnetPerson;
            TxtPhone.Text = inst.Phone;
            TxtFax.Text = inst.Fax;
            TxtAddress.Text = inst.Address;
            SpnSort.Value = inst.Sort ?? 0;
            TxtInfo.Text = inst.Info;
        }
    }

    private void BtnSave_Click(object sender, RoutedEventArgs e)
    {
        if (_editInst != null)
        {
            var inst = _db.SysInstitutions.Find(_editInst.InstitutionId);
            if (inst != null)
            {
                inst.Name = TxtName.Text;
                inst.ShortName = TxtShortName.Text;
                inst.LegalPerson = TxtLegalPerson.Text;
                inst.ConnetPerson = TxtContact.Text;
                inst.Phone = TxtPhone.Text;
                inst.Fax = TxtFax.Text;
                inst.Address = TxtAddress.Text;
                inst.Sort = (byte?)SpnSort.Value;
                inst.Info = TxtInfo.Text;
                _db.SaveChanges();
            }
        }
        else
        {
            _db.SysInstitutions.Add(new SysInstitution
            {
                Name = TxtName.Text,
                ShortName = TxtShortName.Text,
                LegalPerson = TxtLegalPerson.Text,
                ConnetPerson = TxtContact.Text,
                Phone = TxtPhone.Text,
                Fax = TxtFax.Text,
                Address = TxtAddress.Text,
                Sort = (byte?)SpnSort.Value,
                Info = TxtInfo.Text,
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
