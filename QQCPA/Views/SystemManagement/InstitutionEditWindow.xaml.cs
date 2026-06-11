using DevExpress.Xpf.Core;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using System;
using System.Linq;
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
        var name = (TxtName.Text ?? string.Empty).Trim();
        if (name.Length == 0) { MessageBox.Show("请填写机构名称", "提示"); return; }

        // 机构名称唯一性
        var dup = _db.SysInstitutions.AsNoTracking()
            .Any(i => i.Name == name && (_editInst == null || i.InstitutionId != _editInst.InstitutionId));
        if (dup)
        {
            MessageBox.Show($"机构名称【{name}】已存在，请更换", "名称重复", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (_editInst != null)
        {
            var inst = _db.SysInstitutions.Find(_editInst.InstitutionId);
            if (inst != null)
            {
                inst.Name = name;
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
                Name = name,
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
