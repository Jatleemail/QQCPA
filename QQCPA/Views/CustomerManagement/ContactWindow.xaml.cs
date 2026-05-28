using DevExpress.Xpf.Core;
using QQCPA.Data;
using QQCPA.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace QQCPA.Views.CustomerManagement;

public partial class ContactWindow : DXWindow
{
    private readonly SageLightDbContext _db = new();
    private readonly CustConnectionPerson? _editItem;
    private List<CustOrganization> _customers = new();

    public ContactWindow(CustConnectionPerson? item = null)
    {
        InitializeComponent();
        _editItem = item;
        LoadComboBoxData();
        if (item != null)
        {
            TxtName.Text = item.Name;
            TxtEnglishName.Text = item.EnglishName;
            TxtDepartment.Text = item.Department;
            TxtPosition.Text = item.Post;
            TxtOfficePhone.Text = item.OfficePhone;
            TxtCellphone.Text = item.Cellphone;
            TxtEmail.Text = item.Email;
            TxtQq.Text = item.Qq;
            TxtMsn.Text = item.Msn;
            TxtAddress.Text = item.Address;
            TxtDes.Text = item.Des;
            CmbSex.Text = item.Sex;
            DatBirthday.DateTime = item.Birthday ?? DateTime.Now;
            CmbCustomer.SelectedItem = _customers.FirstOrDefault(c => c.CustId == item.CustId);
        }
    }

    private void LoadComboBoxData()
    {
        _customers = _db.CustOrganizations.OrderBy(c => c.Name).ToList();
        CmbCustomer.ItemsSource = _customers;
        CmbCustomer.DisplayMember = "Name";

        var sexes = new[] { new { Value = "男" }, new { Value = "女" } };
        CmbSex.ItemsSource = sexes;
        CmbSex.DisplayMember = "Value";
    }

    private void BtnSave_Click(object s, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(TxtName.Text))
        {
            MessageBox.Show("姓名不能为空", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (_editItem != null)
        {
            var p = _db.CustConnectionPeople.Find(_editItem.Id);
            if (p != null)
            {
                p.Name = TxtName.Text;
                p.EnglishName = TxtEnglishName.Text;
                p.Sex = CmbSex.Text;
                p.CustId = (CmbCustomer.SelectedItem as CustOrganization)?.CustId ?? 0;
                p.Department = TxtDepartment.Text;
                p.Post = TxtPosition.Text;
                p.OfficePhone = TxtOfficePhone.Text;
                p.Cellphone = TxtCellphone.Text;
                p.Email = TxtEmail.Text;
                p.Qq = TxtQq.Text;
                p.Msn = TxtMsn.Text;
                p.Birthday = DatBirthday.DateTime;
                p.Address = TxtAddress.Text;
                p.Des = TxtDes.Text;
                _db.SaveChanges();
            }
        }
        else
        {
            _db.CustConnectionPeople.Add(new CustConnectionPerson
            {
                Name = TxtName.Text,
                EnglishName = TxtEnglishName.Text,
                Sex = CmbSex.Text,
                CustId = (CmbCustomer.SelectedItem as CustOrganization)?.CustId ?? 0,
                Department = TxtDepartment.Text,
                Post = TxtPosition.Text,
                OfficePhone = TxtOfficePhone.Text,
                Cellphone = TxtCellphone.Text,
                Email = TxtEmail.Text,
                Qq = TxtQq.Text,
                Msn = TxtMsn.Text,
                Birthday = DatBirthday.DateTime,
                Address = TxtAddress.Text,
                Des = TxtDes.Text,
                CreateTime = DateTime.Now
            });
            _db.SaveChanges();
        }
        DialogResult = true;
        Close();
    }

    private void BtnCancel_Click(object s, RoutedEventArgs e) => Close();
}
